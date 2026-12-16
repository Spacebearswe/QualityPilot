import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { getPartCorrectionAudit } from '../data/partCorrectionAudit'
import { partsApi } from '../data/partsApi'
import { productsApi } from '../data/productsApi'
import { PartsPage } from './PartsPage'

vi.mock('../data/partCorrectionAudit', () => ({
  getPartCorrectionAudit: vi.fn(),
}))
vi.mock('../data/partsApi', () => ({
  partsApi: {
    listForProduct: vi.fn(),
    currentSubmission: vi.fn(),
    approvalHistory: vi.fn(),
    workflowAudit: vi.fn(),
    pictures: vi.fn(),
    documents: vi.fn(),
  },
}))
vi.mock('../data/productsApi', () => ({ productsApi: { get: vi.fn() } }))

const part = {
  id: 3,
  name: 'Seal',
  description: '',
  manufacturer: '',
  designation: '',
  applicationDate: '2026-01-01T00:00:00Z',
}

beforeEach(() => {
  vi.resetAllMocks()
  vi.stubEnv('VITE_PART_CORRECTION_AUDIT', 'true')
  vi.mocked(partsApi.listForProduct).mockResolvedValue([part])
  vi.mocked(productsApi.get).mockResolvedValue({ ...part, id: 7 })
  vi.mocked(partsApi.currentSubmission).mockResolvedValue({
    partId: 3,
    submission: null,
  })
  vi.mocked(partsApi.approvalHistory).mockResolvedValue([])
  vi.mocked(partsApi.workflowAudit).mockResolvedValue([])
  vi.mocked(partsApi.pictures).mockResolvedValue([])
  vi.mocked(partsApi.documents).mockResolvedValue([])
  vi.mocked(getPartCorrectionAudit).mockResolvedValue({
    items: [],
    nextBefore: null,
  })
})
afterEach(() => vi.unstubAllEnvs())

it('lets an admin open the correction list from the part history dialog', async () => {
  const user = userEvent.setup()
  render(<PartsPage productId={7} onBack={vi.fn()} roles={['admin']} />)
  await user.click(await screen.findByRole('button', { name: 'History Seal' }))
  const dialog = screen.getByRole('dialog', { name: 'Approval history: Seal' })
  expect(getPartCorrectionAudit).not.toHaveBeenCalled()
  await user.click(
    within(dialog).getByRole('button', { name: 'Show approval lists' }),
  )
  expect(
    await within(dialog).findByText('No part metadata corrections yet.'),
  ).toBeInTheDocument()
  expect(getPartCorrectionAudit).toHaveBeenCalledWith(
    3,
    null,
    expect.any(AbortSignal),
  )
  await user.click(
    within(dialog).getByRole('button', { name: 'Hide approval lists' }),
  )
  expect(
    within(dialog).queryByText('No part metadata corrections yet.'),
  ).not.toBeInTheDocument()
})
