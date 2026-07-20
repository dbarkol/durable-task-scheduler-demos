namespace PriorAuth.Shared;

// DTOs mirror contract/CONTRACT.md and openapi.yaml. Enum-like fields are plain strings (see the
// Urgencies/Decisions/FinalDecisions/Tiers constants) so the JSON wire format is identical across
// languages regardless of serializer settings.

public record Patient
{
    public string PatientId { get; init; } = "";
    public string DisplayName { get; init; } = "";
    public string? MemberId { get; init; }
    public string? DateOfBirth { get; init; }
}

public record CodedItem
{
    public string Code { get; init; } = "";
    public string Description { get; init; } = "";
}

public record Provider
{
    public string Name { get; init; } = "";
    public string? Npi { get; init; }
    public string? Facility { get; init; }
}

/// <summary>Orchestration input. The API assigns <see cref="RequestId"/> (used as the DTS instanceId) and <see cref="SubmittedAtUtc"/>.</summary>
public record PriorAuthRequest
{
    public string RequestId { get; init; } = "";
    public Patient Patient { get; init; } = new();
    public CodedItem Procedure { get; init; } = new();
    public CodedItem Diagnosis { get; init; } = new();
    public Provider RequestingProvider { get; init; } = new();
    public string? ClinicalNotes { get; init; }
    public string Urgency { get; init; } = Urgencies.Routine;
    public string SubmittedAtUtc { get; init; } = "";

    // Optional demo overrides for the human-approval windows (seconds). Defaults are applied in the
    // orchestrator; the UI "fast demo" toggle sets these low to show escalation/auto-deny quickly.
    public int? ReviewerTimeoutSeconds { get; init; }
    public int? SeniorTimeoutSeconds { get; init; }
}

public record EligibilityResult
{
    public bool IsEligible { get; init; }
    public string PlanName { get; init; } = "";
    public string? CoverageNotes { get; init; }
}

public record MedicalPolicyResult
{
    public bool MeetsPolicy { get; init; }
    public string PolicyReference { get; init; } = "";
    public string Recommendation { get; init; } = "";
    public string? Rationale { get; init; }
}

/// <summary>Payload of the <c>approval_response</c> / <c>senior_approval_response</c> external event.</summary>
public record ApprovalResponse
{
    public string Decision { get; init; } = Decisions.Approved;
    public string ReviewerName { get; init; } = "";
    public string? Rationale { get; init; }
    public string DecidedAtUtc { get; init; } = "";
}

public record TrailEntry
{
    public string Step { get; init; } = "";
    public string Detail { get; init; } = "";
    public string AtUtc { get; init; } = "";
}

/// <summary>
/// Orchestration custom status (a view-model for the reviewer UI). <see cref="Stage"/> is one of the
/// <see cref="CustomStatus"/> values; the check results are surfaced here so a reviewer can see them while the
/// request is still awaiting a decision (they are not in the final output until the orchestration completes).
/// </summary>
public record StatusUpdate
{
    public string Stage { get; init; } = "";
    public EligibilityResult? Eligibility { get; init; }
    public MedicalPolicyResult? Policy { get; init; }
}

/// <summary>Orchestration output.</summary>
public record PriorAuthResult
{
    public string RequestId { get; init; } = "";
    public string FinalDecision { get; init; } = "";
    public string? DecidedBy { get; init; }
    public EligibilityResult? Eligibility { get; init; }
    public MedicalPolicyResult? Policy { get; init; }
    public List<TrailEntry> Trail { get; init; } = new();
}
