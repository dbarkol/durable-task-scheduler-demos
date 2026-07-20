namespace PriorAuth.Shared;

/// <summary>
/// DTS names — the contract between client, worker, and any future (e.g. Python) vertical.
/// Must match contract/CONTRACT.md. Renaming any of these is a breaking change.
/// </summary>
public static class TaskNames
{
    public const string Orchestration = "PriorAuthorizationOrchestration";
    public const string RunEligibilityCheck = "RunEligibilityCheck";
    public const string EvaluateMedicalPolicy = "EvaluateMedicalPolicy";
    public const string RecordDecision = "RecordDecision";
    public const string NotifyProvider = "NotifyProvider";
}

public static class EventNames
{
    public const string ApprovalResponse = "approval_response";
    public const string SeniorApprovalResponse = "senior_approval_response";
}

/// <summary>Orchestration custom-status values; the reviewer inbox filters on these.</summary>
public static class CustomStatus
{
    public const string RunningChecks = "RunningChecks";
    public const string AwaitingReviewer = "AwaitingReviewer";
    public const string AwaitingSeniorReviewer = "AwaitingSeniorReviewer";
    public const string Completed = "Completed";
}

public static class Urgencies
{
    public const string Routine = "Routine";
    public const string Urgent = "Urgent";
}

public static class Decisions
{
    public const string Approved = "Approved";
    public const string Denied = "Denied";
}

public static class FinalDecisions
{
    public const string Approved = "Approved";
    public const string Denied = "Denied";
    public const string AutoDenied = "AutoDenied";
}

public static class Tiers
{
    public const string Reviewer = "reviewer";
    public const string Senior = "senior";
}
