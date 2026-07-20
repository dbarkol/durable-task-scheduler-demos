# Prior Authorization — human-in-the-loop DTS demo

A healthcare **prior-authorization** workflow that showcases the Durable Task Scheduler **external-event**
(human-in-the-loop) pattern: a provider submits a request → automated checks run (eligibility, medical policy)
→ a clinical **reviewer approves/denies** → a **timeout escalates** to a senior reviewer, then auto-denies.

> Synthetic / de-identified data only. Not for real PHI.

## Documentation

- **[`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md)** — components, sequence/state diagrams, determinism & replay-safety, ports, and the local→Azure story.
- **[`docs/RUNNING-LOCALLY.md`](docs/RUNNING-LOCALLY.md)** — full run guide (three methods), verification, the fast-demo toggle, and troubleshooting.
- **[`docs/CONNECTING-TO-AZURE.md`](docs/CONNECTING-TO-AZURE.md)** — point the demo at a provisioned Durable Task Scheduler (local dev with `az login`, or Azure-hosted with managed identity).
- **[`contract/CONTRACT.md`](contract/CONTRACT.md)** — the language-neutral contract (names, DTO shapes, REST API).

## Architecture

```
React frontend  ──HTTP──▶  PriorAuth.Api (DTS client / BFF)  ──▶  DTS emulator  ──▶  PriorAuth.Worker
   (backend-agnostic)         schedule / query / raise event      (scheduler)         orchestrator + activities
```

- **`contract/`** — the language-neutral seam: [`CONTRACT.md`](contract/CONTRACT.md) + [`openapi.yaml`](contract/openapi.yaml).
- **`dotnet/`** — `PriorAuth.Shared` (DTOs + names), `PriorAuth.Worker` (orchestrator + activities),
  `PriorAuth.Api` (REST BFF = DTS client), `tests/`.
- **`frontend/`** — React + TypeScript (Vite); targets the API via `VITE_API_BASE_URL`.
- **`python/`** — placeholder for a future parallel vertical against the same contract.
- **`infra/`** — phase-2 Azure stub.

## Run locally

> For the complete guide — prerequisites, verification, the fast-demo toggle, and troubleshooting — see
> **[`docs/RUNNING-LOCALLY.md`](docs/RUNNING-LOCALLY.md)**. Quick version below.

Three ways, from most to least automated. All use the DTS **emulator** (no Azure required).

### A. One command — everything in containers

```bash
cd demos/prior-auth-approval
docker compose up --build
```

Then open:

| What | URL |
| --- | --- |
| **Frontend** (the demo UI) | <http://localhost:5173> |
| API health | <http://localhost:5080/api/health> |
| **Emulator dashboard** (watch orchestrations live) | <http://localhost:8082> |

Stop with `Ctrl+C`, then `docker compose down`.

### B. One command — apps on the host, emulator in Docker

Requires .NET 8 SDK + Node.js. Handy when you want hot-reload / to edit code during the demo.

```bash
cd demos/prior-auth-approval
./run-local.sh          # starts emulator (Docker) + worker + API + frontend; Ctrl+C stops all
```

`run-local.sh` performs a startup preflight to keep reruns clean and deterministic:

- It stops stale prior-auth demo processes from previous runs.
- It keeps fixed ports (`5080` for API, `5173` for frontend) instead of auto-shifting ports.
- It fails fast if a non-demo process is using those ports.

### C. Manual (separate terminals)

```bash
# 1) DTS emulator — gRPC 8080, dashboard 8082, task hub "default"
docker run --name dtsemulator -d -p 8080:8080 -p 8082:8082 mcr.microsoft.com/dts/dts-emulator:latest

# 2) Worker + API (from demos/prior-auth-approval/dotnet, two terminals)
dotnet run --project src/PriorAuth.Worker
dotnet run --project src/PriorAuth.Api          # http://localhost:5080

# 3) Frontend (from demos/prior-auth-approval/frontend)
npm install && npm run dev                       # http://localhost:5173
```

The frontend targets the API via `VITE_API_BASE_URL` (defaults to `http://localhost:5080`).

## Tests

```bash
cd demos/prior-auth-approval/dotnet
dotnet test                                       # unit tests + emulator-backed integration tests
```

Integration tests require the emulator to be running (step C.1 above). Run a single test with
`dotnet test --filter "FullyQualifiedName~ApprovedHappyPath"`.

## Demo script (presenter)

The UI has three tabs: **Provider · New request**, **Reviewer · Inbox**, **Tracking · All requests**.
Keep the **emulator dashboard** (<http://localhost:8082>) open on a second screen to narrate the live
orchestration state, history, and pending timers.

**Setup:** open the UI, land on **Tracking** so the room sees the list update in real time (it polls every 4s).

1. **Approve (happy path)**
   - **Provider** tab → click **Fill sample** (a knee-arthroplasty prior auth) → **Submit request**.
   - Talk track: "The API just started a durable orchestration. It's running two automated checks —
     eligibility and medical policy — as **activities**, then it will *wait for a human*."
   - **Reviewer** tab → the request appears in the inbox at stage **AwaitingReviewer**, already showing the
     automated **eligibility + policy** results (surfaced via the orchestration's *custom status* before it
     completes). Select it, add a rationale, click **Approve**.
   - **Tracking** tab → the row flips to **Completed / Approved**. On the dashboard, the orchestration shows
     the `approval_response` external event that unblocked it.

2. **Deny**
   - Repeat, but click **Deny**. Outcome is **Completed / Denied** — same workflow, different human decision.

3. **Timeout → escalation → auto-deny** (the durable-timer story)
   - Submit another request but **don't act on it**. For the demo, check **"Fast demo timeouts"** on the Provider
     form first so the windows drop to ~20s (otherwise the default is 10 minutes each).
   - After the reviewer window, the orchestration's durable timer fires: the item moves to
     stage **AwaitingSeniorReviewer** (a second, escalated approval gate).
   - Either approve/deny it as the **senior** reviewer, **or** keep waiting — after a second window it
     resolves to **Completed / AutoDenied**, with the full decision trail recorded.
   - Talk track: "The timer is *durable* — it survives worker restarts. Kill the worker mid-wait, bring it
     back, and the orchestration resumes exactly where it left off. That's the scheduler holding state, not
     your process."

> The reviewer/senior windows default to **600s (10 min)** each and are **configurable per request**
> (`reviewerTimeoutSeconds` / `seniorTimeoutSeconds` on the POST body; the UI "Fast demo timeouts" toggle sets ~20s).
> Defaults live in `PriorAuthorizationOrchestration`; in production these would be hours or days.

See [`CONTRACT.md`](contract/CONTRACT.md) for the workflow, API endpoints, and DTO shapes.
