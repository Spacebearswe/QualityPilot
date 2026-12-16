import { render, screen, within } from '@testing-library/react'
import { beforeEach, expect, it, vi } from 'vitest'
import { partsApi, type WorkflowAuditEntry } from '../../data/partsApi'
import { WorkflowAudit } from './WorkflowAudit'

vi.mock('../../data/partsApi', () => ({
  partsApi: { workflowAudit: vi.fn() },
}))

const correction: WorkflowAuditEntry = {
  eventId: 'operation-1',
  submissionId: 'submission-1',
  eventType: 'Correction',
  stepKey: 'technical',
  previousStatus: 'Ok',
  newStatus: 'Pending',
  userDetails: 'admin@example.com',
  occurredAt: '2026-12-15T12:00:00Z',
  reason: 'Corrected',
}

beforeEach(() => vi.resetAllMocks())

it('shows correction details and historical submission identity', async () => {
  vi.mocked(partsApi.workflowAudit).mockResolvedValue([
    correction,
    {
      ...correction,
      eventId: 'submission-2',
      submissionId: 'submission-2',
      eventType: 'Submission',
      stepKey: null,
      previousStatus: null,
      newStatus: null,
      reason: null,
    },
  ])
  render(<WorkflowAudit partId={3} />)
  const table = await screen.findByRole('table', { name: 'Workflow audit' })
  const row = within(table).getByText('Correction').closest('tr')!
  expect(within(row).getByText('technical')).toBeInTheDocument()
  expect(within(row).getByText('Ok → Pending')).toBeInTheDocument()
  expect(within(row).getByText('admin@example.com')).toBeInTheDocument()
  expect(within(row).getByText('2026-12-15T12:00:00Z')).toBeInTheDocument()
  expect(within(row).getByText('Corrected')).toBeInTheDocument()
  expect(within(row).getByText('submission-1')).toBeInTheDocument()
  expect(within(table).getByText('submission-2')).toBeInTheDocument()
  expect(partsApi.workflowAudit).toHaveBeenCalledWith(3)
})

it('reports an empty workflow history', async () => {
  vi.mocked(partsApi.workflowAudit).mockResolvedValue([])
  render(<WorkflowAudit partId={3} />)
  expect(
    await screen.findByText('No workflow audit entries yet.'),
  ).toBeInTheDocument()
})

it('reports lookup errors instead of showing an empty history', async () => {
  vi.mocked(partsApi.workflowAudit).mockRejectedValue(
    new Error('Audit unavailable'),
  )
  render(<WorkflowAudit partId={3} />)
  expect(await screen.findByRole('alert')).toHaveTextContent(
    'Audit unavailable',
  )
  expect(
    screen.queryByText('No workflow audit entries yet.'),
  ).not.toBeInTheDocument()
})
