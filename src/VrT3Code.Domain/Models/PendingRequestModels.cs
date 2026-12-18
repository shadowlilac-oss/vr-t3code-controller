namespace VrT3Code.Domain.Models;

public enum PendingRequestKind
{
    Approval = 0,
    UserInput = 1,
}

public enum ApprovalDecision
{
    Accept = 0,
    AcceptForSession = 1,
    Decline = 2,
    Cancel = 3,
}

public sealed record QuestionOption(
    string OptionId,
    string Label,
    string? Description = null);

public sealed record PendingQuestion(
    string QuestionId,
    string Header,
    string Prompt,
    IReadOnlyList<QuestionOption> Options,
    bool MultiSelect,
    bool AllowCustomAnswer);

public sealed record PendingInputItem(
    string RequestId,
    long ArrivalSequence,
    PendingRequestKind Kind,
    string ThreadId,
    string ThreadTitle,
    string ProjectName,
    string ProjectMonogram,
    string ProjectAccentHex,
    string EnvironmentName,
    ProviderKind Provider,
    DateTimeOffset CreatedAt,
    string? ApprovalTitle = null,
    string? ApprovalKindLabel = null,
    string? ApprovalCommandOrPath = null,
    string? ApprovalDetail = null,
    IReadOnlyList<PendingQuestion>? Questions = null)
{
    public bool CanUseVoiceInput(int questionIndex)
    {
        if (Kind != PendingRequestKind.UserInput || Questions is null)
        {
            return false;
        }

        if (questionIndex < 0 || questionIndex >= Questions.Count)
        {
            return false;
        }

        return Questions[questionIndex].AllowCustomAnswer;
    }
}
