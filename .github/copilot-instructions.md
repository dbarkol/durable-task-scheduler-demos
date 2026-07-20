# Copilot instructions — durable-task-scheduler-demos

> **Status: active.** This repo hosts a **collection of demos** for the **Azure Durable Task Scheduler (DTS)**,
> built on the **portable Durable Task SDK**. Each demo is self-contained under `demos/<name>/`. The first demo
> is **`prior-auth-approval`** (human-in-the-loop / external events). Update this file as demos land.

## What this project is

A set of customer-facing / learning demos of **Azure Durable Task Scheduler**, using the standalone (portable)
Durable Task SDK. Conventions across demos:

- **Local-first**: every demo runs against the DTS **emulator** (Docker) with no Azure resources required.
- **Azure is phase 2**: managed DTS backend with Managed Identity; hosting target (Container Apps vs AKS) is
  deferred per-demo. Only the **connection string** changes between local and Azure — never fork app logic.
- **.NET today, Python-friendly**: backends are C#/.NET now. Demos are structured so a **Python** vertical can be
  added later against the **same language-neutral contract** (`contract/`) — so UIs stay backend-agnostic.
- **UI demos talk to a REST contract**: a React + TypeScript frontend targets a documented REST + event/task-name
  contract, never SDK- or language-specific behavior.

## Core architecture (the big picture)

DTS separates *where orchestration state lives* (the managed scheduler) from *where your code runs* (your app).
Five concepts, spread across multiple projects, must be understood together:

| Concept | Role |
| --- | --- |
| **Scheduler** | Managed Azure backend that stores orchestration state and dispatches work. Locally, the emulator stands in for it. |
| **Task hub** | Logical container for orchestrations/activities inside a scheduler. Emulator default hub is `default`. |
| **Worker** | Long-running process that hosts and executes **orchestrators** and **activities**. Deployed with multiple replicas on AKS. |
| **Client** | Starts orchestrations and queries their status. Deployed as a separate process/replica from the worker. |
| **Orchestrator / Activity** | Orchestrators define the workflow (control flow); activities do the actual work (I/O, side effects). |

**Client and worker are separate deployables** (separate processes, separate pods on AKS). They communicate only
through the scheduler/task hub — never directly. Keep orchestration/activity/DTO definitions in a **shared library**
referenced by both so names and signatures stay in sync.

## Planned repository structure (per demo)

```
demos/
  <demo-name>/
    contract/          # Language-neutral seam: openapi.yaml + CONTRACT.md (names + DTO shapes)
    frontend/          # React + TypeScript (Vite); backend-agnostic (VITE_API_BASE_URL)
    dotnet/
      src/
        *.Shared/      # DTOs + orchestration/activity/event/status name constants (mirror contract)
        *.Worker/      # AddDurableTaskWorker host — orchestrators + activities
        *.Api/         # AddDurableTaskClient host — REST BFF: schedule, query, raise events
      tests/           # Unit + integration tests (integration tests require the emulator)
    python/            # (future) parallel vertical against the same contract
    infra/             # (phase 2) azd + Bicep — managed identity; hosting TBD
    docker-compose.yml # Convenience: emulator + worker + api + frontend
```

The **client is a REST API/BFF** (`*.Api`), not a console app — the React frontend calls it, and it in turn is
the DTS client (schedules orchestrations, queries instances, raises external events).

## Key NuGet packages

- `Microsoft.DurableTask.Worker.AzureManaged` — worker host + `UseDurableTaskScheduler(...)`.
- `Microsoft.DurableTask.Client.AzureManaged` — client + `UseDurableTaskScheduler(...)`.

The `.AzureManaged` packages are what connect to DTS (emulator or cloud). Prefer them over hand-rolled gRPC wiring.

## Build, test, and run

Commands are shown for the first demo, `demos/prior-auth-approval/`. Backends target **net8.0**; DTS packages
are pinned to **1.24.2**.

```bash
# .NET (from demos/<name>/dotnet)
dotnet build                                                   # build the demo solution
dotnet test                                                    # run all tests
dotnet test --filter "FullyQualifiedName~<TestName>"           # run a single test
dotnet run --project src/PriorAuth.Worker                      # start the worker (emulator must be running)
dotnet run --project src/PriorAuth.Api                         # start the API/BFF (emulator must be running)

# Frontend (from demos/<name>/frontend)
npm install && npm run dev                                     # start the React dev server
```

Integration tests and any local run require the **emulator to be running first** (see below).

## Local development (emulator)

