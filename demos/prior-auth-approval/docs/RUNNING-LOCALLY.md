# Running locally — Prior Authorization DTS demo

Everything runs against the **DTS emulator** (Docker). **No Azure resources required.** Pick one of three ways to
run, verify it works, then use the presenter flow. Architecture background: [`ARCHITECTURE.md`](ARCHITECTURE.md).

---

## Prerequisites

| Tool | Version | Needed for |
| --- | --- | --- |
| **Docker** | any recent | The DTS emulator (all methods) + full-stack compose (method A) |
| **.NET SDK** | 8+ | Worker + API (methods B, C) and tests |
| **Node.js** | 18+ | Frontend (methods B, C) |

The emulator image is pulled automatically, or ahead of time:

```bash
docker pull mcr.microsoft.com/dts/dts-emulator:latest
```

---

## Method A — one command, everything in containers *(simplest)*

```bash
cd demos/prior-auth-approval
docker compose up --build          # add -d to run detached
```

This starts four services on one Docker network: **emulator + worker + api + frontend**. Then open:

| What | URL |
| --- | --- |
| **Frontend** (the demo UI) | <http://localhost:5173> |
| API health | <http://localhost:5080/api/health> |
| **Emulator dashboard** | <http://localhost:8082> |

Stop with `Ctrl+C` (or `docker compose down` if you used `-d`).

> **After changing code**, rebuild the images: `docker compose up -d --build`. All three app images
> (worker, api, frontend) must rebuild — the API embeds `PriorAuth.Shared`, so a stale API image would drop new
> shared fields during serialization.

---

## Method B — apps on the host, emulator in Docker *(best for editing during a demo)*

Gives you hot-reload on the worker/API/frontend while the emulator stays in a container.

```bash
cd demos/prior-auth-approval
./run-local.sh          # starts emulator (Docker) + worker + API + frontend; Ctrl+C stops all
```

`run-local.sh` now performs a startup preflight so repeated runs are predictable:

- Stops stale prior-auth demo processes from earlier runs (worker/API/frontend) if they are still alive.
- Enforces fixed ports: API `:5080`, frontend `:5173`.
- If a non-demo process is already using either port, it fails fast with a clear message instead of silently
  switching ports.

The script reuses an existing `dtsemulator` container if present, exports the emulator connection string, and runs
the worker, API (`:5080`), and frontend (`:5173`).

---

## Method C — manual, separate terminals *(most control / debugging)*

```bash
# 1) DTS emulator — gRPC 8080, dashboard 8082, task hub "default"
docker run --name dtsemulator -d -p 8080:8080 -p 8082:8082 mcr.microsoft.com/dts/dts-emulator:latest

# 2) Worker  (terminal 2, from demos/prior-auth-approval/dotnet)
dotnet run --project src/PriorAuth.Worker

# 3) API     (terminal 3, from demos/prior-auth-approval/dotnet) → http://localhost:5080
dotnet run --project src/PriorAuth.Api

# 4) Frontend (terminal 4, from demos/prior-auth-approval/frontend) → http://localhost:5173
npm install && npm run dev
```

All processes default to the emulator connection string
(`Endpoint=http://localhost:8080;TaskHub=default;Authentication=None`); nothing else to configure.

---

## Verify it's working

```bash
# API is up
curl -s http://localhost:5080/api/health           # {"status":"ok"}

# Submit a request (returns the requestId, which is also the orchestration instanceId)
curl -s -X POST http://localhost:5080/api/requests \
  -H 'Content-Type: application/json' \
  -d '{
    "patient":{"patientId":"PAT-10482","displayName":"Jordan Rivera","memberId":"MBR-88213","dateOfBirth":"1971-05-14"},
    "procedure":{"code":"27447","description":"Total knee arthroplasty"},
    "diagnosis":{"code":"M17.11","description":"Osteoarthritis, right knee"},
    "requestingProvider":{"name":"Dr. Alicia Chen","npi":"1457392081","facility":"Northwind Orthopedic Clinic"},
    "clinicalNotes":"Failed conservative therapy.","urgency":"Routine"
  }'

# It should now be waiting for a human in the reviewer inbox
curl -s "http://localhost:5080/api/requests?status=pending"     # stage: AwaitingReviewer
```

