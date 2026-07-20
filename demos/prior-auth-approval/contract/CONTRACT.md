# Contract — Prior Authorization demo

This file is the **language-neutral contract** shared by every implementation of this demo (the .NET vertical
today, a possible **Python** vertical later) and by the backend-agnostic **React** frontend. Names and payload
shapes below are the contract between **client, worker, and frontend** — keep them stable. Renaming an
orchestration/activity/event breaks in-flight instances and cross-language interop.

> The API uses **`requestId` as the orchestration `instanceId`**, so the UI uses one id everywhere.

## DTS names (must match across languages)

| Kind | Name |
| --- | --- |
| Orchestration | `PriorAuthorizationOrchestration` |
| Activity | `RunEligibilityCheck` |
| Activity | `EvaluateMedicalPolicy` |
| Activity | `RecordDecision` |
| Activity | `NotifyProvider` |
| External event | `approval_response` (first-level reviewer) |
| External event | `senior_approval_response` (escalation) |
| Custom status (`StatusUpdate.stage`) | `RunningChecks` · `AwaitingReviewer` · `AwaitingSeniorReviewer` · `Completed` |

Enums: `urgency` = `Routine | Urgent`. `decision` = `Approved | Denied`.
`finalDecision` = `Approved | Denied | AutoDenied`.

## Data shapes (JSON)

### PriorAuthRequest — orchestration input (POST body omits `requestId`/`submittedAtUtc`; the API sets them)
```json
{
  "requestId": "PA-20260719-AB12",
  "patient": { "patientId": "PT-1024", "displayName": "Jordan Rivera", "memberId": "MBR-88213", "dateOfBirth": "1979-03-02" },
  "procedure": { "code": "27447", "description": "Total knee arthroplasty" },
  "diagnosis": { "code": "M17.11", "description": "Unilateral primary osteoarthritis, right knee" },
  "requestingProvider": { "name": "Dr. Alicia Chen", "npi": "1487654321", "facility": "Northside Orthopedics" },
  "clinicalNotes": "Conservative therapy failed over 6 months.",
  "urgency": "Routine",
  "submittedAtUtc": "2026-07-19T20:00:00Z"
}
```

Optional fields on the POST body control the human-in-the-loop timers (both default to **600s / 10 min**;
lower them to demo the escalation → auto-deny path quickly):

- `reviewerTimeoutSeconds` (int) — seconds to await the first reviewer before escalating to a senior.
- `seniorTimeoutSeconds` (int) — seconds to await the senior reviewer before `finalDecision = "AutoDenied"`.

### EligibilityResult / MedicalPolicyResult — activity outputs (shown to the reviewer)
```json
{ "isEligible": true, "planName": "Contoso PPO Gold", "coverageNotes": "Active coverage; orthopedic surgery covered." }
```
```json
{ "meetsPolicy": true, "policyReference": "MP-ORTHO-014", "recommendation": "Approve", "rationale": "Meets conservative-therapy criteria." }
```

### ApprovalResponse — external event payload
```json
{ "decision": "Approved", "reviewerName": "Dr. Sam Okafor", "rationale": "Criteria met.", "decidedAtUtc": "2026-07-19T20:30:00Z" }
```

### StatusUpdate — orchestration **custom status** (view-model for the reviewer UI)
The orchestrator publishes this via `SetCustomStatus`. `stage` is one of the four values above; the check
results appear here so a reviewer sees them while the request is still `AwaitingReviewer` (before the final
output exists). The API projects `stage` onto `RequestSummary.stage` and the results onto `RequestDetail`.
```json
{
  "stage": "AwaitingReviewer",
  "eligibility": { "isEligible": true, "planName": "Contoso PPO Gold", "coverageNotes": "..." },
  "policy": { "meetsPolicy": true, "policyReference": "MP-ORTHO-014", "recommendation": "Approve", "rationale": "..." }
}
```

### PriorAuthResult — orchestration output
```json
{
  "requestId": "PA-20260719-AB12",
  "finalDecision": "Approved",
  "decidedBy": "Dr. Sam Okafor",
  "eligibility": { "isEligible": true, "planName": "Contoso PPO Gold", "coverageNotes": "..." },
  "policy": { "meetsPolicy": true, "policyReference": "MP-ORTHO-014", "recommendation": "Approve", "rationale": "..." },
  "trail": [
    { "step": "ChecksCompleted", "detail": "Eligible; policy met", "atUtc": "2026-07-19T20:01:00Z" },
    { "step": "ReviewerDecision", "detail": "Approved by Dr. Sam Okafor", "atUtc": "2026-07-19T20:30:00Z" }
  ]
}
```

## REST API (see `openapi.yaml`)

| Method + path | Purpose | DTS client call |
| --- | --- | --- |
| `POST /api/requests` | Submit a prior-auth request | `ScheduleNewOrchestrationInstanceAsync` (instanceId = requestId) |
| `GET /api/requests?status=pending\|all` | List requests / reviewer inbox | `GetAllInstancesAsync(OrchestrationQuery)` |
| `GET /api/requests/{id}` | Request detail + decision trail | `GetInstanceAsync(id, getInputsAndOutputs: true)` |
| `POST /api/requests/{id}/decision` | Reviewer approve/deny | `RaiseEventAsync(id, "approval_response"\|"senior_approval_response", ApprovalResponse)` |
| `GET /api/health` | Liveness | — |

- `POST /decision` body: `ApprovalResponse` plus optional `"tier": "reviewer" | "senior"` (defaults to `reviewer`;
  the API may instead infer tier from the instance's current custom status).
- The **frontend is backend-agnostic**: it targets this REST contract via `VITE_API_BASE_URL` and never depends
  on .NET- or Python-specific behavior.

## Orchestration flow (all implementations)

1. `SetCustomStatus("RunningChecks")` → `RunEligibilityCheck` → `EvaluateMedicalPolicy`.
2. `SetCustomStatus("AwaitingReviewer")`; race `WaitForExternalEvent("approval_response")` vs a durable review timer.
3. On decision → record it. On timeout → `SetCustomStatus("AwaitingSeniorReviewer")`, race
   `senior_approval_response` vs a second timer; still no answer → `finalDecision = "AutoDenied"`.
4. `RecordDecision` → `NotifyProvider` → return `PriorAuthResult`; `SetCustomStatus("Completed")`.

All non-determinism (delays, simulated lookups, timestamps, GUIDs) lives in **activities**, never in the orchestrator.