```bash
docker pull mcr.microsoft.com/dts/dts-emulator:latest
docker run --name dtsemulator -d -p 8080:8080 -p 8082:8082 mcr.microsoft.com/dts/dts-emulator:latest
```

- gRPC endpoint: `http://localhost:8080`  •  Dashboard (watch orchestrations live): `http://localhost:8082`
- Default task hub: `default`
- Connection string (no auth locally):

```
DURABLE_TASK_SCHEDULER_CONNECTION_STRING="Endpoint=http://localhost:8080;TaskHub=default;Authentication=None"
```

Code reads this connection string from configuration and passes it to `UseDurableTaskScheduler(connectionString)`.
When no environment variables are set, sample code defaults to the emulator — keep that convenience for local dev.

## Azure deployment (phase 2)

Azure hosting is **deferred** and stubbed per demo (`infra/` + a phase-2 README). The likely targets are
**Azure Container Apps** (simplest for a multi-container UI demo) or **AKS** (mirrors the official
`DocumentProcessingOnAKS` sample, where **`azd up`** provisions an AKS cluster, ACR, a DTS scheduler
(Consumption SKU), a VNet, and a user-assigned managed identity with **federated credentials** for Workload
Identity). Whichever is chosen, apps switch to Managed Identity by **connection string only**.

```bash
azd up                                                   # provision + deploy (from the infra/azd root)
azd env get-values | grep -E "RESOURCE_GROUP|AKS_NAME"   # discover deployed names
az aks get-credentials --resource-group <rg> --name <aks>
kubectl get pods
kubectl logs -l app=client --tail=30
kubectl logs -l app=worker --tail=30
```

In the cloud, apps authenticate with **Managed Identity / Workload Identity** — never connection secrets:

```
DURABLE_TASK_SCHEDULER_CONNECTION_STRING="Endpoint=https://<name>.<region>.durabletask.io;Authentication=ManagedIdentity;ClientID=<identity-client-id>"
TASKHUB_NAME="<task-hub>"
```

- System-assigned identity: omit `;ClientID=...`.
- **AKS pods must carry the label `azure.workload.identity/use: "true"`** and reference the federated service
  account, or they fail on restart.
- Get values via `az durabletask scheduler show ... --query 'properties.endpoint'` and
  `az identity show ... --query 'clientId'`.

## Conventions specific to DTS / this repo

- **The `contract/` folder is the source of truth.** Orchestration/activity/external-event/custom-status names
  and DTO JSON shapes live in `contract/CONTRACT.md` (+ `openapi.yaml`). `*.Shared` constants and any future
  Python vertical must mirror it exactly. Changing a name there is a breaking change.
- **Frontend is backend-agnostic.** React talks to the REST contract via `VITE_API_BASE_URL`; it must not depend
  on .NET- or Python-specific behavior so backends can be swapped.
- **Orchestrators must be deterministic and replay-safe.** They are re-executed on every replay, so inside an
  orchestrator do **not** call `DateTime.Now`, `Guid.NewGuid()`, `Random`, direct I/O, or non-deterministic APIs.
  Push all of that into **activities**. Use the orchestration context for time/sub-orchestration/GUIDs.
- **Environment differences live in the connection string only.** Local vs. AKS must not branch app logic.
- **Register tasks via DI**, then attach the scheduler:
  ```csharp
  builder.Services.AddDurableTaskWorker()
      .AddTasks(registry =>
      {
          registry.AddOrchestrator<MyOrchestration>();
          registry.AddActivity<MyActivity>();
      })
      .UseDurableTaskScheduler(connectionString);

  builder.Services.AddDurableTaskClient()
      .UseDurableTaskScheduler(connectionString);
  ```
- **Keep orchestrator/activity names stable.** They are the contract between client and worker; renaming a class
  changes the registered task name and breaks in-flight orchestrations. Share these types via `<Demo>.Shared`.
- **Set an orchestration version** when using versioning: `builder.UseDefaultVersion("1.0.0");`.

## Reference

- Durable Task SDKs overview: https://learn.microsoft.com/azure/durable-task/sdks/durable-task-overview
- Portable SDK quickstart: https://learn.microsoft.com/azure/durable-task/sdks/quickstart-portable-durable-task-sdks
- Host a .NET app on AKS: https://learn.microsoft.com/azure/durable-task/sdks/quickstart-aks-durable-task-scheduler
- Configure managed identity: https://learn.microsoft.com/azure/durable-task/scheduler/durable-task-scheduler-identity
- Samples repo (`DocumentProcessingOnAKS`, `fan-out-fan-in`, etc.): https://github.com/Azure-Samples/Durable-Task-Scheduler
