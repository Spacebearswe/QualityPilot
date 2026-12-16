import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { expect, it, vi } from 'vitest'
import { partsApi, type WorkflowSubmission } from '../../data/partsApi'
import { ApprovalWorkflow } from './ApprovalWorkflow'

vi.mock('../../data/partsApi', () => ({
  partsApi: { decideApproval: vi.fn() },
}))

function makeSubmission(statuses: string[]): WorkflowSubmission {
  return {
    submissionId: 'submission',
    partId: 3,
    isCurrent: true,
    rowVersion: 'version',
    isPartLocked: true,
    isUsable: false,
    steps: ['applied', 'technical', 'environmental'].map((key, index) => ({
      key,
      name: key,
      status: statuses[index],
      reviewerRoles: ['approver', 'admin'],
      locksPartWhenApproved: index === 0,
    })),
  }
}

it('returns the previous approved step to pending with its concurrency token', async () => {
  const user = userEvent.setup()
  const submission = makeSubmission(['Ok', 'Pending', 'Pending'])
  vi.mocked(partsApi.decideApproval).mockResolvedValue({
    changed: true,
    submission,
  })
  render(
    <ApprovalWorkflow
      partId={3}
      roles={['approver']}
      state={{ kind: 'loaded', submission }}
      onBusyChange={vi.fn()}
      onRefresh={vi.fn()}
    />,
  )
  expect(screen.getByRole('button', { name: 'Return' })).toBeEnabled()
  expect(
    screen.queryByRole('button', { name: 'Approval settings' }),
  ).not.toBeInTheDocument()
  await user.click(screen.getByRole('button', { name: 'Return' }))
  expect(screen.getByText('Set Applied to Pending?')).toBeInTheDocument()
  expect(screen.getByText(/resets all later steps/)).toHaveTextContent(
    'remains locked',
  )
  await user.click(screen.getByRole('button', { name: 'Confirm decision' }))
  await waitFor(() =>
    expect(partsApi.decideApproval).toHaveBeenCalledWith(
      'submission',
      'version',
      'applied',
      'Pending',
      null,
    ),
  )
})

it('prevents return when the reviewer lacks the previous step role', () => {
  const submission = makeSubmission(['Ok', 'Pending', 'Pending'])
  submission.steps[0].reviewerRoles = ['admin']
  render(
    <ApprovalWorkflow
      partId={3}
      roles={['approver']}
      state={{ kind: 'loaded', submission }}
      onBusyChange={vi.fn()}
      onRefresh={vi.fn()}
    />,
  )
  expect(screen.getByRole('button', { name: 'Return' })).toBeDisabled()
  expect(screen.getByRole('button', { name: 'Forward' })).toBeEnabled()
})

it('returns the last step of a completed sequence and disables other actions', async () => {
  const user = userEvent.setup()
  const submission = makeSubmission(['Ok', 'Ok', 'Ok'])
  vi.mocked(partsApi.decideApproval).mockResolvedValue({
    changed: true,
    submission,
  })
  render(
    <ApprovalWorkflow
      partId={3}
      roles={['admin']}
      state={{ kind: 'loaded', submission }}
      onBusyChange={vi.fn()}
      onRefresh={vi.fn()}
    />,
  )
  expect(screen.getByRole('button', { name: 'Return' })).toBeEnabled()
  expect(screen.getByRole('button', { name: 'Pending' })).toBeDisabled()
  expect(screen.getByRole('button', { name: 'Stop' })).toBeDisabled()
  expect(screen.getByRole('button', { name: 'Forward' })).toBeDisabled()
  await user.click(screen.getByRole('button', { name: 'Return' }))
  expect(screen.getByText('Set Environment to Pending?')).toBeInTheDocument()
  await user.click(screen.getByRole('button', { name: 'Confirm decision' }))
  await waitFor(() =>
    expect(partsApi.decideApproval).toHaveBeenLastCalledWith(
      'submission',
      'version',
      'environmental',
      'Pending',
      null,
    ),
  )
})

it('disables decisions when a status is unknown', () => {
  const submission = makeSubmission(['Ok', 'Unexpected', 'Pending'])
  render(
    <ApprovalWorkflow
      partId={3}
      roles={['approver']}
      state={{ kind: 'loaded', submission }}
      onBusyChange={vi.fn()}
      onRefresh={vi.fn()}
    />,
  )
  for (const name of ['Return', 'Pending', 'Stop', 'Forward']) {
    expect(screen.getByRole('button', { name })).toBeDisabled()
  }
})

it('toggles between status and review with the heading back arrow', async () => {
  const user = userEvent.setup()
  const submission = makeSubmission(['Pending', 'Pending', 'Pending'])
  render(
    <ApprovalWorkflow
      partId={3}
      roles={['admin']}
      state={{ kind: 'loaded', submission }}
      onBusyChange={vi.fn()}
      onRefresh={vi.fn()}
    />,
  )
  await user.click(screen.getByRole('button', { name: 'Approval settings' }))
  const heading = screen.getByRole('heading', { name: 'Review approval' })
  const back = screen.getByRole('button', { name: 'Close approval settings' })
  expect(heading.parentElement).toContainElement(back)
  expect(
    screen.queryByRole('img', { name: 'Applied: Pending' }),
  ).not.toBeInTheDocument()
  expect(
    screen.queryByRole('button', { name: 'Forward' }),
  ).not.toBeInTheDocument()
  await user.click(back)
  expect(
    screen.queryByRole('heading', { name: 'Review approval' }),
  ).not.toBeInTheDocument()
  expect(
    screen.getByRole('img', { name: 'Applied: Pending' }),
  ).toBeInTheDocument()
  for (const name of ['Return', 'Pending', 'Stop', 'Forward'])
    expect(screen.getByRole('button', { name })).toBeInTheDocument()
  await user.click(screen.getByRole('button', { name: 'Approval settings' }))
  expect(
    screen.getByRole('heading', { name: 'Review approval' }),
  ).toBeInTheDocument()
})

it('disables the back arrow while a decision is in flight', async () => {
  const user = userEvent.setup()
  const submission = makeSubmission(['Pending', 'Pending', 'Pending'])
  let finish!: (value: {
    changed: boolean
    submission: WorkflowSubmission
  }) => void
  vi.mocked(partsApi.decideApproval).mockImplementationOnce(
    () =>
      new Promise((resolve) => {
        finish = resolve
      }),
  )
  render(
    <ApprovalWorkflow
      partId={3}
      roles={['admin']}
      state={{ kind: 'loaded', submission }}
      onBusyChange={vi.fn()}
      onRefresh={vi.fn()}
    />,
  )
  await user.click(screen.getByRole('button', { name: 'Approval settings' }))
  await user.click(screen.getByRole('button', { name: 'Applied: set Ok' }))
  await user.click(screen.getByRole('button', { name: 'Confirm decision' }))
  expect(
    screen.getByRole('button', { name: 'Close approval settings' }),
  ).toBeDisabled()
  finish({ changed: true, submission })
  await waitFor(() =>
    expect(
      screen.getByRole('button', { name: 'Close approval settings' }),
    ).toBeEnabled(),
  )
})
