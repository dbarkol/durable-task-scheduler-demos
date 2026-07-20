import { useCallback, useEffect, useMemo, useState } from 'react'
import type { FormEvent } from 'react'
import './App.css'
import { api, type Decision, type PriorAuthRequestInput, type RequestDetail, type RequestSummary } from './api'

type View = 'provider' | 'reviewer' | 'tracking'
type FieldPath =
  | 'patient.patientId'
  | 'patient.displayName'
  | 'patient.memberId'
  | 'patient.dateOfBirth'
  | 'procedure.code'
  | 'procedure.description'
  | 'diagnosis.code'
  | 'diagnosis.description'
  | 'requestingProvider.name'
  | 'requestingProvider.npi'
  | 'requestingProvider.facility'
  | 'clinicalNotes'
  | 'urgency'

const emptyRequest: PriorAuthRequestInput = {
  patient: {
    patientId: '',
    displayName: '',
    memberId: '',
    dateOfBirth: '',
  },
  procedure: {
    code: '',
    description: '',
  },
  diagnosis: {
    code: '',
    description: '',
  },
  requestingProvider: {
    name: '',
    npi: '',
    facility: '',
  },
  clinicalNotes: '',
  urgency: 'Routine',
}

const sampleRequest: PriorAuthRequestInput = {
  patient: {
    patientId: 'PAT-10482',
    displayName: 'Jordan Rivera',
    memberId: 'MBR-88213',
    dateOfBirth: '1971-05-14',
  },
  procedure: {
    code: '27447',
    description: 'Total knee arthroplasty',
  },
  diagnosis: {
    code: 'M17.11',
    description: 'Unilateral primary osteoarthritis, right knee',
  },
  requestingProvider: {
    name: 'Dr. Alicia Chen',
    npi: '1457392081',
    facility: 'Northwind Orthopedic Clinic',
  },
  clinicalNotes:
    'Patient has persistent right knee pain despite supervised physical therapy, NSAIDs, corticosteroid injection, and activity modification. Imaging shows advanced medial compartment degeneration.',
  urgency: 'Routine',
}

function App() {
  const [view, setView] = useState<View>('provider')

  return (
    <div className="app-shell">
      <header className="app-header">
        <div>
          <p className="eyebrow">Azure Durable Task Scheduler demo</p>
          <h1>Prior Authorization Command Center</h1>
          <p className="subtitle">
            Submit clinical requests, review automated checks, and track workflow progress live.
          </p>
        </div>
        <div className="api-pill" title="Configured with VITE_API_BASE_URL">
          API: {api.baseUrl}
        </div>
      </header>

      <nav className="top-nav" aria-label="Demo views">
        <button className={view === 'provider' ? 'active' : ''} type="button" onClick={() => setView('provider')}>
          Provider · New request
        </button>
        <button className={view === 'reviewer' ? 'active' : ''} type="button" onClick={() => setView('reviewer')}>
          Reviewer · Inbox
        </button>
        <button className={view === 'tracking' ? 'active' : ''} type="button" onClick={() => setView('tracking')}>
          Tracking · All requests
        </button>
      </nav>

      <main>
        {view === 'provider' && <ProviderView />}
        {view === 'reviewer' && <ReviewerView />}
        {view === 'tracking' && <TrackingView />}
      </main>
    </div>
  )
}

