# Connecting to a provisioned Durable Task Scheduler

The demo runs against the **local emulator by default**, but the *same application code* runs against a
**provisioned Azure Durable Task Scheduler** — the only thing that changes is the **connection string**
(configuration), never the code. This guide covers pointing the demo at a real scheduler.

Related: [`RUNNING-LOCALLY.md`](RUNNING-LOCALLY.md) (emulator) · [`ARCHITECTURE.md`](ARCHITECTURE.md) ·
[`../infra/README.md`](../infra/README.md) (phase-2 hosting).

---

## How connection resolution works

Both the **worker** and the **API** resolve the scheduler connection from configuration
(`PriorAuth.Shared/SchedulerConnection.cs`) in this order — first match wins:

| # | Configuration | Result |
| --- | --- | --- |
| 1 | `DURABLE_TASK_SCHEDULER_CONNECTION_STRING` | Used **verbatim** (full control — managed identity, etc.). |
| 2 | `DTS_ENDPOINT` (+ `TASKHUB_NAME`, `DTS_AUTHENTICATION`) | Built from parts. Auth defaults to **`None`** for a `localhost` endpoint and **`DefaultAzure`** otherwise. |
| 3 | *(nothing set)* | Local **emulator** default (`Endpoint=http://localhost:8080;TaskHub=default;Authentication=None`). |

These are environment variables (or `appsettings.json` keys). A copyable template is in
[`../.env.example`](../.env.example).

**Two ways to authenticate to a real scheduler:**

- **Local apps → provisioned scheduler** (dev box): `Authentication=DefaultAzure` — uses your `az login` via
  `DefaultAzureCredential`. This is the "wire it up from my laptop" path below.
- **Azure-hosted apps → scheduler** (AKS / Container Apps): `Authentication=ManagedIdentity` — no secrets. See
  [Azure hosting](#azure-hosting-managed-identity).

---

## Scenario A — run the demo locally against a provisioned scheduler

### 1. Prerequisites

```bash
az login
az upgrade
az extension add --name durabletask --allow-preview true    # or: az extension update --name durabletask
```

You need a Durable Task Scheduler **and a task hub**. If you already have them, skip to step 3.

### 2. (Optional) Create a scheduler + task hub

```bash
az group create --name my-resource-group --location <region>

az durabletask scheduler create \
  --resource-group my-resource-group \
  --name my-scheduler \
  --ip-allowlist '["<YOUR_PUBLIC_IP>/32"]' \
  --sku-name "Consumption" --sku-capacity 1

az durabletask taskhub create \
  --resource-group my-resource-group \
  --scheduler-name my-scheduler \
  --name default
```

> The **IP allowlist** must include your current public IP (get it with `curl -s https://api.ipify.org`) or the
> local app can't reach the scheduler. `0.0.0.0/0` opens it to all — convenient for a demo, not for production.

### 3. Grant your user access

Local dev with `DefaultAzure` uses **your** identity, so it needs the **Durable Task Data Contributor** role on
the scheduler (or, least-privilege, the specific task hub):

```bash
subscriptionId=$(az account show --query id -o tsv)
loggedInUser=$(az account show --query user.name -o tsv)

az role assignment create \
  --assignee "$loggedInUser" \
  --role "Durable Task Data Contributor" \
  --scope "/subscriptions/$subscriptionId/resourceGroups/my-resource-group/providers/Microsoft.DurableTask/schedulers/my-scheduler/taskHubs/default"
```

### 4. Run the demo against it

All options below run the worker + API + frontend on the **host** (no emulator) and authenticate to the scheduler
with your `az login` (`DefaultAzure`).

**Option 1 — a `.env` file** *(recommended — configure once, then just run)*. `run-remote.sh` auto-loads a `.env`
in the demo root:

```bash
cd demos/prior-auth-approval
cp .env.example .env
# edit .env:
#   DTS_ENDPOINT=https://<name>.<region>.durabletask.io
#   TASKHUB_NAME=default
#   DTS_AUTHENTICATION=DefaultAzure
./run-remote.sh                 # no flags — reads .env
```

`run-remote.sh` now includes startup preflight checks for repeatable local runs:

- Stops stale prior-auth demo worker/API/frontend processes from earlier runs.
- Enforces fixed ports (`5080` API, `5173` frontend) instead of auto-shifting.
- Fails fast if a non-demo process owns either port.

> `.env` is loaded by `run-remote.sh`, **not** by `dotnet run` directly. For the manual option below, export the
> variables yourself (as shown). `.env` is gitignored; `.env.example` is the tracked template.

**Option 2 — resolve the endpoint by name** (no `.env`; passes the scheduler on the command line):

```bash
cd demos/prior-auth-approval
./run-remote.sh -g my-resource-group -s my-scheduler -t default
```

**Option 3 — set config yourself**, then start the processes manually:

```bash
export DTS_ENDPOINT=$(az durabletask scheduler show -g my-resource-group -n my-scheduler --query 'properties.endpoint' -o tsv)
export TASKHUB_NAME=default
# Auth is inferred as DefaultAzure for the non-local endpoint.

cd demos/prior-auth-approval/dotnet
dotnet run --project src/PriorAuth.Worker   # terminal 1
dotnet run --project src/PriorAuth.Api      # terminal 2  → http://localhost:5080
# terminal 3:
cd ../frontend && npm run dev               #             → http://localhost:5173
```

### 5. Verify

- Worker/API logs print the resolved connection string on startup — confirm it shows your `durabletask.io`
  endpoint and `Authentication=DefaultAzure`.
- Open <http://localhost:5173>, submit a request, approve it.
- Watch orchestrations on the **scheduler's dashboard in the Azure portal** (Scheduler resource → *Dashboard* /
  *Task hubs*). The local `:8082` dashboard is emulator-only.

