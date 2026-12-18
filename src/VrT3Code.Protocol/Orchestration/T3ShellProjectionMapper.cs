using System.Text.Json;
using VrT3Code.Domain.Models;
using VrT3Code.Domain.State;

namespace VrT3Code.Protocol.Orchestration;

public sealed record MappedShellState(
    IReadOnlyList<EnvironmentSummary> Environments,
    IReadOnlyList<ProjectSummary> Projects,
    IReadOnlyList<ProviderSummary> Providers,
    IReadOnlyList<ThreadSummary> Threads,
    IReadOnlyList<PendingInputItem> PendingInputs,
    IReadOnlyDictionary<ProviderKind, ProviderUsageSnapshot> UsageByProvider,
    IReadOnlyDictionary<string, string> ActiveRunIdByThread);

/// <summary>
/// Maps T3 Code shell projection JSON and server.getConfig JSON into pure domain models.
/// Never queries raw LLM providers; strictly consumes T3 Code server projections.
/// </summary>
public static class T3ShellProjectionMapper
{
    public static MappedShellState MapShellSnapshot(
        JsonElement root,
        string defaultEnvironmentId,
        string defaultEnvironmentName,
        PendingInputQueue pendingQueue)
    {
        JsonElement data = UnwrapSnapshotRoot(root);
        var environments = MapEnvironments(data, defaultEnvironmentId, defaultEnvironmentName);
        var envLookup = environments.ToDictionary(e => e.EnvironmentId, e => e, StringComparer.Ordinal);

        var projects = MapProjects(data, defaultEnvironmentId);
        var projectLookup = projects.ToDictionary(p => p.ProjectId, p => p, StringComparer.Ordinal);

        var providers = MapProviders(data);
        var usageByProvider = MapUsageLimits(data);
        var activeRunByThread = new Dictionary<string, string>(StringComparer.Ordinal);

        var pendingBuffer = new List<PendingInputItem>();
        var threads = MapThreads(
            data,
            defaultEnvironmentId,
            defaultEnvironmentName,
            envLookup,
            projectLookup,
            activeRunByThread,
            pendingBuffer);

        MapTopLevelPendingRequests(data, threads, pendingBuffer);
        pendingQueue.ReplaceAllPreservingArrivalOrder(pendingBuffer);

        return new MappedShellState(
            environments,
            projects,
            providers,
            threads,
            pendingQueue.Snapshot(),
            usageByProvider,
            activeRunByThread);
    }

    public static IReadOnlyDictionary<ProviderKind, ProviderUsageSnapshot> MapServerConfigUsageLimits(JsonElement root)
    {
        return MapUsageLimits(UnwrapSnapshotRoot(root));
    }

    public static IReadOnlyList<ProviderSummary> MapServerConfigProviders(JsonElement root)
    {
        return MapProviders(UnwrapSnapshotRoot(root));
    }

    private static JsonElement UnwrapSnapshotRoot(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            return root;
        }

        if (T3JsonParsers.TryGetObject(root, out JsonElement snap, "snapshot", "shell", "data", "config"))
        {
            return snap;
        }

