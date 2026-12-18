using VrT3Code.Domain.Models;
using VrT3Code.Domain.State;

namespace VrT3Code.Domain.Ports;

public enum MessageDispatchMode
{
    StartImmediately = 0,
    SteerActive = 1,
    QueueAfterActive = 2,
}

public sealed record LaunchThreadRequest(
    string EnvironmentId,
    string ProjectId,
    ProviderKind Provider,
    string Prompt);

/// <summary>
/// Strictly backed by T3 Code (or the built-in offline demo simulator).
/// Never talks directly to raw LLM providers.
/// </summary>
public interface IT3Backend : IAsyncDisposable
{
    event Action<BackendSnapshot>? SnapshotChanged;

    BackendSnapshot CurrentSnapshot { get; }

    Task StartAsync(CancellationToken cancellationToken);

    Task SubscribeThreadAsync(string threadId, CancellationToken cancellationToken);

    Task DispatchMessageAsync(
        string threadId,
        string text,
        MessageDispatchMode dispatchMode,
        CancellationToken cancellationToken);

    Task InterruptRunAsync(string threadId, CancellationToken cancellationToken);

    Task SettleThreadAsync(string threadId, CancellationToken cancellationToken);

    Task RespondApprovalAsync(
        string threadId,
        string requestId,
        ApprovalDecision decision,
        CancellationToken cancellationToken);

    Task RespondUserInputAsync(
        string threadId,
        string requestId,
        IReadOnlyDictionary<string, string> answers,
        CancellationToken cancellationToken);

    Task<string?> LaunchThreadAsync(LaunchThreadRequest request, CancellationToken cancellationToken);
}
