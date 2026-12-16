import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { partsApi } from '../data/partsApi'
import { productsApi } from '../data/productsApi'
import { PartsPage } from './PartsPage'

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
  vi.stubGlobal(
    'fetch',
    vi.fn().mockResolvedValue({
      ok: true,
      json: async () => ({
        partId: 3,
        details: part,
        products: [{ id: 7, name: 'Product' }],
        contentToken: 'v1:' + 'A'.repeat(64),
        submissionId: null,
        rowVersion: null,
      }),
    }),
  )
})
afterEach(() => {
  vi.unstubAllEnvs()
  vi.unstubAllGlobals()
})

it.each([
  ['admin', 'true', true],
  ['admin', 'false', false],
  ['approver', 'true', false],
  ['editor', 'true', false],
  ['reader', 'true', false],
])(
  'gates the part preview for %s with flag %s',
  async (role, flag, visible) => {
    vi.stubEnv('VITE_PART_CORRECTION_PREVIEW', flag)
    const user = userEvent.setup()
    render(<PartsPage productId={7} onBack={vi.fn()} roles={[role]} />)
    if (role === 'admin' || role === 'approver')
      await user.click(
        await screen.findByRole('button', { name: 'History Seal' }),
      )
    else
      await user.click(await screen.findByRole('button', { name: 'Edit Seal' }))
    expect(
      !!screen.queryByRole('button', { name: 'Open correction preview' }),
    ).toBe(visible)
    expect(fetch).not.toHaveBeenCalled()
  },
)

it('shows preview from both history and the regular part editor', async () => {
  vi.stubEnv('VITE_PART_CORRECTION_PREVIEW', 'true')
  const user = userEvent.setup()
  render(<PartsPage productId={7} onBack={vi.fn()} roles={['admin']} />)
  await user.click(await screen.findByRole('button', { name: 'History Seal' }))
  const dialog = screen.getByRole('dialog', { name: 'Approval history: Seal' })
  await user.click(
    within(dialog).getByRole('button', { name: 'Open correction preview' }),
  )
  expect(await within(dialog).findByDisplayValue('Seal')).toBeInTheDocument()
  await user.click(within(dialog).getByRole('button', { name: 'Close' }))
  await user.click(await screen.findByRole('button', { name: 'Edit Seal' }))
  await user.click(
    screen.getByRole('button', { name: 'Open correction preview' }),
  )
  expect((await screen.findAllByDisplayValue('Seal')).length).toBeGreaterThan(0)
  expect(
    vi.mocked(fetch).mock.calls.every((call) => call[1]?.method === 'GET'),
  ).toBe(true)
})