function ProviderView() {
  const [form, setForm] = useState<PriorAuthRequestInput>(emptyRequest)
  const [fastDemo, setFastDemo] = useState(false)
  const [isSubmitting, setIsSubmitting] = useState(false)
  const [success, setSuccess] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)

  function updateField(path: FieldPath, value: string) {
    setForm((current) => {
      if (path === 'clinicalNotes') {
        return { ...current, clinicalNotes: value }
      }
      if (path === 'urgency') {
        return { ...current, urgency: value === 'Urgent' ? 'Urgent' : 'Routine' }
      }

      const [group, field] = path.split('.') as ['patient' | 'procedure' | 'diagnosis' | 'requestingProvider', string]
      return {
        ...current,
        [group]: {
          ...current[group],
          [field]: value,
        },
      }
    })
  }

  async function submitRequest(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setIsSubmitting(true)
    setError(null)
    setSuccess(null)

    try {
      const payload: PriorAuthRequestInput = fastDemo
        ? { ...form, reviewerTimeoutSeconds: 20, seniorTimeoutSeconds: 20 }
        : form
      const result = await api.createRequest(payload)
      setSuccess(
        `Created request ${result.requestId} and orchestration ${result.instanceId}.` +
          (fastDemo ? ' Fast demo timeouts on: it escalates in ~20s and auto-denies ~20s later if left alone.' : ''),
      )
      setForm(emptyRequest)
    } catch (err) {
      setError(toErrorMessage(err, 'Unable to submit the prior authorization request.'))
    } finally {
      setIsSubmitting(false)
    }
  }

  return (
    <section className="panel">
      <div className="section-heading">
        <div>
          <p className="eyebrow">Provider workspace</p>
          <h2>New prior authorization request</h2>
        </div>
        <button className="secondary" type="button" onClick={() => setForm(sampleRequest)}>
          Fill sample
        </button>
      </div>

      <StatusMessage kind="success" message={success} />
      <StatusMessage kind="error" message={error} />

      <form className="request-form" onSubmit={submitRequest}>
        <fieldset>
          <legend>Patient</legend>
          <TextInput label="Patient ID" value={form.patient.patientId} onChange={(value) => updateField('patient.patientId', value)} required />
          <TextInput label="Display name" value={form.patient.displayName} onChange={(value) => updateField('patient.displayName', value)} required />
          <TextInput label="Member ID" value={form.patient.memberId} onChange={(value) => updateField('patient.memberId', value)} required />
          <TextInput label="Date of birth" type="date" value={form.patient.dateOfBirth} onChange={(value) => updateField('patient.dateOfBirth', value)} required />
        </fieldset>

        <fieldset>
          <legend>Clinical request</legend>
          <TextInput label="Procedure code" value={form.procedure.code} onChange={(value) => updateField('procedure.code', value)} required />
          <TextInput label="Procedure description" value={form.procedure.description} onChange={(value) => updateField('procedure.description', value)} required />
          <TextInput label="Diagnosis code" value={form.diagnosis.code} onChange={(value) => updateField('diagnosis.code', value)} required />
          <TextInput label="Diagnosis description" value={form.diagnosis.description} onChange={(value) => updateField('diagnosis.description', value)} required />
          <label>
            Urgency
            <select value={form.urgency} onChange={(event) => updateField('urgency', event.target.value)}>
              <option value="Routine">Routine</option>
              <option value="Urgent">Urgent</option>
            </select>
          </label>
        </fieldset>

        <fieldset>
          <legend>Requesting provider</legend>
          <TextInput label="Provider name" value={form.requestingProvider.name} onChange={(value) => updateField('requestingProvider.name', value)} required />
          <TextInput label="NPI" value={form.requestingProvider.npi} onChange={(value) => updateField('requestingProvider.npi', value)} required />
          <TextInput label="Facility" value={form.requestingProvider.facility} onChange={(value) => updateField('requestingProvider.facility', value)} required />
        </fieldset>

        <label className="full-width">
          Clinical notes
          <textarea value={form.clinicalNotes} onChange={(event) => updateField('clinicalNotes', event.target.value)} required rows={5} />
        </label>

        <div className="form-actions">
          <label className="fast-demo-toggle">
            <input type="checkbox" checked={fastDemo} onChange={(event) => setFastDemo(event.target.checked)} />
            Fast demo timeouts (20s → show escalation &amp; auto-deny)
          </label>
          <button className="primary" type="submit" disabled={isSubmitting}>
            {isSubmitting ? 'Submitting…' : 'Submit request'}
          </button>
        </div>
      </form>
    </section>
  )
}