---

## Azure hosting (managed identity)

When the **apps themselves** run in Azure (AKS, Container Apps, App Service), authenticate with a **managed
identity** — no `az login`, no secrets. Set on each app:

| Variable | Value |
| --- | --- |
| `DURABLE_TASK_SCHEDULER_CONNECTION_STRING` | `Endpoint=https://<name>.<region>.durabletask.io;Authentication=ManagedIdentity;ClientID=<identity-client-id>` |
| `TASKHUB_NAME` | your task hub (only needed if the connection string omits `TaskHub=`) |

- Omit `;ClientID=...` for a **system-assigned** identity.
- Grant that identity the **Durable Task Data Contributor** role (the same role, assigned to the identity instead
  of your user).
- On **AKS**, pods must carry the label `azure.workload.identity/use: "true"` and reference the federated service
  account (Workload Identity).

Get the values:

```bash
az durabletask scheduler show -g <rg> -n <scheduler> --query 'properties.endpoint' -o tsv
az identity show -g <rg> -n <identity> --query 'clientId' -o tsv
```

Provisioning this (scheduler + ACR + AKS/ACA + identity + federated creds via `azd`/Bicep) is the phase-2 scope
tracked in [`../infra/README.md`](../infra/README.md).

---

## Configuration reference

| Variable | Purpose | Example |
| --- | --- | --- |
| `DURABLE_TASK_SCHEDULER_CONNECTION_STRING` | Full connection string (mode 1, verbatim). | `Endpoint=https://s.westus2.durabletask.io;Authentication=ManagedIdentity;ClientID=…` |
| `DTS_ENDPOINT` | Scheduler endpoint (mode 2). | `https://s.westus2.durabletask.io` |
| `TASKHUB_NAME` | Task hub name (mode 2; default `default`). | `default` |
| `DTS_AUTHENTICATION` | Override the inferred auth (mode 2). | `DefaultAzure` · `ManagedIdentity` · `Environment` · `AzureCLI` |
| `VITE_API_BASE_URL` | Where the frontend finds the API. | `http://localhost:5080` |

The frontend is unaffected by which scheduler is used — it talks only to the API.

---

## Troubleshooting

| Symptom | Likely cause & fix |
| --- | --- |
| `401` / `403` / permission denied on startup | Your identity lacks a role on the scheduler/task hub. Assign **Durable Task Data Contributor** (step 3). Role propagation can take a minute. |
| Auth fails, "no credential" / `DefaultAzureCredential` errors | Not signed in — run `az login`. `run-remote.sh` warns when `az account show` fails. |
| Timeouts / connection refused to `*.durabletask.io` | The scheduler **IP allowlist** doesn't include your public IP. Add it (`curl -s https://api.ipify.org`). |
| Requests never appear / worker idle | Worker and API point at **different task hubs**. Ensure both resolve the same `TASKHUB_NAME`. |
| Works locally but not in Azure | The hosted app's **managed identity** isn't assigned or lacks the role; on AKS, the Workload Identity label/service account is missing. |
| `run-remote.sh` fails with `address already in use` on `127.0.0.1:5080` | A non-demo process owns API port `5080`. The script auto-cleans stale demo processes only. Stop the process reported in the error and rerun. |
