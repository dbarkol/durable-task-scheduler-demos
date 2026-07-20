# Infrastructure — phase 2 (stub)

Azure deployment is **deferred**. Locally the demo runs entirely against the DTS emulator, so nothing here is
required to run or present the demo.

When we productionize, this folder will hold `azd` + Bicep to provision:

- A **Durable Task Scheduler** (Consumption SKU) + task hub.
- A container registry and a hosting target — **Azure Container Apps** (leading option for this 3-container UI
  demo) or **AKS** (mirrors the official `DocumentProcessingOnAKS` sample).
- A **user-assigned managed identity** with the `Durable Task Data Contributor` role and, for AKS,
  **federated credentials** for Workload Identity.

## The only app change between local and Azure

The connection string — resolved from configuration by `PriorAuth.Shared/SchedulerConnection.cs` — switches from
emulator to Managed Identity. **No application code branches per environment.**

```bash
# Local (emulator)
DURABLE_TASK_SCHEDULER_CONNECTION_STRING="Endpoint=http://localhost:8080;TaskHub=default;Authentication=None"

# Local dev against a provisioned scheduler (uses your az login)
DTS_ENDPOINT="https://<name>.<region>.durabletask.io"; TASKHUB_NAME="default"   # → Authentication=DefaultAzure

# Azure hosting (managed identity; omit ClientID for system-assigned)
DURABLE_TASK_SCHEDULER_CONNECTION_STRING="Endpoint=https://<name>.<region>.durabletask.io;Authentication=ManagedIdentity;ClientID=<identity-client-id>"
```

You can already point the demo at a provisioned scheduler **today** (before this azd/Bicep stub is built) — see
[`../docs/CONNECTING-TO-AZURE.md`](../docs/CONNECTING-TO-AZURE.md) and `./run-remote.sh`.

Decision still open: **Container Apps vs AKS** — revisit before starting phase 2.
