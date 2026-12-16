import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { partsApi } from '../../data/partsApi'
import { getPartCorrectionAudit } from '../../data/partCorrectionAudit'
import { getPartCorrectionCopyAudit } from '../../data/partCorrectionCopyAudit'
import { ApprovalHistory } from './ApprovalHistory'

vi.mock('../../data/partCorrectionAudit', () => ({
  getPartCorrectionAudit: vi.fn(),
}))
vi.mock('../../data/partCorrectionCopyAudit', () => ({
  getPartCorrectionCopyAudit: vi.fn(),
}))
vi.mock('../../data/partsApi', () => ({
  partsApi: { workflowAudit: vi.fn(), approvalHistory: vi.fn() },
}))

beforeEach(() => {
  vi.resetAllMocks()
  vi.mocked(partsApi.workflowAudit).mockResolvedValue([])
  vi.mocked(partsApi.approvalHistory).mockResolvedValue([])
  vi.mocked(getPartCorrectionAudit).mockResolvedValue({
    items: [],
    nextBefore: null,
  })
  vi.mocked(getPartCorrectionCopyAudit).mockResolvedValue({
    items: [],
    nextBefore: null,
  })
})

afterEach(() => vi.unstubAllEnvs())

it('keeps the admin list open and refreshes both lists on revision change', async () => {
  const user = userEvent.setup()
  const { rerender } = render(
    <ApprovalHistory partId={3} isAdmin revision={0} />,
  )
  expect(partsApi.workflowAudit).not.toHaveBeenCalled()
  expect(partsApi.approvalHistory).not.toHaveBeenCalled()
  await user.click(screen.getByRole('button', { name: 'Show approval lists' }))
  expect(
    await screen.findByText('No workflow audit entries yet.'),
  ).toBeInTheDocument()
  expect(
    await screen.findByText('No approval history yet.'),
  ).toBeInTheDocument()
  expect(partsApi.approvalHistory).toHaveBeenCalledTimes(1)
  rerender(<ApprovalHistory partId={3} isAdmin revision={1} />)
  await waitFor(() => expect(partsApi.approvalHistory).toHaveBeenCalledTimes(2))
  expect(
    screen.getByRole('button', { name: 'Hide approval lists' }),
  ).toHaveAttribute('aria-expanded', 'true')
  expect(partsApi.workflowAudit).toHaveBeenCalledTimes(2)
  await user.click(screen.getByRole('button', { name: 'Hide approval lists' }))
  expect(
    screen.queryByText('No workflow audit entries yet.'),
  ).not.toBeInTheDocument()
  expect(screen.queryByText('No approval history yet.')).not.toBeInTheDocument()
  await user.click(screen.getByRole('button', { name: 'Show approval lists' }))
  expect(
    await screen.findByText('No workflow audit entries yet.'),
  ).toBeInTheDocument()
  rerender(<ApprovalHistory partId={3} isAdmin={false} revision={1} />)
  expect(
    screen.queryByRole('heading', { name: 'Approval history' }),
  ).not.toBeInTheDocument()
  expect(
    screen.queryByRole('button', { name: 'Hide approval lists' }),
  ).not.toBeInTheDocument()
  expect(
    screen.queryByText('No workflow audit entries yet.'),
  ).not.toBeInTheDocument()
  expect(
    screen.getByRole('heading', { name: 'Workflow audit' }),
  ).toBeInTheDocument()
  expect(getPartCorrectionAudit).not.toHaveBeenCalled()
  expect(getPartCorrectionCopyAudit).not.toHaveBeenCalled()
})

it('only loads opt-in corrections when an administrator opens the panel', async () => {
  vi.stubEnv('VITE_PART_CORRECTION_AUDIT', 'true')
  const user = userEvent.setup()
  const { rerender } = render(
    <ApprovalHistory partId={3} isAdmin={false} revision={0} />,
  )
  expect(
    screen.queryByRole('button', { name: 'Show approval lists' }),
  ).not.toBeInTheDocument()
  expect(getPartCorrectionAudit).not.toHaveBeenCalled()
  expect(getPartCorrectionCopyAudit).not.toHaveBeenCalled()
  rerender(<ApprovalHistory partId={3} isAdmin revision={0} />)
  expect(getPartCorrectionAudit).not.toHaveBeenCalled()
  expect(getPartCorrectionCopyAudit).not.toHaveBeenCalled()
  await user.click(screen.getByRole('button', { name: 'Show approval lists' }))
  expect(
    await screen.findByText('No part metadata corrections yet.'),
  ).toBeInTheDocument()
  expect(getPartCorrectionAudit).toHaveBeenCalledWith(
    3,
    null,
    expect.any(AbortSignal),
  )
  expect(getPartCorrectionCopyAudit).toHaveBeenCalledWith(
    3,
    null,
    expect.any(AbortSignal),
  )
  rerender(<ApprovalHistory partId={3} isAdmin revision={1} />)
  await waitFor(() => expect(getPartCorrectionAudit).toHaveBeenCalledTimes(2))
  expect(getPartCorrectionCopyAudit).toHaveBeenCalledTimes(2)
  rerender(<ApprovalHistory partId={3} isAdmin={false} revision={1} />)
  expect(
    screen.queryByRole('heading', { name: 'Part metadata corrections' }),
  ).not.toBeInTheDocument()
  expect(
    screen.queryByRole('heading', { name: 'Shared-part copy corrections' }),
  ).not.toBeInTheDocument()
})
