using Microsoft.DurableTask;
using Microsoft.Extensions.Logging;
using PriorAuth.Shared;

namespace PriorAuth.Worker;

[DurableTask(TaskNames.RunEligibilityCheck)]
public sealed class RunEligibilityCheck : TaskActivity<PriorAuthRequest, EligibilityResult>
{
    public override async Task<EligibilityResult> RunAsync(TaskActivityContext context, PriorAuthRequest input)
    {
        await Task.Delay(500);

        return new EligibilityResult
        {
            IsEligible = !string.IsNullOrWhiteSpace(input.Patient.MemberId),
            PlanName = "Contoso PPO Gold",
            CoverageNotes = "Active medical coverage verified for prior authorization review.",
        };
    }
}

[DurableTask(TaskNames.EvaluateMedicalPolicy)]
public sealed class EvaluateMedicalPolicy : TaskActivity<PriorAuthRequest, MedicalPolicyResult>
{
    public override async Task<MedicalPolicyResult> RunAsync(TaskActivityContext context, PriorAuthRequest input)
    {
        await Task.Delay(500);

        string procedureCode = input.Procedure.Code;

        return new MedicalPolicyResult
        {
            MeetsPolicy = true,
            PolicyReference = "MP-ORTHO-014",
            Recommendation = "Approve",
            Rationale = $"Procedure {procedureCode} meets medical necessity criteria for this demo policy.",
        };
    }
}

[DurableTask(TaskNames.RecordDecision)]
public sealed class RecordDecision : TaskActivity<PriorAuthResult, string>
{
    private readonly ILogger<RecordDecision> logger;

    public RecordDecision(ILogger<RecordDecision> logger)
    {
        this.logger = logger;
    }

    public override Task<string> RunAsync(TaskActivityContext context, PriorAuthResult input)
    {
        logger.LogInformation("Recorded decision for request {RequestId}: {FinalDecision}", input.RequestId, input.FinalDecision);
        return Task.FromResult("recorded");
    }
}

[DurableTask(TaskNames.NotifyProvider)]
public sealed class NotifyProvider : TaskActivity<PriorAuthResult, string>
{
    private readonly ILogger<NotifyProvider> logger;

    public NotifyProvider(ILogger<NotifyProvider> logger)
    {
        this.logger = logger;
    }

    public override Task<string> RunAsync(TaskActivityContext context, PriorAuthResult input)
    {
        logger.LogInformation("Notified provider for request {RequestId}: {FinalDecision}", input.RequestId, input.FinalDecision);
        return Task.FromResult("notified");
    }
}
