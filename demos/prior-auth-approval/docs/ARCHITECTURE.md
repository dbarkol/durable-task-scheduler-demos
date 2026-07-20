# Architecture — Prior Authorization (human-in-the-loop) DTS demo

This demo showcases the **Azure Durable Task Scheduler (DTS)** *external-event* (human-in-the-loop) pattern with a
realistic healthcare **prior-authorization** workflow. A provider submits a request, automated checks run, a
clinical **reviewer** approves or denies, and a **durable timer** escalates to a senior reviewer — then auto-denies —
if no one acts in time.

> Synthetic / de-identified data only. Not for real PHI.

For the run-it guide see [`RUNNING-LOCALLY.md`](RUNNING-LOCALLY.md). For the exact names and payloads see
[`../contract/CONTRACT.md`](../contract/CONTRACT.md).

---

## 1. The big picture

DTS separates **where orchestration state lives** (the managed scheduler; locally, the emulator) from **where your
code runs** (your worker and client processes). Nothing talks to anything else directly — everything flows through
the scheduler / task hub.

```mermaid
flowchart LR
    User([Provider / Reviewer])
    subgraph Browser
      FE[React frontend<br/>Vite · :5173]
    end
    subgraph API_Process["PriorAuth.Api — DTS client / BFF · :5080"]
      API[REST endpoints<br/>DurableTaskClient]
    end
    subgraph Scheduler["DTS emulator (scheduler + task hub 'default')"]
      HUB[(Orchestration state,<br/>history, timers, events)]
      DASH[Dashboard · :8082]
    end
    subgraph Worker_Process["PriorAuth.Worker — long-running host"]
      ORCH[PriorAuthorizationOrchestration]
      ACT[4 activities]
    end

    User -->|HTTP| FE
    FE -->|REST · VITE_API_BASE_URL| API
    API -->|"schedule / query / raise event (gRPC :8080)"| HUB
    Worker_Process -->|"poll for work / report results (gRPC :8080)"| HUB
    HUB --> ORCH --> ACT
    DASH -. observe .-> HUB
```

**Key idea:** the **client** (API) and the **worker** are *separate deployables* (separate processes; separate pods
in Azure). They never call each other. The client **schedules** orchestrations and **raises events**; the worker
**executes** them. The scheduler is the only thing in the middle.

---

## 2. Components

| Component | Project / path | Role |
| --- | --- | --- |
| **Frontend** | `frontend/` (React + TypeScript, Vite) | Three tabs: Provider (new request), Reviewer (inbox), Tracking (all requests). Backend-agnostic — talks only to the REST contract via `VITE_API_BASE_URL`. |
| **API / BFF** | `dotnet/src/PriorAuth.Api` | ASP.NET minimal API. Hosts the **`DurableTaskClient`**: schedules orchestrations, queries instances for the inbox/tracking views, and raises the reviewer/senior decision events. |
| **Worker** | `dotnet/src/PriorAuth.Worker` | Long-running host. Registers and runs the **orchestrator** + **four activities**. Deployed with multiple replicas in production. |
| **Shared** | `dotnet/src/PriorAuth.Shared` | DTO records + the **`TaskNames`/`EventNames`/`CustomStatus`** constants. Referenced by both worker and API so names/signatures stay in sync. |
| **Scheduler** | DTS **emulator** (Docker) locally; managed DTS in Azure | Stores orchestration state, history, durable timers, and buffered external events. Dispatches work to the worker. |
| **Contract** | `contract/CONTRACT.md` + `openapi.yaml` | The language-neutral seam. Source of truth for names, DTO shapes, and the REST API. |

The worker and API each read a **connection string** from `DURABLE_TASK_SCHEDULER_CONNECTION_STRING`, defaulting to
the local emulator (`Endpoint=http://localhost:8080;TaskHub=default;Authentication=None`). **This is the only thing
that changes between local and Azure** — no application logic branches per environment.

---

## 3. The orchestration workflow

The orchestrator (`PriorAuthorizationOrchestration`) is a `TaskOrchestrator<PriorAuthRequest, PriorAuthResult>`. It
runs two automated checks, then *waits for a human*, racing each wait against a **durable timer**.

