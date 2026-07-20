# Python vertical (future)

Placeholder for a **Python** implementation of this demo that mirrors the same
[`../contract/`](../contract/CONTRACT.md) (orchestration/activity/external-event/custom-status names, DTO shapes,
and the REST API in `openapi.yaml`).

Intended shape:

- `worker/` — Python Durable Task worker hosting `PriorAuthorizationOrchestration` + the four activities, using
  the portable Python SDK (`durabletask` + `durabletask-azuremanaged`) and `UseDurableTaskScheduler`-equivalent wiring.
- `api/` — a FastAPI (or similar) app exposing the identical REST contract, acting as the DTS client
  (`schedule_new_orchestration`, query instances, `raise_orchestration_event`).

Because names + payloads match the contract, the existing React frontend can point at this API by setting
`VITE_API_BASE_URL` — no frontend changes required.
