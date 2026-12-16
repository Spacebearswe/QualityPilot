import { afterEach, expect, it, vi } from 'vitest'
import { getPartCorrectionPreparation } from './partCorrectionPreparation'

const preparation = {
  partId: 7,
  details: {
    name: 'Valve',
    description: '',
    manufacturer: null,
    designation: 'A',
    applicationDate: '2026-01-02T03:04:05.1234567',
  },
  products: [
    { id: 2, name: 'First' },
    { id: 4, name: 'Second' },
  ],
  contentToken: 'v1:' + 'A'.repeat(64),
  submissionId: 'a52298eb-863f-4d33-9672-41efb13bd4fa',
  rowVersion: 'AAAAAAAAAAE=',
}
const ok = (payload: unknown) => ({ ok: true, json: async () => payload })
afterEach(() => vi.unstubAllGlobals())

it('loads the exact baseline without caching and retains its date and rowversion', async () => {
  const fetchMock = vi.fn().mockResolvedValue(ok(preparation))
  vi.stubGlobal('fetch', fetchMock)
  const controller = new AbortController()
  await expect(
    getPartCorrectionPreparation(7, controller.signal),
  ).resolves.toEqual(preparation)
  expect(fetchMock).toHaveBeenCalledWith(
    '/api/corrections/admin/parts/7/preparation',
    { method: 'GET', cache: 'no-store', signal: controller.signal },
  )
})

it('accepts explicit null submission and an unlinked part', async () => {
  const result = {
    ...preparation,
    products: [],
    submissionId: null,
    rowVersion: null,
  }
  vi.stubGlobal('fetch', vi.fn().mockResolvedValue(ok(result)))
  await expect(getPartCorrectionPreparation(7)).resolves.toEqual(result)
})

it('surfaces server errors and rejects invalid IDs without a request', async () => {
  const fetchMock = vi.fn().mockResolvedValue({ ok: false, status: 403 })
  vi.stubGlobal('fetch', fetchMock)
  await expect(getPartCorrectionPreparation(7)).rejects.toThrow('403')
  await expect(getPartCorrectionPreparation(0)).rejects.toThrow('valid part')
  expect(fetchMock).toHaveBeenCalledTimes(1)
})

it.each([
  { ...preparation, partId: 8 },
  { ...preparation, details: { ...preparation.details, name: null } },
  {
    ...preparation,
    details: { ...preparation.details, applicationDate: 'not-a-date' },
  },
  {
    ...preparation,
    products: [
      { id: 2, name: 'A' },
      { id: 2, name: 'B' },
    ],
  },
  { ...preparation, products: [{ id: -1, name: 'A' }] },
  { ...preparation, contentToken: 'v1:bad' },
  { ...preparation, submissionId: null },
  { ...preparation, rowVersion: null },
  { ...preparation, rowVersion: 'AAAAAAAAAAF=' },
  { ...preparation, submissionId: '00000000-0000-0000-0000-000000000000' },
])('rejects invalid baseline values', async (value) => {
  vi.stubGlobal('fetch', vi.fn().mockResolvedValue(ok(value)))
  await expect(getPartCorrectionPreparation(7)).rejects.toThrow(
    'response is invalid',
  )
})
