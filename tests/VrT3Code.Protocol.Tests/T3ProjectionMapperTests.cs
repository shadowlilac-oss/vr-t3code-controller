using System.Text.Json;
using VrT3Code.Domain.Models;
using VrT3Code.Domain.State;
using VrT3Code.Protocol.Orchestration;
using Xunit;

namespace VrT3Code.Protocol.Tests;

public sealed class T3ProjectionMapperTests
{
    [Fact]
    public void MapsShellSnapshotThreadsUsageLimitsAndPendingCustomAnswerFlag()
    {
        const string json = """
        {
          "environments": [{ "environmentId": "env-1", "label": "build-linux", "isLocal": false, "connected": true }],
          "projects": [{ "id": "p-1", "environmentId": "env-1", "title": "api-server" }],
          "providers": [
            {
              "id": "antigravity",
              "driver": "antigravity",
              "label": "Antigravity",
              "usageLimits": {
                "checkedAt": "2026-12-18T00:00:00Z",
                "windows": [
                  { "id": "5h", "kind": "session", "label": "5h", "usedPercent": 42, "windowDurationMins": 300 }
                ]
              }
            }
          ],
          "threads": [
            {
              "id": "thr-1",
              "projectId": "p-1",
              "environmentId": "env-1",
              "title": "Session cache refactor",
              "status": "waiting",
              "modelSelection": { "provider": "antigravity", "model": "gemini-2.5-pro" },
              "pendingRequests": [
                {
                  "requestId": "req-q1",
                  "kind": "user_input",
                  "questions": [
                    {
                      "id": "q-only",
                      "header": "Mode",
                      "question": "Pick one",
                      "allowCustomAnswer": false,
                      "options": [{ "label": "Fast" }, { "label": "Safe" }]
                    }
                  ]
                }
              ]
            }
          ]
        }
        """;

        using JsonDocument doc = JsonDocument.Parse(json);
        var queue = new PendingInputQueue();
        MappedShellState mapped = T3ShellProjectionMapper.MapShellSnapshot(doc.RootElement, "env-1", "build-linux", queue);

        Assert.Single(mapped.Threads);
        Assert.Equal(ProviderKind.Antigravity, mapped.Threads[0].Provider);
        Assert.Single(mapped.PendingInputs);
        Assert.False(mapped.PendingInputs[0].CanUseVoiceInput(0));
        Assert.True(mapped.UsageByProvider.ContainsKey(ProviderKind.Antigravity));
        Assert.Equal(42.0, mapped.UsageByProvider[ProviderKind.Antigravity].Windows[0].UsedPercent);
    }

    [Fact]
    public void MapsThreadProjectionIntoGroupedToolsAndParagraphChunks()
    {
        const string json = """
        {
          "runs": [
            {
              "runId": "run-1",
              "status": "completed",
              "startedAt": "2026-12-18T00:00:00Z",
              "completedAt": "2026-12-18T00:01:30Z",
              "items": [
                { "id": "u1", "type": "user_message", "text": "Fix the build" },
                { "id": "t1", "type": "file_read", "status": "completed", "filePath": "Program.cs" },
                { "id": "t2", "type": "command_execution", "status": "failed", "command": "dotnet test", "error": "exit 1" },
                { "id": "a1", "type": "assistant_message", "text": "First paragraph.\n\nSecond paragraph.", "completed": true }
              ]
            }
          ]
        }
        """;

        using JsonDocument doc = JsonDocument.Parse(json);
        var mapper = new T3ThreadProjectionMapper();
        ThreadDetail detail = mapper.MapThreadProjection("thr-1", doc.RootElement, nowMs: 1000);

        Assert.Single(detail.Turns);
        IReadOnlyList<TurnEntry> entries = detail.Turns[0].Entries;
        Assert.Contains(entries, e => e.Kind == TurnEntryKind.ToolGroup && e.IsError && e.ToolSteps?.Count == 2);
        TurnEntry assistant = Assert.Single(entries, e => e.Kind == TurnEntryKind.AssistantMessage);
        Assert.Equal(2, assistant.Chunks?.Count);
    }