```mermaid
sequenceDiagram
    autonumber
    participant FE as Frontend
    participant API as PriorAuth.Api (client)
    participant DTS as Scheduler / task hub
    participant O as Orchestrator
    participant A as Activities

    FE->>API: POST /api/requests
    API->>DTS: ScheduleNewOrchestrationInstanceAsync(instanceId = requestId)
    DTS->>O: start
    O->>O: SetCustomStatus("RunningChecks")
    O->>A: RunEligibilityCheck
    O->>A: EvaluateMedicalPolicy
    O->>O: SetCustomStatus("AwaitingReviewer", + results)

    Note over O,DTS: race external event vs durable timer
    alt Reviewer decides in time
        FE->>API: POST /api/requests/{id}/decision
        API->>DTS: RaiseEventAsync("approval_response")
        DTS-->>O: approval_response
    else Reviewer timeout (default 600s)
        DTS-->>O: timer fires → escalate
        O->>O: SetCustomStatus("AwaitingSeniorReviewer")
        alt Senior decides in time
            FE->>API: POST /decision (tier=senior)
            API->>DTS: RaiseEventAsync("senior_approval_response")
            DTS-->>O: senior_approval_response
        else Senior timeout (default 600s)
            DTS-->>O: timer fires → finalDecision = AutoDenied
        end
    end

    O->>A: RecordDecision
    O->>A: NotifyProvider
    O->>O: SetCustomStatus("Completed")
    O-->>DTS: return PriorAuthResult
    API->>DTS: GetInstanceAsync / GetAllInstancesAsync (Tracking + Inbox)
```

### Stages (custom status)

