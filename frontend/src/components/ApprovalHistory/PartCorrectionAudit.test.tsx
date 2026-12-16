import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, expect, it, vi } from 'vitest'
import {
  getPartCorrectionAudit,
  type PartCorrectionAuditEntry,
  type PartCorrectionAuditPage,
} from '../../data/partCorrectionAudit'
import { PartCorrectionAudit } from './PartCorrectionAudit'

vi.mock('../../data/partCorrectionAudit', () => ({
  getPartCorrectionAudit: vi.fn(),
}))

const entry: PartCorrectionAuditEntry = {
  id: 'one',
  submissionId: 'submission-1',
  userId: 'id-1',
  identityProvider: 'aad',
  userDetails: 'Admin',
  occurredAt: '2026-12-16T10:00:00Z',
  reason: 'Correct typo',
  before: {
    name: 'Before',
    description: 'Old notes',
    manufacturer: null,
    designation: 'A',
    applicationDate: '2026-01-01T10:00:00',
  },
  after: {
    name: 'After',
    description: 'New notes',
    manufacturer: '',
    designation: 'B',
    applicationDate: '2026-02-01T10:00:00',
  },
  productIds: [7, 9],
}

beforeEach(() => vi.resetAllMocks())

it('shows the historical values, identity, reason and affected products, then loads older records', async () => {
  const user = userEvent.setup()
  vi.mocked(getPartCorrectionAudit)
    .mockResolvedValueOnce({ items: [entry], nextBefore: 12 })
    .mockResolvedValueOnce({
      items: [{ ...entry, id: 'two', submissionId: null, productIds: [] }],
      nextBefore: null,
    })
  render(<PartCorrectionAudit partId={3} />)
  const section = await screen.findByRole('region', { name: 'Correction one' })
  expect(within(section).getByText('Reason: Correct typo')).toBeInTheDocument()
  expect(
    within(section).getByText('Administrator: Admin (aad: id-1)'),
  ).toBeInTheDocument()
  expect(
    within(section).getByText('Time (UTC): 2026-12-16T10:00:00Z'),
  ).toBeInTheDocument()
  expect(
    within(section).getByText('Submission: submission-1'),
  ).toBeInTheDocument()
  expect(
    within(section).getByText('Affected product IDs: 7, 9'),
  ).toBeInTheDocument()
  const table = within(section).getByRole('table', {
    name: 'Metadata changes for correction one',
  })
  const nameRow = within(table).getByText('Name').closest('tr')!
  expect(within(nameRow).getByText('Before')).toBeInTheDocument()
  expect(within(nameRow).getByText('After')).toBeInTheDocument()
  for (const text of [
    'Old notes',
    'New notes',
    '(not provided)',
    '(empty)',
    'A',
    'B',
    '2026-01-01T10:00:00',
    '2026-02-01T10:00:00',
  ])
    expect(within(table).getByText(text)).toBeInTheDocument()
  expect(
    screen.getByText(/does not mean the corrected details were reviewed/),
  ).toBeInTheDocument()
  await user.click(
    screen.getByRole('button', { name: 'Load older corrections' }),
  )
  const older = await screen.findByRole('region', { name: 'Correction two' })
  expect(within(older).getByText('Submission: None')).toBeInTheDocument()
  expect(
    within(older).getByText('Affected product IDs: None'),
  ).toBeInTheDocument()
  expect(getPartCorrectionAudit).toHaveBeenLastCalledWith(
    3,
    12,
    expect.any(AbortSignal),
  )
  expect(
    screen.queryByRole('button', { name: 'Load older corrections' }),
  ).not.toBeInTheDocument()
})

it('reports failures and allows retry without hiding already loaded records', async () => {
  const user = userEvent.setup()
  vi.mocked(getPartCorrectionAudit)
    .mockRejectedValueOnce(new Error('Initial failure'))
    .mockResolvedValueOnce({ items: [entry], nextBefore: 12 })
    .mockRejectedValueOnce(new Error('Page failure'))
    .mockResolvedValueOnce({ items: [], nextBefore: null })
  render(<PartCorrectionAudit partId={3} />)
  expect(await screen.findByRole('alert')).toHaveTextContent('Initial failure')
  expect(
    screen.queryByText('No part metadata corrections yet.'),
  ).not.toBeInTheDocument()
  await user.click(screen.getByRole('button', { name: 'Retry corrections' }))
  await screen.findByRole('region', { name: 'Correction one' })
  await user.click(
    screen.getByRole('button', { name: 'Load older corrections' }),
  )
  expect(await screen.findByRole('alert')).toHaveTextContent('Page failure')
  expect(
    screen.getByRole('region', { name: 'Correction one' }),
  ).toBeInTheDocument()
  await user.click(
    screen.getByRole('button', { name: 'Load older corrections' }),
  )
  await waitFor(() =>
    expect(screen.queryByRole('alert')).not.toBeInTheDocument(),
  )
})

it('rejects duplicate older records and refreshes from the newest page', async () => {
  const user = userEvent.setup()
  vi.mocked(getPartCorrectionAudit)
    .mockResolvedValueOnce({ items: [entry], nextBefore: 12 })
    .mockResolvedValueOnce({ items: [entry], nextBefore: null })
    .mockResolvedValueOnce({ items: [], nextBefore: null })
  render(<PartCorrectionAudit partId={3} />)
  await screen.findByRole('region', { name: 'Correction one' })
  await user.click(
    screen.getByRole('button', { name: 'Load older corrections' }),
  )
  expect(await screen.findByRole('alert')).toHaveTextContent(
    'duplicate entries',
  )
  expect(
    screen.getAllByRole('region', { name: 'Correction one' }),
  ).toHaveLength(1)
  await user.click(screen.getByRole('button', { name: 'Refresh corrections' }))
  expect(
    await screen.findByText('No part metadata corrections yet.'),
  ).toBeInTheDocument()
  expect(getPartCorrectionAudit).toHaveBeenLastCalledWith(
    3,
    null,
    expect.any(AbortSignal),
  )
})

it('discards a late response when changing parts', async () => {
  let resolveFirst!: (page: PartCorrectionAuditPage) => void
  vi.mocked(getPartCorrectionAudit)
    .mockImplementationOnce(
      () =>
        new Promise((resolve) => {
          resolveFirst = resolve
        }),
    )
    .mockResolvedValueOnce({ items: [], nextBefore: null })
  const { rerender } = render(<PartCorrectionAudit partId={3} />)
  const firstSignal = vi.mocked(getPartCorrectionAudit).mock.calls[0][2]!
  rerender(<PartCorrectionAudit partId={4} />)
  expect(firstSignal.aborted).toBe(true)
  expect(
    await screen.findByText('No part metadata corrections yet.'),
  ).toBeInTheDocument()
  resolveFirst({ items: [entry], nextBefore: null })
  await waitFor(() =>
    expect(
      screen.queryByRole('region', { name: 'Correction one' }),
    ).not.toBeInTheDocument(),
  )
})
