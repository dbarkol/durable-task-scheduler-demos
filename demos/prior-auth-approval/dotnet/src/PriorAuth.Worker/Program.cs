using Microsoft.DurableTask.Worker;
using Microsoft.DurableTask.Worker.AzureManaged;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PriorAuth.Shared;
using PriorAuth.Worker;

var builder = Host.CreateApplicationBuilder(args);

string connectionString = SchedulerConnection.Resolve(key => builder.Configuration[key]);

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

IHost host = builder.Build();
Console.WriteLine($"PriorAuth.Worker started. Scheduler: {connectionString}");
await host.RunAsync();