In the UI: open <http://localhost:5173>, go to the **Reviewer** tab, and the request is waiting. Approve or deny it
and watch it complete on the **Tracking** tab and on the **dashboard** (<http://localhost:8082>).

---

## Timeouts & the "fast demo" toggle

The reviewer and senior review windows default to **600 seconds (10 minutes)** each — comfortable for a live demo, so
requests **don't auto-deny while you talk**.

To demonstrate the **escalation → auto-deny** path quickly, either:

- **In the UI:** check **"Fast demo timeouts"** on the Provider form before submitting (drops both windows to ~20s), or
- **Via the API:** include `reviewerTimeoutSeconds` / `seniorTimeoutSeconds` in the POST body:

```bash
curl -s -X POST http://localhost:5080/api/requests -H 'Content-Type: application/json' \
  -d '{ … , "reviewerTimeoutSeconds":20, "seniorTimeoutSeconds":20 }'
```

Then leave it alone: at ~20s it moves to **AwaitingSeniorReviewer**, and ~20s later completes as **AutoDenied**.

---

## Tests

```bash
cd demos/prior-auth-approval/dotnet
dotnet test                                         # unit + emulator-backed integration tests
dotnet test --filter "FullyQualifiedName~ApprovedHappyPath"   # a single test
```

Integration tests require the **emulator to be running** (step C.1 above).

---

## Troubleshooting

| Symptom | Cause & fix |
| --- | --- |
| **"Nothing in the pending inbox"** shortly after seeding | Requests were submitted with **short** timeouts (fast-demo) and auto-denied. Submit with the default 10-minute window (leave the toggle **off**) and they'll persist. |
| API `curl` refused / UI can't reach backend | The API isn't up yet, or it's on the wrong port. It must serve on **:5080**. Check `curl http://localhost:5080/api/health`. |
| **Port already in use** on 8080/8082 | Two emulators can't both bind these ports. The standalone `dtsemulator` (methods B/C) and the compose `pa-emulator` (method A) conflict — run only one. Stop the other: `docker stop dtsemulator` **or** `docker compose down`. |
| **run-local.sh fails: port 5080/5173 already in use** | A non-demo process owns that port. `run-local.sh` auto-cleans stale demo processes, but intentionally does not kill unrelated apps. Stop the process shown in the error and rerun. |
| Worker/API log connection errors | The emulator isn't running. Start it (C.1) or `docker compose up`. |
| Inbox/tracking shows a request but **no final decision** | The emulator doesn't hydrate outputs in list queries; the API works around this with a targeted fetch. If you see it, make sure you're on the current API build. |
| Browser blocked by CORS | The API allows any origin in dev; confirm the frontend points at `VITE_API_BASE_URL=http://localhost:5080`. |
| Code changes not reflected (compose) | Rebuild images: `docker compose up -d --build`. |

---

## Stopping & cleanup

```bash
# Method A (compose)
docker compose down

# Methods B/C (standalone emulator container)
docker stop dtsemulator && docker rm dtsemulator
```

---

## Point the UI at a different backend

The frontend is backend-agnostic. Set `VITE_API_BASE_URL` (env var or `frontend/.env`) to target any host that
implements the [REST contract](../contract/openapi.yaml) — e.g. a future Python backend — with no frontend changes.

## Run against a provisioned (Azure) scheduler

Everything above uses the local emulator. You can also run the **same app locally against a real (provisioned)
Durable Task Scheduler** — only the configuration changes, not the code. Full runbook (roles, IP allowlist,
Azure-hosted managed identity): **[`CONNECTING-TO-AZURE.md`](CONNECTING-TO-AZURE.md)**.

Quick version — local apps authenticating with your `az login` (`DefaultAzure`):

```bash
cd demos/prior-auth-approval
az login                                    # DefaultAzure uses this identity

# Option 1 — put your settings in .env (run-remote.sh auto-loads it):
cp .env.example .env                        # edit: DTS_ENDPOINT, TASKHUB_NAME, DTS_AUTHENTICATION=DefaultAzure
./run-remote.sh                             # no flags — reads .env

# Option 2 — pass the scheduler by name instead:
./run-remote.sh -g <resource-group> -s <scheduler-name> -t <task-hub>
```

This runs the worker + API + frontend on the host (**no emulator**) against the remote scheduler. Your user needs
the **Durable Task Data Contributor** role on the scheduler, and its **IP allowlist** must include your public IP.
Watch orchestrations on the scheduler's **Azure portal** dashboard — the local `:8082` dashboard is emulator-only.
