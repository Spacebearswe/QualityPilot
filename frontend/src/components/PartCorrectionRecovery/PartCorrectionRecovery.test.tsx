import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import {
  preparePartCorrection,
  preparePartCorrectionCopy,
  type CorrectionRequest,
} from '../../data/partCorrectionRecovery'
import { installCorrectionTestLocks } from '../../data/testCorrectionLocks'
import { PartCorrectionRecovery } from './PartCorrectionRecovery'

const owner = { userId: 'owner', identityProvider: 'aad', userDetails: 'Admin' }
const id = 'a52298eb-863f-4d33-9672-41efb13bd4fa'
const key = `qualitypilot.part-correction-intent.v1.${id}`
const request: CorrectionRequest = {
  details: {
    name: 'Valve',
    description: 'Notes',
    manufacturer: 'Maker',
    designation: 'Type',
    applicationDate: '2026-01-02T03:04:05Z',
  },
  expectedContentToken: 'v1:' + 'A'.repeat(64),
  expectedSubmissionId: null,
  expectedRowVersion: null,
  expectedProductIds: [3, 5],
  reason: 'Correct typo',
  acknowledgeUnreviewedDetails: true,
}
const result = (status: string) => ({
  ok: true,
  json: async () => ({ partId: 7, operationId: id, status }),
})

beforeEach(async () => {
  localStorage.clear()
  installCorrectionTestLocks()
  vi.spyOn(crypto, 'randomUUID').mockReturnValue(id)
  vi.spyOn(window, 'confirm').mockReturnValue(true)
  await preparePartCorrection(localStorage, owner, 7, request)
})
afterEach(() => {
  vi.restoreAllMocks()
  vi.unstubAllGlobals()
})

it('cancels the exact saved request and rechecks before explicit acknowledgement', async () => {
  const fetchMock = vi.fn().mockResolvedValue(result('cancelled'))
  vi.stubGlobal('fetch', fetchMock)
  const user = userEvent.setup()
  render(<PartCorrectionRecovery owner={owner} />)
  const panel = await screen.findByRole('region', {
    name: 'Part correction recovery',
  })
  expect(panel).toHaveTextContent('Correct typo')
  expect(
    within(panel).getByRole('button', { name: `Acknowledge correction ${id}` }),
  ).toBeDisabled()
  await user.click(
    within(panel).getByRole('button', { name: `Cancel correction ${id}` }),
  )
  expect(
    await within(panel).findByText(/this operation ID is fenced/),
  ).toBeInTheDocument()
  expect(fetchMock).toHaveBeenCalledWith(
    `/api/corrections/admin/parts/7/operations/${id}/cancel`,
    {
      method: 'POST',
      cache: 'no-store',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(request),
    },
  )
  expect(localStorage.getItem(key)).not.toBeNull()
  await user.click(
    within(panel).getByRole('button', { name: `Acknowledge correction ${id}` }),
  )
  await waitFor(() => expect(localStorage.getItem(key)).toBeNull())
  expect(fetchMock).toHaveBeenCalledTimes(2)
})

it('cancels and acknowledges a copy using the selected product route', async () => {
  localStorage.clear()
  await preparePartCorrectionCopy(localStorage, owner, 7, 3, request)
  const fetchMock = vi.fn().mockResolvedValue({
    ok: true,
    json: async () => ({
      sourcePartId: 7,
      productId: 3,
      partId: null,
      operationId: id,
      status: 'cancelled',
    }),
  })
  vi.stubGlobal('fetch', fetchMock)
  const user = userEvent.setup()
  render(<PartCorrectionRecovery owner={owner} />)
  const panel = await screen.findByRole('region', {
    name: 'Part correction recovery',
  })
  expect(panel).toHaveTextContent('Copy for product 3 from part 7')
  await user.click(
    within(panel).getByRole('button', { name: `Cancel copy ${id}` }),
  )
  expect(
    await within(panel).findByText(/Cancelled; this operation ID is fenced/),
  ).toBeInTheDocument()
  expect(fetchMock).toHaveBeenCalledWith(
    `/api/corrections/admin/parts/7/products/3/copies/${id}/cancel`,
    {
      method: 'POST',
      cache: 'no-store',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(request),
    },
  )
  await user.click(
    within(panel).getByRole('button', { name: `Acknowledge copy ${id}` }),
  )
  await waitFor(() => expect(localStorage.getItem(key)).toBeNull())
  expect(fetchMock).toHaveBeenCalledTimes(2)
})

it('keeps the record when cancellation fails or the rechecked outcome changes', async () => {
  const fetchMock = vi
    .fn()
    .mockRejectedValueOnce(new Error('offline'))
    .mockResolvedValueOnce(result('cancelled'))
    .mockResolvedValueOnce(result('committed'))
  vi.stubGlobal('fetch', fetchMock)
  const user = userEvent.setup()
  render(<PartCorrectionRecovery owner={owner} />)
  const panel = await screen.findByRole('region', {
    name: 'Part correction recovery',
  })
  const cancel = within(panel).getByRole('button', {
    name: `Cancel correction ${id}`,
  })
  await user.click(cancel)
  expect(
    await within(panel).findByText(/Cancellation outcome is uncertain/),
  ).toBeInTheDocument()
  expect(localStorage.getItem(key)).not.toBeNull()
  await user.click(cancel)
  await within(panel).findByText(/this operation ID is fenced/)
  await user.click(
    within(panel).getByRole('button', { name: `Acknowledge correction ${id}` }),
  )
  expect(await within(panel).findByText(/outcome changed/)).toBeInTheDocument()
  expect(localStorage.getItem(key)).not.toBeNull()
})

it('retries only after confirmation and retains the record on a committed response', async () => {
  const fetchMock = vi.fn().mockResolvedValue({
    ok: true,
    json: async () => ({ partId: 7, operationId: id }),
  })
  vi.stubGlobal('fetch', fetchMock)
  vi.mocked(window.confirm).mockReturnValueOnce(false)
  const user = userEvent.setup()
  render(<PartCorrectionRecovery owner={owner} />)
  const retry = await screen.findByRole('button', {
    name: `Retry correction ${id}`,
  })
  await user.click(retry)
  expect(fetchMock).not.toHaveBeenCalled()
  await user.click(retry)
  expect(
    await screen.findByText(/Committed; inspect current part/),
  ).toBeInTheDocument()
  expect(fetchMock.mock.calls[0][1].body).toBe(JSON.stringify(request))
  expect(localStorage.getItem(key)).not.toBeNull()
})

it('shows changed identity without allowing replay or cancellation', async () => {
  vi.stubGlobal('fetch', vi.fn())
  render(
    <PartCorrectionRecovery owner={{ ...owner, userDetails: 'Changed' }} />,
  )
  expect(
    await screen.findByText(/display identity changed/),
  ).toBeInTheDocument()
  expect(
    screen.getByRole('button', { name: `Cancel correction ${id}` }),
  ).toBeDisabled()
  expect(
    screen.getByRole('button', { name: `Retry correction ${id}` }),
  ).toBeDisabled()
  expect(fetch).not.toHaveBeenCalled()
})

it('reports corrupt records without sending or deleting them', async () => {
  localStorage.setItem(key, '{')
  vi.stubGlobal('fetch', vi.fn())
  render(<PartCorrectionRecovery owner={owner} />)
  expect(
    await screen.findByText(/Invalid correction recovery record/),
  ).toBeInTheDocument()
  expect(localStorage.getItem(key)).toBe('{')
  expect(fetch).not.toHaveBeenCalled()
})
