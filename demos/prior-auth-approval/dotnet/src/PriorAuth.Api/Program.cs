using System.Text.Json;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.DurableTask;
using Microsoft.DurableTask.Client;
using Microsoft.DurableTask.Client.AzureManaged;
using PriorAuth.Shared;

const string CorsPolicyName = "DevFrontendCors";

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.UseUrls(Environment.GetEnvironmentVariable("ASPNETCORE_URLS") ?? "http://localhost:5080");

var connectionString = SchedulerConnection.Resolve(key => builder.Configuration[key]);

builder.Services.ConfigureHttpJsonOptions(ConfigureJson);
builder.Services.AddCors(options =>
{
    options.AddPolicy(CorsPolicyName, policy => policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod());
});
builder.Services.AddDurableTaskClient(clientBuilder => clientBuilder.UseDurableTaskScheduler(connectionString));

var app = builder.Build();

app.Logger.LogInformation("PriorAuth.Api connecting to Durable Task Scheduler: {ConnectionString}", connectionString);

app.UseCors(CorsPolicyName);

app.MapGet("/api/health", () => Results.Ok(new { status = "ok" }));

app.MapPost("/api/requests", async (PriorAuthRequest input, DurableTaskClient client) =>
{
    var requestId = $"PA-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..4].ToUpperInvariant()}";
    var request = input with
    {
        RequestId = requestId,
        SubmittedAtUtc = DateTimeOffset.UtcNow.ToString("o"),
    };

    var instanceId = await client.ScheduleNewOrchestrationInstanceAsync(
        TaskNames.Orchestration,
        request,
        new StartOrchestrationOptions { InstanceId = request.RequestId });

    return Results.Accepted($"/api/requests/{request.RequestId}", new SubmitResponse(request.RequestId, instanceId));
});

app.MapGet("/api/requests", async (string? status, DurableTaskClient client) =>
{
    var query = new OrchestrationQuery
    {
        Statuses = new[]
        {
            OrchestrationRuntimeStatus.Running,
            OrchestrationRuntimeStatus.Pending,
            OrchestrationRuntimeStatus.Completed,
            OrchestrationRuntimeStatus.Failed,
            OrchestrationRuntimeStatus.Terminated,
        },
        CreatedFrom = DateTimeOffset.UtcNow.AddDays(-7),
        FetchInputsAndOutputs = true,
    };

    var summaries = new List<RequestSummary>();
    await foreach (var metadata in client.GetAllInstancesAsync(query))
    {
        if (!TryReadMetadata(metadata, out var input, out var currentStatus) || input is null)
        {
            continue;
        }

        string? finalDecision = null;
        if (metadata.RuntimeStatus == OrchestrationRuntimeStatus.Completed)
        {
            // Some backends (e.g. the local emulator) don't hydrate outputs in list queries even with
            // FetchInputsAndOutputs=true. Fall back to a targeted fetch so the tracking view shows the outcome.
            finalDecision = TryReadOutput(metadata)?.FinalDecision;
            if (finalDecision is null)
            {
                var full = await client.GetInstanceAsync(metadata.InstanceId, getInputsAndOutputs: true);
                finalDecision = full is null ? null : TryReadOutput(full)?.FinalDecision;
            }
        }
        var summary = ToSummary(metadata, input, currentStatus, finalDecision);
        if (IsPendingFilter(status) && !IsReviewerStage(summary.Stage))
        {
            continue;
        }

        summaries.Add(summary);
    }

    return Results.Ok(summaries.OrderByDescending(summary => summary.SubmittedAtUtc));
});

app.MapGet("/api/requests/{id}", async (string id, DurableTaskClient client) =>
{
    var metadata = await client.GetInstanceAsync(id, getInputsAndOutputs: true);
    if (metadata is null || !TryReadMetadata(metadata, out var input, out var currentStatus) || input is null)
    {
        return Results.NotFound();
    }

    PriorAuthResult? output = null;
    if (metadata.RuntimeStatus == OrchestrationRuntimeStatus.Completed)
    {
        output = TryReadOutput(metadata);
    }

    var summary = ToSummary(metadata, input, currentStatus, output?.FinalDecision);
    var detail = new RequestDetail(
        summary.RequestId,
        summary.InstanceId,
        summary.PatientDisplay,
        summary.Procedure,
        summary.Urgency,
        summary.RuntimeStatus,
        summary.Stage,
        summary.SubmittedAtUtc,
        input,
        output?.Eligibility ?? currentStatus?.Eligibility,
        output?.Policy ?? currentStatus?.Policy,
        output?.FinalDecision,
        output?.DecidedBy,
        output?.Trail ?? []);

    return Results.Ok(detail);
});

