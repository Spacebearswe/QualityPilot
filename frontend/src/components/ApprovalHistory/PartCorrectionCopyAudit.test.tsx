import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, expect, it, vi } from 'vitest'
import {
  getPartCorrectionCopyAudit,
  type PartCorrectionCopyAuditEntry,
} from '../../data/partCorrectionCopyAudit'
import { PartCorrectionCopyAudit } from './PartCorrectionCopyAudit'

vi.mock('../../data/partCorrectionCopyAudit', () => ({
  getPartCorrectionCopyAudit: vi.fn(),
}))

const entry: PartCorrectionCopyAuditEntry = {
  id: 'copy-operation-1',
  sourcePartId: 3,
  productId: 7,
  copyPartId: 12,
  userId: 'admin-id',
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
  sourceProductIds: [7, 9],
}

beforeEach(() => vi.resetAllMocks())

it('shows copy scope, identity and changed details, then loads older records', async () => {
  const user = userEvent.setup()
  vi.mocked(getPartCorrectionCopyAudit)
    .mockResolvedValueOnce({ items: [entry], nextBefore: 12 })
    .mockResolvedValueOnce({
      items: [{ ...entry, id: 'copy-operation-2' }],
      nextBefore: null,
    })
  render(<PartCorrectionCopyAudit sourcePartId={3} />)
  const section = await screen.findByRole('region', {
    name: 'Copy correction copy-operation-1',
  })
  expect(within(section).getByText('Reason: Correct typo')).toBeInTheDocument()
  expect(
    within(section).getByText('Administrator: Admin (aad: admin-id)'),
  ).toBeInTheDocument()
  expect(within(section).getByText('Product moved: 7')).toBeInTheDocument()
  expect(
    within(section).getByText('New unsubmitted part ID: 12'),
  ).toBeInTheDocument()
  expect(
    within(section).getByText('Source product IDs before copy: 7, 9'),
  ).toBeInTheDocument()
  expect(
    within(section).getByText('Existing approvals were not copied.'),
  ).toBeInTheDocument()
  const table = within(section).getByRole('table', {
    name: 'Metadata changes for copy correction copy-operation-1',
  })
  const nameRow = within(table).getByText('Name').closest('tr')!
  expect(within(nameRow).getByText('Before')).toBeInTheDocument()
  expect(within(nameRow).getByText('After')).toBeInTheDocument()
  await user.click(
    screen.getByRole('button', { name: 'Load older copy corrections' }),
  )
  await waitFor(() =>
    expect(getPartCorrectionCopyAudit).toHaveBeenLastCalledWith(
      3,
      12,
      expect.any(AbortSignal),
    ),
  )
  expect(
    await screen.findByRole('region', {
      name: 'Copy correction copy-operation-2',
    }),
  ).toBeInTheDocument()
})
