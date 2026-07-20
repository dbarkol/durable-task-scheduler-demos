using Microsoft.DurableTask;
using Microsoft.DurableTask.Client;
using Microsoft.DurableTask.Worker;
using Microsoft.DurableTask.Worker.AzureManaged;
using Microsoft.DurableTask.Client.AzureManaged;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PriorAuth.Shared;
using PriorAuth.Worker;

namespace PriorAuth.Tests;

public sealed class OrchestrationIntegrationTests : IClassFixture<PriorAuthHostFixture>
{
    private readonly PriorAuthHostFixture fixture;

    public OrchestrationIntegrationTests(PriorAuthHostFixture fixture)
    {
        this.fixture = fixture;
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task ApprovedHappyPath_CompletesWithApprovedDecision()
    {
        string instanceId = $"test-approve-{Guid.NewGuid():N}";
        PriorAuthRequest request = CreateRequest(instanceId);

        await fixture.Client.ScheduleNewOrchestrationInstanceAsync(
            TaskNames.Orchestration,
            request,
            new StartOrchestrationOptions { InstanceId = instanceId });

        await WaitForStageAsync(instanceId, CustomStatus.AwaitingReviewer);

        await fixture.Client.RaiseEventAsync(
            instanceId,
            EventNames.ApprovalResponse,
            new ApprovalResponse
            {
                Decision = Decisions.Approved,
                ReviewerName = "Dr. Test",
                DecidedAtUtc = DateTimeOffset.UtcNow.ToString("o"),
            });

        PriorAuthResult result = await WaitForResultAsync(instanceId);

        Assert.Equal(FinalDecisions.Approved, result.FinalDecision);
        Assert.Equal("Dr. Test", result.DecidedBy);
        Assert.NotEmpty(result.Trail);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task DeniedPath_CompletesWithDeniedDecision()
    {
        string instanceId = $"test-deny-{Guid.NewGuid():N}";
        PriorAuthRequest request = CreateRequest(instanceId);

        await fixture.Client.ScheduleNewOrchestrationInstanceAsync(
            TaskNames.Orchestration,
            request,
            new StartOrchestrationOptions { InstanceId = instanceId });

        await WaitForStageAsync(instanceId, CustomStatus.AwaitingReviewer);

        await fixture.Client.RaiseEventAsync(
            instanceId,
            EventNames.ApprovalResponse,
            new ApprovalResponse
            {
                Decision = Decisions.Denied,
                ReviewerName = "Dr. Denial",
                DecidedAtUtc = DateTimeOffset.UtcNow.ToString("o"),
            });

        PriorAuthResult result = await WaitForResultAsync(instanceId);

        Assert.Equal(FinalDecisions.Denied, result.FinalDecision);
        Assert.Equal("Dr. Denial", result.DecidedBy);
        Assert.NotEmpty(result.Trail);
    }

    // NOTE: The timeout/escalation/auto-deny path uses two 60-second timers and is validated manually via the demo script.

    private async Task WaitForStageAsync(string instanceId, string expectedStage)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));

        while (!cts.IsCancellationRequested)
        {
            OrchestrationMetadata? metadata = await fixture.Client.GetInstanceAsync(
                instanceId,
                getInputsAndOutputs: true,
                cts.Token);

            StatusUpdate? status = metadata?.ReadCustomStatusAs<StatusUpdate>();
            if (status?.Stage == expectedStage)
            {
                return;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), cts.Token);
        }

        throw new TimeoutException($"Timed out waiting for {instanceId} to reach stage {expectedStage}.");
    }

    private async Task<PriorAuthResult> WaitForResultAsync(string instanceId)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        OrchestrationMetadata metadata = await fixture.Client.WaitForInstanceCompletionAsync(
            instanceId,
            getInputsAndOutputs: true,
            cts.Token);

        PriorAuthResult? result = metadata.ReadOutputAs<PriorAuthResult>();
        Assert.NotNull(result);
        return result;
    }

    private static PriorAuthRequest CreateRequest(string requestId) =>
        new()
        {
            RequestId = requestId,
            Patient = new Patient
            {
                PatientId = "patient-integration",
                DisplayName = "Integration Patient",
                MemberId = "MEM-INT-123",
                DateOfBirth = "1980-01-01",
            },
            Procedure = new CodedItem
            {
                Code = "27447",
                Description = "Total knee arthroplasty",
            },
            Diagnosis = new CodedItem
            {
                Code = "M17.11",
                Description = "Unilateral primary osteoarthritis, right knee",
            },
            RequestingProvider = new Provider
            {
                Name = "Dr. Integration",
                Npi = "1234567890",
                Facility = "Contoso Orthopedics",
            },
            ClinicalNotes = "Patient has failed conservative therapy.",
            Urgency = Urgencies.Routine,
            SubmittedAtUtc = DateTimeOffset.UtcNow.ToString("o"),
        };
}

public sealed class PriorAuthHostFixture : IAsyncLifetime
{
    private const string DefaultConnectionString = "Endpoint=http://localhost:8080;TaskHub=default;Authentication=None";

    private IHost? host;

    public DurableTaskClient Client =>
        host?.Services.GetRequiredService<DurableTaskClient>()
        ?? throw new InvalidOperationException("The test host has not been initialized.");

    public async Task InitializeAsync()
    {
        string connectionString =
            Environment.GetEnvironmentVariable("DURABLE_TASK_SCHEDULER_CONNECTION_STRING")
            ?? DefaultConnectionString;

        HostApplicationBuilder builder = Host.CreateApplicationBuilder();

        builder.Services.AddDurableTaskWorker()
            .AddTasks(registry =>
            {
                registry.AddOrchestrator<PriorAuthorizationOrchestration>();
                registry.AddActivity<RunEligibilityCheck>();
                registry.AddActivity<EvaluateMedicalPolicy>();
                registry.AddActivity<RecordDecision>();
                registry.AddActivity<NotifyProvider>();
            })
            .UseDurableTaskScheduler(connectionString);

        builder.Services.AddDurableTaskClient(clientBuilder =>
            clientBuilder.UseDurableTaskScheduler(connectionString));

        host = builder.Build();
        await host.StartAsync();
    }

    public async Task DisposeAsync()
    {
        if (host is null)
        {
            return;
        }

        await host.StopAsync();
        host.Dispose();
    }
}