app.MapPost("/api/requests/{id}/decision", async (string id, DecisionInput input, DurableTaskClient client) =>
{
    var metadata = await client.GetInstanceAsync(id, getInputsAndOutputs: true);
    if (metadata is null)
    {
        return Results.NotFound();
    }

    StatusUpdate? currentStatus = null;
    try
    {
        currentStatus = metadata.ReadCustomStatusAs<StatusUpdate>();
    }
    catch (JsonException)
    {
    }
    catch (InvalidOperationException)
    {
    }

    var eventName = input.Tier == Tiers.Senior || currentStatus?.Stage == CustomStatus.AwaitingSeniorReviewer
        ? EventNames.SeniorApprovalResponse
        : EventNames.ApprovalResponse;

    var response = new ApprovalResponse
    {
        Decision = input.Decision,
        ReviewerName = input.ReviewerName,
        Rationale = input.Rationale,
        DecidedAtUtc = DateTimeOffset.UtcNow.ToString("o"),
    };

    await client.RaiseEventAsync(id, eventName, response);
    return Results.Accepted();
});

app.Run();

static void ConfigureJson(JsonOptions options)
{
    options.SerializerOptions.PropertyNamingPolicy = SharedJson.Options.PropertyNamingPolicy ?? JsonNamingPolicy.CamelCase;
    options.SerializerOptions.PropertyNameCaseInsensitive = true;
    options.SerializerOptions.DefaultIgnoreCondition = SharedJson.Options.DefaultIgnoreCondition;
    foreach (var converter in SharedJson.Options.Converters)
    {
        options.SerializerOptions.Converters.Add(converter);
    }
}

static bool TryReadMetadata(OrchestrationMetadata metadata, out PriorAuthRequest? input, out StatusUpdate? currentStatus)
{
    input = null;
    currentStatus = null;

    try
    {
        input = metadata.ReadInputAs<PriorAuthRequest>();
        currentStatus = metadata.ReadCustomStatusAs<StatusUpdate>();
        return true;
    }
    catch (JsonException)
    {
        return false;
    }
    catch (InvalidOperationException)
    {
        return false;
    }
}

static PriorAuthResult? TryReadOutput(OrchestrationMetadata metadata)
{
    try
    {
        return metadata.ReadOutputAs<PriorAuthResult>();
    }
    catch (JsonException)
    {
        return null;
    }
    catch (InvalidOperationException)
    {
        return null;
    }
}

static RequestSummary ToSummary(OrchestrationMetadata metadata, PriorAuthRequest input, StatusUpdate? currentStatus, string? finalDecision = null) =>
    new(
        input.RequestId,
        metadata.InstanceId,
        input.Patient.DisplayName,
        input.Procedure.Description,
        input.Urgency,
        metadata.RuntimeStatus.ToString(),
        currentStatus?.Stage ?? string.Empty,
        input.SubmittedAtUtc,
        finalDecision);

static bool IsPendingFilter(string? status) => string.Equals(status, "pending", StringComparison.OrdinalIgnoreCase);

static bool IsReviewerStage(string stage) =>
    stage == CustomStatus.AwaitingReviewer || stage == CustomStatus.AwaitingSeniorReviewer;

public sealed record SubmitResponse(string RequestId, string InstanceId);

public sealed record RequestSummary(
    string RequestId,
    string InstanceId,
    string PatientDisplay,
    string Procedure,
    string Urgency,
    string RuntimeStatus,
    string Stage,
    string SubmittedAtUtc,
    string? FinalDecision);

public sealed record RequestDetail(
    string RequestId,
    string InstanceId,
    string PatientDisplay,
    string Procedure,
    string Urgency,
    string RuntimeStatus,
    string Stage,
    string SubmittedAtUtc,
    PriorAuthRequest Input,
    EligibilityResult? Eligibility,
    MedicalPolicyResult? Policy,
    string? FinalDecision,
    string? DecidedBy,
    List<TrailEntry> Trail);

public sealed record DecisionInput(string Decision, string ReviewerName, string? Rationale, string? Tier);
