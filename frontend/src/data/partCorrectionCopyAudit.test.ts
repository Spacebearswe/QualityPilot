import { afterEach, expect, it, vi } from 'vitest'
import { getPartCorrectionCopyAudit } from './partCorrectionCopyAudit'

const details = {
  name: 'Seal',
  description: '',
  manufacturer: null,
  designation: 'A',
  applicationDate: '2026-12-16T00:00:00',
}
const entry = {
  id: 'operation-1',
  sourcePartId: 3,
  productId: 7,
  copyPartId: 12,
  userId: 'admin-id',
  identityProvider: 'aad',
  userDetails: 'Admin',
  occurredAt: '2026-12-16T10:00:00Z',
  reason: 'Correct typo',
  before: details,
  after: { ...details, name: 'New seal' },
  sourceProductIds: [7, 9],
}
const ok = (payload: unknown) => ({
  ok: true,
  status: 200,
  json: async () => payload,
})
afterEach(() => vi.unstubAllGlobals())

it('requests the selected source part and uncached continuation', async () => {
  const fetchMock = vi
    .fn()
    .mockResolvedValue(ok({ items: [entry], nextBefore: null }))
  vi.stubGlobal('fetch', fetchMock)
  const controller = new AbortController()
  await expect(
    getPartCorrectionCopyAudit(3, 80, controller.signal),
  ).resolves.toEqual({
    items: [entry],
    nextBefore: null,
  })
  expect(fetchMock).toHaveBeenCalledWith(
    '/api/corrections/admin/parts/3/copies/audit?before=80',
    { method: 'GET', cache: 'no-store', signal: controller.signal },
  )
  await getPartCorrectionCopyAudit(3, null)
  expect(fetchMock.mock.calls[1][0]).toBe(
    '/api/corrections/admin/parts/3/copies/audit',
  )
})

it('rejects invalid identifiers, failed responses and malformed retained entries', async () => {
  const fetchMock = vi.fn().mockResolvedValue({ ok: false, status: 403 })
  vi.stubGlobal('fetch', fetchMock)
  await expect(getPartCorrectionCopyAudit(3, null)).rejects.toThrow('403')
  await expect(getPartCorrectionCopyAudit(0, null)).rejects.toThrow(
    'valid source',
  )
  await expect(
    getPartCorrectionCopyAudit(3, Number.MAX_SAFE_INTEGER + 1),
  ).rejects.toThrow('cursor')
  expect(fetchMock).toHaveBeenCalledTimes(1)

  vi.mocked(fetchMock).mockResolvedValue(
    ok({
      items: [{ ...entry, sourceProductIds: [7, 7] }],
      nextBefore: null,
    }),
  )
  await expect(getPartCorrectionCopyAudit(3, null)).rejects.toThrow(
    'response is invalid',
  )
})
