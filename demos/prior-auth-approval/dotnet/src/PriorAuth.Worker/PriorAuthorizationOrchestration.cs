using Microsoft.DurableTask;
using PriorAuth.Shared;

namespace PriorAuth.Worker;

[DurableTask(TaskNames.Orchestration)]
public sealed class PriorAuthorizationOrchestration : TaskOrchestrator<PriorAuthRequest, PriorAuthResult>
{
    // Comfortable defaults for a live demo; a request can override them (e.g. the UI "fast demo" toggle)
    // to show the escalation/auto-deny path quickly. In production these would be hours or days.
    private const int DefaultReviewerTimeoutSeconds = 600;
    private const int DefaultSeniorTimeoutSeconds = 600;

    public override async Task<PriorAuthResult> RunAsync(TaskOrchestrationContext context, PriorAuthRequest input)
    {
        TimeSpan reviewerTimeout = TimeSpan.FromSeconds(input.ReviewerTimeoutSeconds ?? DefaultReviewerTimeoutSeconds);
        TimeSpan seniorTimeout = TimeSpan.FromSeconds(input.SeniorTimeoutSeconds ?? DefaultSeniorTimeoutSeconds);

        context.SetCustomStatus(new StatusUpdate { Stage = CustomStatus.RunningChecks });

        EligibilityResult eligibility = await context.CallActivityAsync<EligibilityResult>(
            TaskNames.RunEligibilityCheck,
            input);

        MedicalPolicyResult policy = await context.CallActivityAsync<MedicalPolicyResult>(
            TaskNames.EvaluateMedicalPolicy,
            input);

        var trail = new List<TrailEntry>
        {
            NewTrailEntry(context, "ChecksCompleted", "Eligibility and medical policy checks completed."),
        };

        context.SetCustomStatus(new StatusUpdate
        {
            Stage = CustomStatus.AwaitingReviewer,
            Eligibility = eligibility,
            Policy = policy,
        });

        ApprovalResponse? reviewerDecision = await WaitForDecision(
            context,
            EventNames.ApprovalResponse,
            reviewerTimeout);

        string finalDecision;
        string? decidedBy;

        if (reviewerDecision is not null)
        {
            finalDecision = reviewerDecision.Decision;
            decidedBy = reviewerDecision.ReviewerName;
            trail.Add(NewTrailEntry(
                context,
                "ReviewerDecision",
                $"{reviewerDecision.ReviewerName} decided {reviewerDecision.Decision}."));
        }
        else
        {
            trail.Add(NewTrailEntry(
                context,
                "Escalated",
                "Reviewer timeout expired; escalated to senior reviewer."));

            context.SetCustomStatus(new StatusUpdate
            {
                Stage = CustomStatus.AwaitingSeniorReviewer,
                Eligibility = eligibility,
                Policy = policy,
            });

            ApprovalResponse? seniorDecision = await WaitForDecision(
                context,
                EventNames.SeniorApprovalResponse,
                seniorTimeout);

            if (seniorDecision is not null)
            {
                finalDecision = seniorDecision.Decision;
                decidedBy = seniorDecision.ReviewerName;
                trail.Add(NewTrailEntry(
                    context,
                    "SeniorReviewerDecision",
                    $"{seniorDecision.ReviewerName} decided {seniorDecision.Decision}."));
            }
            else
            {
                finalDecision = FinalDecisions.AutoDenied;
                decidedBy = null;
                trail.Add(NewTrailEntry(
                    context,
                    "AutoDenied",
                    "Senior reviewer timeout expired; request was auto-denied."));
            }
        }

        var result = new PriorAuthResult
        {
            RequestId = input.RequestId,
            FinalDecision = finalDecision,
            DecidedBy = decidedBy,
            Eligibility = eligibility,
            Policy = policy,
            Trail = trail,
        };

        await context.CallActivityAsync(TaskNames.RecordDecision, result);
        await context.CallActivityAsync(TaskNames.NotifyProvider, result);

        context.SetCustomStatus(new StatusUpdate
        {
            Stage = CustomStatus.Completed,
            Eligibility = eligibility,
            Policy = policy,
        });

        return result;
    }

    private static TrailEntry NewTrailEntry(TaskOrchestrationContext context, string step, string detail)
    {
        return new TrailEntry
        {
            Step = step,
            Detail = detail,
            AtUtc = context.CurrentUtcDateTime.ToString("o"),
        };
    }

    private static async Task<ApprovalResponse?> WaitForDecision(
        TaskOrchestrationContext context,
        string eventName,
        TimeSpan timeout)
    {
        using var cts = new CancellationTokenSource();
        Task<ApprovalResponse> approval = context.WaitForExternalEvent<ApprovalResponse>(eventName);
        Task timer = context.CreateTimer(context.CurrentUtcDateTime.Add(timeout), cts.Token);
        Task winner = await Task.WhenAny(approval, timer);
        if (winner == approval)
        {
            cts.Cancel();
            return approval.Result;
        }

        return null;
    }
}