function ReviewerView() {
  const [requests, setRequests] = useState<RequestSummary[]>([])
  const [selectedId, setSelectedId] = useState<string | null>(null)
  const [detail, setDetail] = useState<RequestDetail | null>(null)
  const [reviewerName, setReviewerName] = useState('Case Reviewer')
  const [rationale, setRationale] = useState('')
  const [isLoadingDetail, setIsLoadingDetail] = useState(false)
  const [isSubmitting, setIsSubmitting] = useState(false)
  const [notice, setNotice] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)

  const loadInbox = useCallback(async () => {
    try {
      const nextRequests = await api.listRequests('pending')
      setRequests(nextRequests)
      setError(null)
    } catch (err) {
      setError(toErrorMessage(err, 'Unable to refresh the reviewer inbox.'))
    }
  }, [])

  useEffect(() => {
    void loadInbox()
    const interval = window.setInterval(() => void loadInbox(), 4_000)
    return () => window.clearInterval(interval)
  }, [loadInbox])

  useEffect(() => {
    if (!selectedId) {
      setDetail(null)
      return
    }

    let isActive = true
    setIsLoadingDetail(true)
    api
      .getRequest(selectedId)
      .then((requestDetail) => {
        if (isActive) {
          setDetail(requestDetail)
          setError(null)
        }
      })
      .catch((err) => {
        if (isActive) {
          setError(toErrorMessage(err, 'Unable to load request details.'))
        }
      })
      .finally(() => {
        if (isActive) {
          setIsLoadingDetail(false)
        }
      })

    return () => {
      isActive = false
    }
  }, [selectedId])

  async function submitDecision(decision: Decision) {
    if (!detail) {
      return
    }

    setIsSubmitting(true)
    setError(null)
    setNotice(null)
    try {
      const tier = detail.stage === 'AwaitingSeniorReviewer' ? 'senior' : 'reviewer'
      await api.submitDecision(detail.requestId, {
        decision,
        reviewerName,
        rationale,
        tier,
      })
      setNotice(`${decision} decision submitted for ${detail.requestId}.`)
      setRationale('')
      setSelectedId(null)
      await loadInbox()
    } catch (err) {
      setError(toErrorMessage(err, 'Unable to submit the review decision.'))
    } finally {
      setIsSubmitting(false)
    }
  }

  return (
    <section className="two-column">
      <div className="panel inbox-panel">
        <div className="section-heading compact">
          <div>
            <p className="eyebrow">Reviewer workspace</p>
            <h2>Pending inbox</h2>
          </div>
          <span className="count-pill">{requests.length}</span>
        </div>
        <StatusMessage kind="success" message={notice} />
        <StatusMessage kind="error" message={error} />
        {requests.length === 0 ? (
          <EmptyState title="No pending requests" message="Requests awaiting clinical review will appear here automatically." />
        ) : (
          <div className="card-list" aria-label="Pending requests">
            {requests.map((request) => (
              <button
                className={`request-card ${selectedId === request.requestId ? 'selected' : ''}`}
                type="button"
                key={request.requestId}
                onClick={() => setSelectedId(request.requestId)}
              >
                <span className="card-title">{request.patientDisplay}</span>
                <span>{request.procedure}</span>
                <span className="card-meta">
                  <UrgencyBadge urgency={request.urgency} />
                  <StageBadge stage={request.stage} />
                </span>
                <span className="submitted">Submitted {formatDateTime(request.submittedAtUtc)}</span>
              </button>
            ))}
          </div>
        )}
      </div>

      <div className="panel detail-panel">
        {!selectedId && <EmptyState title="Select a request" message="Choose an inbox item to review clinical details and automated checks." />}
        {selectedId && isLoadingDetail && <EmptyState title="Loading request" message="Retrieving the latest orchestration state…" />}
        {detail && !isLoadingDetail && (
          <RequestDetailReview
            detail={detail}
            reviewerName={reviewerName}
            rationale={rationale}
            isSubmitting={isSubmitting}
            onReviewerNameChange={setReviewerName}
            onRationaleChange={setRationale}
            onSubmitDecision={submitDecision}
          />
        )}
      </div>
    </section>
  )
}

