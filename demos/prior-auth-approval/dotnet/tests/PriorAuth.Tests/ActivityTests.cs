using PriorAuth.Shared;
using PriorAuth.Worker;

namespace PriorAuth.Tests;

public sealed class ActivityTests
{
    [Theory]
    [InlineData("MEM-123", true)]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    public async Task RunEligibilityCheck_ReturnsEligibilityBasedOnMemberId(string? memberId, bool expected)
    {
        var activity = new RunEligibilityCheck();
        PriorAuthRequest request = CreateRequest(memberId: memberId);

        // These activities do not use TaskActivityContext, so null is safe for focused unit tests.
        EligibilityResult result = await activity.RunAsync(null!, request);

        Assert.Equal(expected, result.IsEligible);
    }

    [Fact]
    public async Task EvaluateMedicalPolicy_ReturnsPolicyReferenceAndEchoesProcedureCode()
    {
        var activity = new EvaluateMedicalPolicy();
        PriorAuthRequest request = CreateRequest(procedureCode: "27447");

        // These activities do not use TaskActivityContext, so null is safe for focused unit tests.
        MedicalPolicyResult result = await activity.RunAsync(null!, request);

        Assert.False(string.IsNullOrWhiteSpace(result.PolicyReference));
        Assert.Contains(request.Procedure.Code, result.Rationale);
    }

    private static PriorAuthRequest CreateRequest(string? memberId = "MEM-123", string procedureCode = "97110") =>
        new()
        {
            RequestId = $"unit-{Guid.NewGuid():N}",
            Patient = new Patient
            {
                PatientId = "patient-1",
                DisplayName = "Test Patient",
                MemberId = memberId,
            },
            Procedure = new CodedItem
            {
                Code = procedureCode,
                Description = "Physical therapy",
            },
            Diagnosis = new CodedItem
            {
                Code = "M25.561",
                Description = "Pain in right knee",
            },
            RequestingProvider = new Provider
            {
                Name = "Dr. Unit",
                Npi = "1234567890",
                Facility = "Contoso Clinic",
            },
            ClinicalNotes = "Demo unit-test request.",
            Urgency = Urgencies.Routine,
            SubmittedAtUtc = DateTimeOffset.UtcNow.ToString("o"),
        };
}