The orchestrator publishes a `StatusUpdate` view-model via `SetCustomStatus`, so the reviewer UI can see the
automated check results **before** the orchestration completes (i.e. while it's still `AwaitingReviewer`).

```mermaid
stateDiagram-v2
    [*] --> RunningChecks
    RunningChecks --> AwaitingReviewer: eligibility + policy done
    AwaitingReviewer --> Completed: approval_response (Approved/Denied)
    AwaitingReviewer --> AwaitingSeniorReviewer: reviewer timeout
    AwaitingSeniorReviewer --> Completed: senior_approval_response (Approved/Denied)
    AwaitingSeniorReviewer --> Completed: senior timeout → AutoDenied
    Completed --> [*]
```

`finalDecision` ends up as one of `Approved` · `Denied` · `AutoDenied`.

### The human-in-the-loop primitive

The wait is a race between an external event and a durable timer (from `WaitForDecision`):

```csharp
Task<ApprovalResponse> approval = context.WaitForExternalEvent<ApprovalResponse>(eventName);
Task timer = context.CreateTimer(context.CurrentUtcDateTime.Add(timeout), cts.Token);
Task winner = await Task.WhenAny(approval, timer);   // event wins → decision; timer wins → escalate/auto-deny
```

The timer is **durable**: it is owned by the scheduler, not the worker process. Kill the worker mid-wait, bring it
back, and the orchestration resumes exactly where it left off — the timer still fires on schedule.

---

## 4. Activities

Activities do the actual work and hold **all** non-determinism (I/O, delays, side effects). The orchestrator only
coordinates them.

| Activity | Signature | What it does (demo) |
| --- | --- | --- |
| `RunEligibilityCheck` | `PriorAuthRequest → EligibilityResult` | Simulates an eligibility lookup (500 ms delay), verifies member coverage. |
| `EvaluateMedicalPolicy` | `PriorAuthRequest → MedicalPolicyResult` | Simulates a medical-policy check (500 ms delay), returns a recommendation. |
| `RecordDecision` | `PriorAuthResult → string` | Persists the outcome (writes to console in the demo). |
| `NotifyProvider` | `PriorAuthResult → string` | Notifies the requesting provider (writes to console in the demo). |

In a real system these would call an eligibility service, a policy engine, a database, and a notification service.

---

## 5. Determinism & replay-safety

Orchestrators are **re-executed on every replay**, so they must be deterministic. This demo follows the rules:

- **No** `DateTime.Now`, `Guid.NewGuid()`, `Random`, or direct I/O inside the orchestrator. Timestamps use
  `context.CurrentUtcDateTime`; all lookups/side effects live in activities.
- **Configurable timeouts are replay-safe** because they are read from the orchestration **input**
  (`input.ReviewerTimeoutSeconds ?? 600`, `input.SeniorTimeoutSeconds ?? 600`). The input is fixed for the life of
  the instance, so every replay computes the same `TimeSpan`.
- **Task/event/status names are constants** in `PriorAuth.Shared` (`TaskNames`, `EventNames`, `CustomStatus`).
  Renaming a class or a string would change the registered task name and break in-flight instances — so they are
  treated as a stable contract shared by worker and client.

---

## 6. The REST seam (client ↔ frontend)

The API is a thin **backend-for-frontend** over the `DurableTaskClient`. It also keeps the UI backend-agnostic so a
future Python vertical can be swapped in behind the same endpoints (see [`../python/README.md`](../python/README.md)).

| Method + path | DTS client call |
| --- | --- |
| `POST /api/requests` | `ScheduleNewOrchestrationInstanceAsync` — **`instanceId = requestId`** (one id everywhere) |
| `GET /api/requests?status=pending\|all` | `GetAllInstancesAsync(OrchestrationQuery)` — inbox / tracking |
| `GET /api/requests/{id}` | `GetInstanceAsync(id, getInputsAndOutputs: true)` — detail + trail |
| `POST /api/requests/{id}/decision` | `RaiseEventAsync(id, "approval_response" \| "senior_approval_response", …)` |
| `GET /api/health` | — (liveness) |

- The API infers the event **tier** from the instance's current custom status (or an explicit `tier` field), so a
  decision on an escalated request routes to `senior_approval_response` automatically.
- **Emulator quirk handled here:** the local emulator does not hydrate orchestration **outputs** in list queries even
  with `FetchInputsAndOutputs=true`. The list endpoint therefore does a targeted `GetInstanceAsync` for completed
  instances so the Tracking view can show the final decision.

---

## 7. Runtime topology & ports

| Piece | Local port | Notes |
| --- | --- | --- |
| Emulator gRPC | `8080` | The scheduler endpoint apps connect to. |
| Emulator dashboard | `8082` | Watch orchestrations, history, and pending timers live. |
| PriorAuth.Api | `5080` | `ASPNETCORE_URLS` / launch profile bound to 5080. |
| Frontend | `5173` | Vite dev server, or nginx→80 in the container image. |

In **Docker Compose** the pieces share a network and the apps reach the scheduler at `http://emulator:8080` (service
name), while host ports are published as `5173`, `5080`, `8080`, `8082`. See
[`../docker-compose.yml`](../docker-compose.yml).

```mermaid
flowchart TB
    subgraph compose["docker compose (network: prior-auth-approval)"]
      E[emulator<br/>pa-emulator]
      W[worker]
      P[api<br/>:8080 in-container]
      F[frontend<br/>nginx :80]
      W -->|emulator:8080| E
      P -->|emulator:8080| E
      F -->|"host :5080"| P
    end
    Host([Host browser]) -->|":5173 / :5080 / :8082"| compose
```

---

## 8. From local to Azure

Because the scheduler connection is resolved from **configuration** (`PriorAuth.Shared/SchedulerConnection.cs`),
the *same build* runs against the emulator or a provisioned Azure scheduler — no code branches per environment.
Resolution order: `DURABLE_TASK_SCHEDULER_CONNECTION_STRING` (verbatim) → `DTS_ENDPOINT` (+ `TASKHUB_NAME`, built
from parts) → emulator default.

Only the **authentication** differs:

| Where the apps run | Auth mode | How |
| --- | --- | --- |
| Local vs. emulator | `Authentication=None` | Default; nothing to configure. |
| **Local vs. a provisioned scheduler** | `Authentication=DefaultAzure` | Your `az login` via `DefaultAzureCredential`; run `./run-remote.sh`. |
| **Azure-hosted** (AKS / Container Apps) | `Authentication=ManagedIdentity` | Managed identity + the *Durable Task Data Contributor* role; on AKS via Workload Identity. |

Step-by-step runbook (grant the role, set config, run, verify): [`CONNECTING-TO-AZURE.md`](CONNECTING-TO-AZURE.md).
The intended `azd`/Bicep provisioning (scheduler + ACR + AKS/ACA + identity + federated creds) mirrors the official
`DocumentProcessingOnAKS` sample and is the phase-2 scope in [`../infra/README.md`](../infra/README.md).

---

## 9. Where to look in the code

| You want to understand… | Read |
| --- | --- |
| The workflow / human-in-the-loop logic | `dotnet/src/PriorAuth.Worker/PriorAuthorizationOrchestration.cs` |
| The activities | `dotnet/src/PriorAuth.Worker/Activities.cs` |
| Worker DI wiring (`AddDurableTaskWorker` + `UseDurableTaskScheduler`) | `dotnet/src/PriorAuth.Worker/Program.cs` |
| Client wiring + REST endpoints | `dotnet/src/PriorAuth.Api/Program.cs` |
| DTOs + the shared name constants | `dotnet/src/PriorAuth.Shared/Models.cs`, `Names.cs` |
| The UI (three tabs, polling, fast-demo toggle) | `frontend/src/App.tsx`, `frontend/src/api.ts` |
| The language-neutral contract | `contract/CONTRACT.md`, `contract/openapi.yaml` |