        return root;
    }

    private static List<EnvironmentSummary> MapEnvironments(
        JsonElement data,
        string defaultEnvId,
        string defaultEnvName)
    {
        var list = new List<EnvironmentSummary>();
        if (T3JsonParsers.TryGetArray(data, out JsonElement arr, "environments", "linkedEnvironments"))
        {
            foreach (JsonElement el in arr.EnumerateArray())
            {
                string id = T3JsonParsers.ReadString(el, "environmentId", "id") ?? defaultEnvId;
                string name = T3JsonParsers.ReadString(el, "label", "name", "host") ?? id;
                bool isLocal = T3JsonParsers.ReadBool(el, "isLocal", "local") ?? (id == defaultEnvId);
                bool isConnected = T3JsonParsers.ReadBool(el, "connected", "isConnected") ?? true;
                list.Add(new EnvironmentSummary(id, name, isLocal, isConnected));
            }
        }

        if (list.Count == 0)
        {
            list.Add(new EnvironmentSummary(defaultEnvId, defaultEnvName, IsLocal: true, IsConnected: true));
        }

        return list;
    }

    private static List<ProjectSummary> MapProjects(JsonElement data, string defaultEnvId)
    {
        var list = new List<ProjectSummary>();
        if (!T3JsonParsers.TryGetArray(data, out JsonElement arr, "projects"))
        {
            return list;
        }

        foreach (JsonElement el in arr.EnumerateArray())
        {
            string id = T3JsonParsers.ReadString(el, "id", "projectId") ?? Guid.NewGuid().ToString("N");
            string envId = T3JsonParsers.ReadString(el, "environmentId") ?? defaultEnvId;
            string name = T3JsonParsers.ReadString(el, "title", "name") ?? id;
            string workspace = T3JsonParsers.ReadString(el, "workspaceRoot", "workspacePath", "path") ?? string.Empty;
            string monogram = T3JsonParsers.ReadString(el, "monogram") ?? T3JsonParsers.MakeMonogram(name);
            string accent = T3JsonParsers.PickProjectAccentHex(name);
            list.Add(new ProjectSummary(id, envId, name, monogram, workspace, accent));
        }

        return list;
    }

    private static List<ProviderSummary> MapProviders(JsonElement data)
    {
        var list = new List<ProviderSummary>();
        if (!T3JsonParsers.TryGetArray(data, out JsonElement arr, "providers", "providerInstances"))
        {
            return list;
        }

        foreach (JsonElement el in arr.EnumerateArray())
        {
            string? rawKind = T3JsonParsers.ReadString(el, "driver", "driverKind", "provider", "kind", "id");
            ProviderKind kind = ProviderKindParser.Parse(rawKind);
            if (kind == ProviderKind.Unknown)
            {
                continue;
            }

            string providerId = T3JsonParsers.ReadString(el, "id", "providerInstanceId", "provider")
                ?? ProviderKindParser.ToProtocolId(kind);
            string displayName = T3JsonParsers.ReadString(el, "label", "name")
                ?? ProviderKindParser.ToDisplayName(kind);
            string defaultModel = T3JsonParsers.ReadString(el, "defaultModel", "model") ?? string.Empty;
            bool available = T3JsonParsers.ReadBool(el, "available", "enabled", "isAvailable") ?? true;

            if (!list.Any(p => p.Kind == kind))
            {
                list.Add(new ProviderSummary(kind, providerId, displayName, defaultModel, available));
            }
        }

        return list;
    }

    private static List<ThreadSummary> MapThreads(
        JsonElement data,
        string defaultEnvId,
        string defaultEnvName,
        Dictionary<string, EnvironmentSummary> envLookup,
        Dictionary<string, ProjectSummary> projectLookup,
        Dictionary<string, string> activeRunByThread,
        List<PendingInputItem> pendingBuffer)
    {
        var list = new List<ThreadSummary>();
        if (!T3JsonParsers.TryGetArray(data, out JsonElement arr, "threads", "activeThreads"))
        {
            return list;
        }

        foreach (JsonElement el in arr.EnumerateArray())
        {
            if (!IsListedActiveThread(el))
            {
                continue;
            }

            string threadId = T3JsonParsers.ReadString(el, "id", "threadId") ?? Guid.NewGuid().ToString("N");
            string projectId = T3JsonParsers.ReadString(el, "projectId") ?? "default";
            string envId = T3JsonParsers.ReadString(el, "environmentId") ?? defaultEnvId;

            projectLookup.TryGetValue(projectId, out ProjectSummary? proj);
            envLookup.TryGetValue(envId, out EnvironmentSummary? env);

            string projectName = T3JsonParsers.ReadString(el, "projectName") ?? proj?.Name ?? projectId;
            string monogram = proj?.Monogram ?? T3JsonParsers.MakeMonogram(projectName);
            string accent = proj?.AccentHex ?? T3JsonParsers.PickProjectAccentHex(projectName);
            string envName = T3JsonParsers.ReadString(el, "environmentName") ?? env?.Name ?? defaultEnvName;
            string title = T3JsonParsers.ReadString(el, "title", "name") ?? "Untitled thread";

            string? rawProvider = T3JsonParsers.ReadString(el, "provider", "driverKind");
            string modelName = T3JsonParsers.ReadString(el, "model") ?? string.Empty;
            if (T3JsonParsers.TryGetObject(el, out JsonElement modelSel, "modelSelection"))
            {
                rawProvider ??= T3JsonParsers.ReadString(modelSel, "provider", "driverKind");
                if (string.IsNullOrEmpty(modelName))
                {
                    modelName = T3JsonParsers.ReadString(modelSel, "model") ?? string.Empty;
                }
            }

            ProviderKind provider = ProviderKindParser.Parse(rawProvider ?? modelName);

            string? activeRunId = T3JsonParsers.ReadString(el, "activeRunId", "latestRunId");
            if (!string.IsNullOrWhiteSpace(activeRunId))
            {
                activeRunByThread[threadId] = activeRunId;
            }

            int threadPendingCount = ExtractPendingRequestsFromThread(
                el,
                threadId,
                title,
                projectName,
                monogram,
                accent,
                envName,
                provider,
                pendingBuffer);

            ThreadActivityStatus status = ResolveThreadStatus(el, threadPendingCount);
            DateTimeOffset updatedAt = T3JsonParsers.ReadTimestamp(el, "updatedAt", "lastActivityAt", "createdAt")
                ?? DateTimeOffset.UtcNow;
            DateTimeOffset? startedAt = T3JsonParsers.ReadTimestamp(
                el,
                "activityRunStartedAt",
                "latestRunStartedAt",
                "activeTurnStartedAt",
                "runStartedAt",
                "startedAt");
            bool unread = T3JsonParsers.ReadBool(el, "hasUnread", "unread") ?? false;
            string? settledOverride = T3JsonParsers.ReadString(el, "settledOverride");
            DateTimeOffset? snoozedUntil = T3JsonParsers.ReadTimestamp(el, "snoozedUntil");
            bool isSnoozed = snoozedUntil.HasValue && snoozedUntil.Value > DateTimeOffset.UtcNow;
            bool isSettled = isSnoozed ||
                             string.Equals(settledOverride, "settled", StringComparison.OrdinalIgnoreCase) ||
                             (string.IsNullOrEmpty(settledOverride) && T3JsonParsers.ReadTimestamp(el, "settledAt").HasValue);
            string? providerLabelOverride = T3JsonParsers.ReadString(el, "providerLabel", "providerDisplayName") ?? rawProvider;

            list.Add(new ThreadSummary(
                threadId,
                envId,
                envName,
                projectId,
                projectName,
                monogram,
                accent,
                title,
                provider,
                modelName,
                status,
                startedAt,
                updatedAt,
                threadPendingCount,
                unread,
                isSettled,
                providerLabelOverride));
        }

        return list;
    }

    private static bool IsListedActiveThread(JsonElement el)
    {
        if (T3JsonParsers.ReadTimestamp(el, "archivedAt").HasValue ||
            T3JsonParsers.ReadTimestamp(el, "deletedAt").HasValue)
        {
            return false;
        }

        // Mirror T3 Code's isListedThreadLineage: hide subagents, side chats, and workflow steps.
        if (T3JsonParsers.TryGetObject(el, out JsonElement lineage, "lineage"))
        {
            string? rel = T3JsonParsers.ReadString(lineage, "relationshipToParent");
            if (string.Equals(rel, "subagent", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if ((T3JsonParsers.ReadBool(lineage, "sideChat") ?? false) ||
                (T3JsonParsers.ReadBool(lineage, "workflowStep") ?? false))
            {
                return false;
            }
        }

        // Hide delegated child threads and departed handoff copies.
        if (T3JsonParsers.TryGetObject(el, out _, "delegatedFrom"))
        {
            return false;
        }

        if (T3JsonParsers.TryGetObject(el, out JsonElement handoff, "handoff") &&
            string.Equals(T3JsonParsers.ReadString(handoff, "state"), "departed", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        // Exclude settled and currently snoozed threads from the wrist bar.
        DateTimeOffset? snoozedUntil = T3JsonParsers.ReadTimestamp(el, "snoozedUntil");
        if (snoozedUntil.HasValue && snoozedUntil.Value > DateTimeOffset.UtcNow)
        {
            return false;
        }

        string? settledOverride = T3JsonParsers.ReadString(el, "settledOverride");
        if (string.Equals(settledOverride, "settled", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (string.IsNullOrEmpty(settledOverride) && T3JsonParsers.ReadTimestamp(el, "settledAt").HasValue)
        {
            return false;
        }

        return true;
    }

    private static int ExtractPendingRequestsFromThread(
        JsonElement threadEl,
        string threadId,
        string threadTitle,
        string projectName,
        string monogram,
        string accentHex,
        string envName,
        ProviderKind provider,
        List<PendingInputItem> target)
    {
        int count = 0;
        if (T3JsonParsers.TryGetObject(threadEl, out JsonElement singleReq, "pendingRuntimeRequest"))
        {
            PendingInputItem? mappedSingle = MapSinglePendingRequest(
                singleReq,
                threadId,
                threadTitle,
                projectName,
                monogram,
                accentHex,
                envName,
                provider);
            if (mappedSingle is not null)
            {
                target.Add(mappedSingle);
                count++;
            }
        }

        if (T3JsonParsers.TryGetArray(threadEl, out JsonElement pendingArr, "pendingRequests", "pendingInputs", "pendingApprovals"))
        {
            foreach (JsonElement reqEl in pendingArr.EnumerateArray())
            {
                PendingInputItem? mapped = MapSinglePendingRequest(
                    reqEl,
                    threadId,
                    threadTitle,
                    projectName,
                    monogram,
                    accentHex,
                    envName,
                    provider);
                if (mapped is not null && !target.Any(x => x.RequestId == mapped.RequestId))
                {
                    target.Add(mapped);
                    count++;
                }
            }
        }

        return count;
    }

    private static void MapTopLevelPendingRequests(
        JsonElement data,
        List<ThreadSummary> threads,
        List<PendingInputItem> target)
    {
        if (!T3JsonParsers.TryGetArray(data, out JsonElement arr, "pendingRequests", "pendingInputs"))
        {
            return;
        }

        var threadMap = threads.ToDictionary(t => t.ThreadId, t => t, StringComparer.Ordinal);
        foreach (JsonElement reqEl in arr.EnumerateArray())
        {
            string threadId = T3JsonParsers.ReadString(reqEl, "threadId") ?? string.Empty;
            threadMap.TryGetValue(threadId, out ThreadSummary? thread);

            PendingInputItem? mapped = MapSinglePendingRequest(
                reqEl,
                threadId,
                thread?.Title ?? "Thread",
                thread?.ProjectName ?? "Project",
                thread?.ProjectMonogram ?? "T3",
                thread?.ProjectAccentHex ?? "#8b5cf6",
                thread?.EnvironmentName ?? "local",
                thread?.Provider ?? ProviderKind.Unknown);

            if (mapped is not null && !target.Any(x => x.RequestId == mapped.RequestId))
            {
                target.Add(mapped);
            }
        }
    }

    public static PendingInputItem? MapSinglePendingRequest(
        JsonElement reqEl,
        string threadId,
        string threadTitle,
        string projectName,
        string monogram,
        string accentHex,
        string envName,
        ProviderKind provider)
    {
        string? reqId = T3JsonParsers.ReadString(reqEl, "requestId", "id");
        if (string.IsNullOrWhiteSpace(reqId))
        {
            return null;
        }

        DateTimeOffset createdAt = T3JsonParsers.ReadTimestamp(reqEl, "createdAt", "timestamp") ?? DateTimeOffset.UtcNow;
        string rawType = (T3JsonParsers.ReadString(reqEl, "kind", "type", "requestType") ?? string.Empty).ToLowerInvariant();
        bool hasQuestions = T3JsonParsers.TryGetArray(reqEl, out JsonElement questionsArr, "questions");

        if (hasQuestions || rawType.Contains("input", StringComparison.Ordinal) || rawType.Contains("question", StringComparison.Ordinal))
        {
            var questions = new List<PendingQuestion>();
            if (hasQuestions)
            {
                int qIndex = 0;
                foreach (JsonElement qEl in questionsArr.EnumerateArray())
                {
                    string qId = T3JsonParsers.ReadString(qEl, "id", "questionId") ?? $"q{qIndex}";
                    string header = T3JsonParsers.ReadString(qEl, "header", "title") ?? $"Question {qIndex + 1}";
                    string prompt = T3JsonParsers.ReadString(qEl, "question", "prompt", "text") ?? header;
                    bool multiSelect = T3JsonParsers.ReadBool(qEl, "multiSelect", "isMultiSelect") ?? false;
                    // Strictly match T3 Code's allowCustomAnswer !== false rule.
                    bool allowCustom = T3JsonParsers.ReadBool(qEl, "allowCustomAnswer") ?? true;

                    var options = new List<QuestionOption>();
                    if (T3JsonParsers.TryGetArray(qEl, out JsonElement optArr, "options"))
                    {
                        int optIdx = 0;
                        foreach (JsonElement optEl in optArr.EnumerateArray())
                        {
                            if (optEl.ValueKind == JsonValueKind.String)
                            {
                                string label = optEl.GetString() ?? $"Option {optIdx + 1}";
                                options.Add(new QuestionOption($"opt-{optIdx}", label));
                            }
                            else if (optEl.ValueKind == JsonValueKind.Object)
                            {
                                string label = T3JsonParsers.ReadString(optEl, "label", "title", "value") ?? $"Option {optIdx + 1}";
                                string optId = T3JsonParsers.ReadString(optEl, "id", "value") ?? $"opt-{optIdx}";
                                string? desc = T3JsonParsers.ReadString(optEl, "description", "detail");
                                options.Add(new QuestionOption(optId, label, desc));
                            }

                            optIdx++;
                        }
                    }

                    questions.Add(new PendingQuestion(qId, header, prompt, options, multiSelect, allowCustom));
                    qIndex++;
                }
            }

            return new PendingInputItem(
                reqId,
                0,
                PendingRequestKind.UserInput,
                threadId,
                threadTitle,
                projectName,
                monogram,
                accentHex,
                envName,
                provider,
                createdAt,
                Questions: questions);
        }

        string approvalTitle = T3JsonParsers.ReadString(reqEl, "title", "toolName", "summary") ?? "Approval requested";
        string approvalKind = T3JsonParsers.ReadString(reqEl, "requestKind", "approvalKind", "action") ?? "command";
        string? commandOrPath = T3JsonParsers.ReadString(reqEl, "command", "filePath", "path", "target");
        string? detail = T3JsonParsers.ReadString(reqEl, "detail", "description", "reason");

        return new PendingInputItem(
            reqId,
            0,
            PendingRequestKind.Approval,
            threadId,
            threadTitle,
            projectName,
            monogram,
            accentHex,
            envName,
            provider,
            createdAt,
            ApprovalTitle: approvalTitle,
            ApprovalKindLabel: approvalKind,
            ApprovalCommandOrPath: commandOrPath,
            ApprovalDetail: detail);
    }

    private static ThreadActivityStatus ResolveThreadStatus(JsonElement el, int pendingCount)
    {
        if (T3JsonParsers.TryGetObject(el, out JsonElement pendingObj, "pendingRuntimeRequest"))
        {
            string pKind = (T3JsonParsers.ReadString(pendingObj, "kind") ?? string.Empty).ToLowerInvariant();
            if (pKind.Contains("approval", StringComparison.Ordinal))
            {
                return ThreadActivityStatus.NeedsApproval;
            }

            return ThreadActivityStatus.NeedsInput;
        }

        string raw = (T3JsonParsers.ReadString(el, "activityRunStatus", "status", "activityState", "runStatus", "state") ?? string.Empty).ToLowerInvariant();
        if (raw.Contains("approval", StringComparison.Ordinal))
        {
            return ThreadActivityStatus.NeedsApproval;
        }

        if (raw.Contains("input", StringComparison.Ordinal) || raw.Contains("question", StringComparison.Ordinal) || raw.Contains("waiting", StringComparison.Ordinal))
        {
            return ThreadActivityStatus.NeedsInput;
        }

        if (pendingCount > 0)
        {
            return ThreadActivityStatus.NeedsInput;
        }

        if (raw.Contains("running", StringComparison.Ordinal) || raw.Contains("working", StringComparison.Ordinal) || raw.Contains("starting", StringComparison.Ordinal) || raw.Contains("preparing", StringComparison.Ordinal))
        {
            return ThreadActivityStatus.Working;
        }

        if (raw.Contains("interrupt", StringComparison.Ordinal) || raw.Contains("stop", StringComparison.Ordinal) || raw.Contains("cancel", StringComparison.Ordinal))
        {
            return ThreadActivityStatus.Stopped;
        }

        if (raw.Contains("complete", StringComparison.Ordinal) || raw.Contains("done", StringComparison.Ordinal) || raw.Contains("settled", StringComparison.Ordinal))
        {
            return ThreadActivityStatus.Done;
        }

        if (T3JsonParsers.ReadTimestamp(el, "latestRunCompletedAt").HasValue)
        {
            return ThreadActivityStatus.Done;
        }

        return ThreadActivityStatus.Idle;
    }

    private static Dictionary<ProviderKind, ProviderUsageSnapshot> MapUsageLimits(JsonElement data)
    {
        var result = new Dictionary<ProviderKind, ProviderUsageSnapshot>();

        if (T3JsonParsers.TryGetArray(data, out JsonElement providersArr, "providers", "providerInstances"))
        {
            foreach (JsonElement pEl in providersArr.EnumerateArray())
            {
                ProviderKind kind = ProviderKindParser.Parse(T3JsonParsers.ReadString(pEl, "driver", "driverKind", "provider", "kind", "id"));
                if (kind == ProviderKind.Unknown)
                {
                    continue;
                }

                if (T3JsonParsers.TryGetObject(pEl, out JsonElement limitsObj, "usageLimits"))
                {
                    AddUsageSnapshotIfAny(result, kind, limitsObj);
                }
            }
        }

        if (T3JsonParsers.TryGetArray(data, out JsonElement sourcesArr, "usageLimitSources"))
        {
            foreach (JsonElement srcEl in sourcesArr.EnumerateArray())
            {
                if (!T3JsonParsers.TryGetArray(srcEl, out JsonElement accountsArr, "accounts"))
                {
                    continue;
                }

                foreach (JsonElement accEl in accountsArr.EnumerateArray())
                {
                    ProviderKind kind = ProviderKindParser.Parse(T3JsonParsers.ReadString(accEl, "driver", "provider"));
                    if (kind != ProviderKind.Unknown && T3JsonParsers.TryGetObject(accEl, out JsonElement limitsObj, "usageLimits"))
                    {
                        AddUsageSnapshotIfAny(result, kind, limitsObj);
                    }
                }
            }
        }

        return result;
    }

    private static void AddUsageSnapshotIfAny(
        Dictionary<ProviderKind, ProviderUsageSnapshot> target,
        ProviderKind kind,
        JsonElement limitsObj)
    {
        if (!T3JsonParsers.TryGetArray(limitsObj, out JsonElement windowsArr, "windows"))
        {
            return;
        }

        var windows = new List<UsageLimitWindow>();
        foreach (JsonElement wEl in windowsArr.EnumerateArray())
        {
            string id = T3JsonParsers.ReadString(wEl, "id") ?? Guid.NewGuid().ToString("N");
            string label = T3JsonParsers.ReadString(wEl, "label", "kind") ?? "Limit";
            double usedPercent = T3JsonParsers.ReadDouble(wEl, "usedPercent") ?? 0.0;
            DateTimeOffset? resetsAt = T3JsonParsers.ReadTimestamp(wEl, "resetsAt");
            double? durationMins = T3JsonParsers.ReadDouble(wEl, "windowDurationMins");
            TimeSpan? duration = durationMins.HasValue && durationMins.Value > 0
                ? TimeSpan.FromMinutes(durationMins.Value)
                : InferDefaultWindowDuration(label);

            windows.Add(new UsageLimitWindow(id, label, usedPercent, null, resetsAt, duration));
        }

        if (windows.Count > 0)
        {
            DateTimeOffset checkedAt = T3JsonParsers.ReadTimestamp(limitsObj, "checkedAt") ?? DateTimeOffset.UtcNow;
            target[kind] = new ProviderUsageSnapshot(
                kind,
                ProviderKindParser.ToDisplayName(kind),
                windows,
                checkedAt);
        }
    }

    private static TimeSpan? InferDefaultWindowDuration(string label)
    {
        string lower = label.ToLowerInvariant();
        if (lower.Contains("5h", StringComparison.Ordinal) || lower.Contains("session", StringComparison.Ordinal))
        {
            return TimeSpan.FromHours(5);
        }

        if (lower.Contains("week", StringComparison.Ordinal) || lower.Contains("7d", StringComparison.Ordinal))
        {
            return TimeSpan.FromDays(7);
        }

        if (lower.Contains("month", StringComparison.Ordinal) || lower.Contains("30d", StringComparison.Ordinal))
        {
            return TimeSpan.FromDays(30);
        }

        return null;
    }
}