function TrackingView() {
  const [requests, setRequests] = useState<RequestSummary[]>([])
  const [error, setError] = useState<string | null>(null)

  const loadAll = useCallback(async () => {
    try {
      const summaries = await api.listRequests('all')
      setRequests(summaries)
      setError(null)
    } catch (err) {
      setError(toErrorMessage(err, 'Unable to refresh all requests.'))
    }
  }, [])

  useEffect(() => {
    void loadAll()
    const interval = window.setInterval(() => void loadAll(), 4_000)
    return () => window.clearInterval(interval)
  }, [loadAll])

  return (
    <section className="panel">
      <div className="section-heading">
        <div>
          <p className="eyebrow">Live workflow tracking</p>
          <h2>All requests</h2>
        </div>
        <span className="count-pill">{requests.length}</span>
      </div>
      <StatusMessage kind="error" message={error} />
      {requests.length === 0 ? (
        <EmptyState title="No requests yet" message="Submit a provider request to watch the Durable Task workflow progress." />
      ) : (
        <div className="table-wrap">
          <table>
            <thead>
              <tr>
                <th>Request</th>
                <th>Patient</th>
                <th>Procedure</th>
                <th>Urgency</th>
                <th>Runtime</th>
                <th>Stage</th>
                <th>Final decision</th>
                <th>Submitted</th>
              </tr>
            </thead>
            <tbody>
              {requests.map((request) => (
                <tr key={request.requestId}>
                  <td className="mono">{request.requestId}</td>
                  <td>{request.patientDisplay}</td>
                  <td>{request.procedure}</td>
                  <td><UrgencyBadge urgency={request.urgency} /></td>
                  <td>{request.runtimeStatus}</td>
                  <td><StageBadge stage={request.stage} /></td>
                  <td><DecisionBadge decision={request.finalDecision ?? null} /></td>
                  <td>{formatDateTime(request.submittedAtUtc)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  )
}

interface DetailReviewProps {
  detail: RequestDetail
  reviewerName: string
  rationale: string
  isSubmitting: boolean
  onReviewerNameChange: (value: string) => void
  onRationaleChange: (value: string) => void
  onSubmitDecision: (decision: Decision) => void
}

function RequestDetailReview({
  detail,
  reviewerName,
  rationale,
  isSubmitting,
  onReviewerNameChange,
  onRationaleChange,
  onSubmitDecision,
}: DetailReviewProps) {
  const inferredTier = detail.stage === 'AwaitingSeniorReviewer' ? 'Senior reviewer' : 'Reviewer'
  const canDecide = detail.stage === 'AwaitingReviewer' || detail.stage === 'AwaitingSeniorReviewer'

  return (
    <article className="detail-content">
      <div className="detail-header">
        <div>
          <p className="eyebrow">{detail.requestId}</p>
          <h2>{detail.patientDisplay}</h2>
          <p>{detail.procedure}</p>
        </div>
        <div className="badge-stack">
          <UrgencyBadge urgency={detail.urgency} />
          <StageBadge stage={detail.stage} />
        </div>
      </div>

      <div className="info-grid">
        <InfoCard title="Patient" rows={[
          ['Member', detail.input.patient.memberId],
          ['DOB', detail.input.patient.dateOfBirth],
          ['Patient ID', detail.input.patient.patientId],
        ]} />
        <InfoCard title="Provider" rows={[
          ['Name', detail.input.requestingProvider.name],
          ['NPI', detail.input.requestingProvider.npi],
          ['Facility', detail.input.requestingProvider.facility],
        ]} />
        <InfoCard title="Diagnosis" rows={[
          ['Code', detail.input.diagnosis.code],
          ['Description', detail.input.diagnosis.description],
        ]} />
        <InfoCard title="Procedure" rows={[
          ['Code', detail.input.procedure.code],
          ['Description', detail.input.procedure.description],
        ]} />
      </div>

      <section className="clinical-notes">
        <h3>Clinical notes</h3>
        <p>{detail.input.clinicalNotes}</p>
      </section>

      <div className="check-grid">
        <CheckResult
          title="Eligibility"
          tone={detail.eligibility?.isEligible ? 'positive' : 'warning'}
          status={detail.eligibility ? (detail.eligibility.isEligible ? 'Eligible' : 'Not eligible') : 'Pending'}
          body={detail.eligibility ? `${detail.eligibility.planName}: ${detail.eligibility.coverageNotes}` : 'Eligibility check has not completed yet.'}
        />
        <CheckResult
          title="Medical policy"
          tone={detail.policy?.meetsPolicy ? 'positive' : 'warning'}
          status={detail.policy ? detail.policy.recommendation : 'Pending'}
          body={detail.policy ? `${detail.policy.policyReference}: ${detail.policy.rationale}` : 'Policy review has not completed yet.'}
        />
      </div>

      <section className="decision-box">
        <div className="section-heading compact">
          <div>
            <p className="eyebrow">Decision tier: {inferredTier}</p>
            <h3>Submit review decision</h3>
          </div>
          <DecisionBadge decision={detail.finalDecision} />
        </div>
        <label>
          Reviewer name
          <input value={reviewerName} onChange={(event) => onReviewerNameChange(event.target.value)} />
        </label>
        <label>
          Rationale
          <textarea value={rationale} onChange={(event) => onRationaleChange(event.target.value)} rows={4} placeholder="Document the clinical rationale for the decision." />
        </label>
        <div className="form-actions split">
          <button className="primary" type="button" disabled={!canDecide || isSubmitting || !reviewerName || !rationale} onClick={() => onSubmitDecision('Approved')}>
            Approve
          </button>
          <button className="danger" type="button" disabled={!canDecide || isSubmitting || !reviewerName || !rationale} onClick={() => onSubmitDecision('Denied')}>
            Deny
          </button>
        </div>
        {!canDecide && <p className="muted">This request is not currently waiting for a reviewer decision.</p>}
      </section>

      {detail.trail.length > 0 && (
        <section className="trail">
          <h3>Workflow trail</h3>
          <ol>
            {detail.trail.map((entry) => (
              <li key={`${entry.step}-${entry.atUtc}`}>
                <strong>{entry.step}</strong>
                <span>{entry.detail}</span>
                <time>{formatDateTime(entry.atUtc)}</time>
              </li>
            ))}
          </ol>
        </section>
      )}
    </article>
  )
}

interface TextInputProps {
  label: string
  value: string
  onChange: (value: string) => void
  type?: string
  required?: boolean
}

function TextInput({ label, value, onChange, type = 'text', required = false }: TextInputProps) {
  const id = useMemo(() => label.toLowerCase().replace(/[^a-z0-9]+/g, '-'), [label])
  return (
    <label htmlFor={id}>
      {label}
      <input id={id} type={type} value={value} onChange={(event) => onChange(event.target.value)} required={required} />
    </label>
  )
}

function InfoCard({ title, rows }: { title: string; rows: [string, string][] }) {
  return (
    <section className="info-card">
      <h3>{title}</h3>
      {rows.map(([label, value]) => (
        <p key={label}>
          <span>{label}</span>
          <strong>{value}</strong>
        </p>
      ))}
    </section>
  )
}

function CheckResult({ title, status, body, tone }: { title: string; status: string; body: string; tone: 'positive' | 'warning' }) {
  return (
    <section className={`check-result ${tone}`}>
      <p className="eyebrow">{title}</p>
      <h3>{status}</h3>
      <p>{body}</p>
    </section>
  )
}

function StatusMessage({ kind, message }: { kind: 'success' | 'error'; message: string | null }) {
  if (!message) {
    return null
  }
  return <div className={`status-message ${kind}`} role={kind === 'error' ? 'alert' : 'status'}>{message}</div>
}

function EmptyState({ title, message }: { title: string; message: string }) {
  return (
    <div className="empty-state">
      <h3>{title}</h3>
      <p>{message}</p>
    </div>
  )
}

function UrgencyBadge({ urgency }: { urgency: RequestSummary['urgency'] }) {
  return <span className={`badge urgency-${urgency.toLowerCase()}`}>{urgency}</span>
}

function StageBadge({ stage }: { stage: RequestSummary['stage'] }) {
  return <span className={`badge stage-${stage.toLowerCase()}`}>{stageLabel(stage)}</span>
}

function DecisionBadge({ decision }: { decision: RequestDetail['finalDecision'] }) {
  if (!decision) {
    return <span className="badge neutral">Pending</span>
  }
  return <span className={`badge decision-${decision.toLowerCase()}`}>{decision}</span>
}

function stageLabel(stage: RequestSummary['stage']) {
  return stage.replace(/([a-z])([A-Z])/g, '$1 $2')
}

function formatDateTime(value: string) {
  if (!value) {
    return '—'
  }
  const date = new Date(value)
  if (Number.isNaN(date.getTime())) {
    return value
  }
  return new Intl.DateTimeFormat(undefined, {
    month: 'short',
    day: 'numeric',
    hour: 'numeric',
    minute: '2-digit',
  }).format(date)
}

function toErrorMessage(err: unknown, fallback: string) {
  return err instanceof Error && err.message ? err.message : fallback
}

export default App
