import { afterEach, expect, it, vi } from 'vitest'
import { getPartCorrectionAudit } from './partCorrectionAudit'

const details = {
  name: 'Seal',
  description: '',
  manufacturer: null,
  designation: 'A',
  applicationDate: '2026-12-16T00:00:00',
}
const entry = {
  id: 'operation-1',
  submissionId: null,
  userId: 'admin-id',
  identityProvider: 'aad',
  userDetails: 'Admin',
  occurredAt: '2026-12-16T10:00:00Z',
  reason: 'Correct typo',
  before: details,
  after: { ...details, name: 'New seal' },
  productIds: [1, 2],
}
const ok = (payload: unknown) => ({
  ok: true,
  status: 200,
  json: async () => payload,
})
afterEach(() => vi.unstubAllGlobals())

it('requests the correct part and exclusive continuation without browser caching', async () => {
  const fetchMock = vi
    .fn()
    .mockResolvedValue(ok({ items: [entry], nextBefore: null }))
  vi.stubGlobal('fetch', fetchMock)
  const controller = new AbortController()
  await expect(
    getPartCorrectionAudit(3, 80, controller.signal),
  ).resolves.toEqual({ items: [entry], nextBefore: null })
  expect(fetchMock).toHaveBeenCalledWith(
    '/api/corrections/admin/parts/3/audit?before=80',
    {
      method: 'GET',
      cache: 'no-store',
      signal: controller.signal,
    },
  )
  await getPartCorrectionAudit(3, null)
  expect(fetchMock.mock.calls[1][0]).toBe(
    '/api/corrections/admin/parts/3/audit',
  )
})

it('accepts a full page with a strictly decreasing continuation', async () => {
  const page = {
    items: Array.from({ length: 50 }, (_, index) => ({
      ...entry,
      id: String(index),
    })),
    nextBefore: 30,
  }
  vi.stubGlobal('fetch', vi.fn().mockResolvedValue(ok(page)))
  await expect(getPartCorrectionAudit(3, 80)).resolves.toEqual(page)
})

it('reports server failure and rejects invalid identifiers before a request', async () => {
  const fetchMock = vi.fn().mockResolvedValue({ ok: false, status: 403 })
  vi.stubGlobal('fetch', fetchMock)
  await expect(getPartCorrectionAudit(3, null)).rejects.toThrow('403')
  await expect(getPartCorrectionAudit(0, null)).rejects.toThrow('valid part')
  await expect(
    getPartCorrectionAudit(3, Number.MAX_SAFE_INTEGER + 1),
  ).rejects.toThrow('cursor')
  expect(fetchMock).toHaveBeenCalledTimes(1)
})

it.each([
  { items: null, nextBefore: null },
  { items: [{ ...entry, before: {} }], nextBefore: null },
  { items: [{ ...entry, productIds: [1, 1] }], nextBefore: null },
  { items: [entry, entry], nextBefore: null },
  { items: [entry], nextBefore: 10 },
  {
    items: Array.from({ length: 51 }, (_, index) => ({
      ...entry,
      id: String(index),
    })),
    nextBefore: null,
  },
  {
    items: Array.from({ length: 50 }, (_, index) => ({
      ...entry,
      id: String(index),
    })),
    nextBefore: Number.MAX_SAFE_INTEGER + 1,
  },
  {
    items: Array.from({ length: 50 }, (_, index) => ({
      ...entry,
      id: String(index),
    })),
    nextBefore: 80,
  },
])('rejects invalid page shapes or cursors', async (page) => {
  vi.stubGlobal('fetch', vi.fn().mockResolvedValue(ok(page)))
  await expect(getPartCorrectionAudit(3, 80)).rejects.toThrow(
    'response is invalid',
  )
})
