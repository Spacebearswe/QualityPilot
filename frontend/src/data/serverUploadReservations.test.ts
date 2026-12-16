import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import {
  listServerUploadReservations,
  listUploadIntents,
  restoreUploadIntent,
} from './uploadRecovery'

const owner = { userId: 'owner', identityProvider: 'aad' }
const id = 'a52298eb-863f-4d33-9672-41efb13bd4fa'
const item = {
  partId: 3,
  reservationId: id,
  kind: 'Document' as const,
  status: 'Pending' as const,
  attachmentId: null,
}
const ok = (payload: unknown) =>
  ({ ok: true, json: async () => payload }) as Response

beforeEach(() => localStorage.clear())
afterEach(() => vi.restoreAllMocks())

it('reads a bounded page using the requested part and offset without persisting it', async () => {
  const fetchMock = vi
    .spyOn(window, 'fetch')
    .mockResolvedValue(ok({ items: [item], nextOffset: null }))
  await expect(listServerUploadReservations(3, 50)).resolves.toEqual({
    items: [item],
    nextOffset: null,
  })
  expect(fetchMock).toHaveBeenCalledWith(
    '/api/workflow/parts/3/upload-reservations?offset=50',
    { method: 'GET', cache: 'no-store' },
  )
  expect(localStorage.length).toBe(0)
})

it('validates continuation and rejects invalid input, malformed items and HTTP errors', async () => {
  const fetchMock = vi
    .spyOn(window, 'fetch')
    .mockResolvedValueOnce(ok({ items: [item], nextOffset: 50 }))
    .mockResolvedValueOnce(
      ok({ items: [{ ...item, partId: 4 }], nextOffset: null }),
    )
    .mockResolvedValueOnce(ok({ items: [item, item], nextOffset: null }))
    .mockResolvedValueOnce(
      ok({ items: [{ ...item, status: 'Completed' }], nextOffset: null }),
    )
    .mockResolvedValueOnce({ ok: false, status: 503 } as Response)
  await expect(listServerUploadReservations(3, 0)).rejects.toThrow(
    'Invalid reservation listing',
  )
  await expect(listServerUploadReservations(3, 0)).rejects.toThrow('uncertain')
  await expect(listServerUploadReservations(3, 0)).rejects.toThrow(
    'Invalid reservation listing',
  )
  await expect(listServerUploadReservations(3, 0)).rejects.toThrow('uncertain')
  await expect(listServerUploadReservations(3, 0)).rejects.toThrow('503')
  await expect(listServerUploadReservations(0, 0)).rejects.toThrow(
    'Invalid part ID',
  )
  await expect(listServerUploadReservations(3, 1000001)).rejects.toThrow(
    'Invalid part ID',
  )
  expect(fetchMock).toHaveBeenCalledTimes(5)
})

it('restores a discovered ID explicitly and refuses to overwrite a different owner or corrupt record', () => {
  expect(restoreUploadIntent(localStorage, owner, item)).toEqual({
    version: 1,
    ...(({ partId, reservationId, kind }) => ({ partId, reservationId, kind }))(
      item,
    ),
    owner,
  })
  expect(listUploadIntents(localStorage, owner)).toHaveLength(1)
  expect(() =>
    restoreUploadIntent(localStorage, { ...owner, userId: 'other' }, item),
  ).toThrow('does not match')
  const key = `qualitypilot.upload-intent.v1.${id}`
  localStorage.setItem(key, '{')
  expect(() => restoreUploadIntent(localStorage, owner, item)).toThrow(
    'invalid',
  )
  expect(localStorage.getItem(key)).toBe('{')
})

it('surfaces storage failures rather than claiming a record was restored', () => {
  vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
    throw new Error('quota exceeded')
  })
  expect(() => restoreUploadIntent(localStorage, owner, item)).toThrow(
    'quota exceeded',
  )
  expect(localStorage.length).toBe(0)
})
