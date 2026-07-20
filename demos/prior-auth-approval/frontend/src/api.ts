export type Urgency = 'Routine' | 'Urgent'
export type Stage = 'RunningChecks' | 'AwaitingReviewer' | 'AwaitingSeniorReviewer' | 'Completed'
export type FinalDecision = 'Approved' | 'Denied' | 'AutoDenied'
export type Decision = 'Approved' | 'Denied'
export type ReviewerTier = 'reviewer' | 'senior'

export interface Patient {
  patientId: string
  displayName: string
  memberId: string
  dateOfBirth: string
}

export interface CodeDescription {
  code: string
  description: string
}

export interface RequestingProvider {
  name: string
  npi: string
  facility: string
}

export interface PriorAuthRequestInput {
  patient: Patient
  procedure: CodeDescription
  diagnosis: CodeDescription
  requestingProvider: RequestingProvider
  clinicalNotes: string
  urgency: Urgency
  reviewerTimeoutSeconds?: number
  seniorTimeoutSeconds?: number
}

export interface CreateRequestResponse {
  requestId: string
  instanceId: string
}

export interface RequestSummary {
  requestId: string
  instanceId: string
  patientDisplay: string
  procedure: string
  urgency: Urgency
  runtimeStatus: string
  stage: Stage
  submittedAtUtc: string
  finalDecision?: FinalDecision | null
}

export interface EligibilityResult {
  isEligible: boolean
  planName: string
  coverageNotes: string
}

export interface PolicyResult {
  meetsPolicy: boolean
  policyReference: string
  recommendation: string
  rationale: string
}

export interface TrailEntry {
  step: string
  detail: string
  atUtc: string
}

export interface RequestDetail extends RequestSummary {
  input: PriorAuthRequestInput
  eligibility: EligibilityResult | null
  policy: PolicyResult | null
  finalDecision: FinalDecision | null
  decidedBy: string | null
  trail: TrailEntry[]
}

export interface DecisionRequest {
  decision: Decision
  reviewerName: string
  rationale: string
  tier?: ReviewerTier
}

const apiBaseUrl = (import.meta.env.VITE_API_BASE_URL ?? 'http://localhost:5080').replace(/\/$/, '')

async function apiFetch<T>(path: string, init?: RequestInit): Promise<T> {
  const response = await fetch(`${apiBaseUrl}${path}`, {
    headers: {
      'Content-Type': 'application/json',
      ...init?.headers,
    },
    ...init,
  })

  if (!response.ok) {
    let message = `${response.status} ${response.statusText}`
    try {
      const body = await response.text()
      if (body) {
        message = body
      }
    } catch {
      // Keep the status message when the body cannot be read.
    }
    throw new Error(message)
  }

  if (response.status === 204) {
    return undefined as T
  }

  // Some endpoints return 202 with a JSON body (e.g. POST /api/requests → { requestId, instanceId }),
  // while others return 202 with no body (e.g. POST /decision). Parse only when a body is present.
  const text = await response.text()
  return (text ? JSON.parse(text) : undefined) as T
}

export const api = {
  baseUrl: apiBaseUrl,
  createRequest(input: PriorAuthRequestInput) {
    return apiFetch<CreateRequestResponse>('/api/requests', {
      method: 'POST',
      body: JSON.stringify(input),
    })
  },
  listRequests(status: 'pending' | 'all') {
    return apiFetch<RequestSummary[]>(`/api/requests?status=${status}`)
  },
  getRequest(id: string) {
    return apiFetch<RequestDetail>(`/api/requests/${encodeURIComponent(id)}`)
  },
  submitDecision(id: string, decision: DecisionRequest) {
    return apiFetch<void>(`/api/requests/${encodeURIComponent(id)}/decision`, {
      method: 'POST',
      body: JSON.stringify(decision),
    })
  },
}