    [Fact]
    public void FiltersSettledSubagentsSideChatsAndArchivedThreadsFromShell()
    {
        const string json = """
        {
          "projects": [{ "id": "p-1", "title": "demo" }],
          "threads": [
            { "id": "active-1", "projectId": "p-1", "title": "Active thread", "status": "running", "settledOverride": null, "settledAt": null },
            { "id": "active-override", "projectId": "p-1", "title": "Reopened thread", "status": "completed", "settledOverride": "active", "settledAt": "2026-12-17T00:00:00Z" },
            { "id": "settled-1", "projectId": "p-1", "title": "Settled thread", "status": "completed", "settledOverride": "settled", "settledAt": "2026-12-18T00:00:00Z" },
            { "id": "settled-2", "projectId": "p-1", "title": "Auto-settled thread", "status": "completed", "settledOverride": null, "settledAt": "2026-12-18T00:00:00Z" },
            { "id": "sub-1", "projectId": "p-1", "title": "Subagent", "status": "running", "lineage": { "relationshipToParent": "subagent" } },
            { "id": "side-1", "projectId": "p-1", "title": "Side chat", "status": "completed", "lineage": { "sideChat": true } },
            { "id": "arch-1", "projectId": "p-1", "title": "Archived", "status": "completed", "archivedAt": "2026-12-18T00:00:00Z" }
          ]
        }
        """;

        using JsonDocument doc = JsonDocument.Parse(json);
        MappedShellState mapped = T3ShellProjectionMapper.MapShellSnapshot(doc.RootElement, "env-1", "local", new PendingInputQueue());

        Assert.Equal(2, mapped.Threads.Count);
        Assert.Contains(mapped.Threads, t => t.ThreadId == "active-1" && t.Status == ThreadActivityStatus.Working);
        Assert.Contains(mapped.Threads, t => t.ThreadId == "active-override" && t.Status == ThreadActivityStatus.Done);
    }

    [Fact]
    public void MapsT3V2BoundedProjectionWithSiblingThreadObjectAndDedupedMessages()
    {
        const string json = """
        {
          "snapshotSequence": 42,
          "projection": {
            "thread": { "id": "thr-v2", "title": "Real v2 thread" },
            "runs": [],
            "messages": [
              { "id": "m1", "role": "user", "text": "Run the tests" },
              { "id": "m2", "role": "assistant", "text": "All tests pass.\n\nReady to ship." }
            ],
            "visibleTurnItems": [
              {
                "position": 0,
                "visibility": "local",
                "item": { "id": "i1", "type": "user_message", "messageId": "m1", "text": "", "textOmitted": true }
              },
              {
                "position": 1,
                "visibility": "local",
                "item": { "id": "i2", "type": "command_execution", "status": "completed", "input": "dotnet test", "description": "Run tests" }
              },
              {
                "position": 2,
                "visibility": "local",
                "item": { "id": "i3", "type": "assistant_message", "messageId": "m2", "text": "", "textOmitted": true, "streaming": false }
              }
            ]
          }
        }
        """;

        using JsonDocument doc = JsonDocument.Parse(json);
        var mapper = new T3ThreadProjectionMapper();
        ThreadDetail detail = mapper.MapThreadProjection("thr-v2", doc.RootElement, nowMs: 1000);

        Assert.Single(detail.Turns);
        Assert.Equal(3, detail.Turns[0].Entries.Count);
        Assert.Equal("Run the tests", detail.Turns[0].Entries[0].Text);
        Assert.Equal(TurnEntryKind.ToolGroup, detail.Turns[0].Entries[1].Kind);
        Assert.Equal("All tests pass.\n\nReady to ship.", detail.Turns[0].Entries[2].Text);
    }
}
