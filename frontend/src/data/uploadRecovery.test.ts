import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import {
  acknowledgeReservedUpload,
  beginReservedUpload,
  cancelReservedUpload,
  completeReservedUpload,
  getUploadReservation,
  listUploadIntents,
} from './uploadRecovery'

const owner = { userId: 'owner-1', identityProvider: 'aad' }
const other = { userId: 'owner-2', identityProvider: 'aad' }
const id = 'a52298eb-863f-4d33-9672-41efb13bd4fa'
const intent = {
  version: 1 as const,
  reservationId: id,
  partId: 3,
  kind: 'Document' as const,
  owner,
}
const content = {
  name: 'sheet.txt',
  notes: '',
  contentType: 'text/plain',
  originalBase64: 'dGVzdA==',
}
const view = (
  status: 'Pending' | 'Completed' | 'Cancelled',
  attachmentId: number | null = null,
) => ({
  partId: 3,
  reservationId: id,
  kind: 'Document',
  status,
  attachmentId,
})
const ok = (payload: unknown) => ({
  ok: true,
  status: 200,
  json: async () => payload,
})

beforeEach(() => {
  localStorage.clear()
  vi.spyOn(crypto, 'randomUUID').mockReturnValue(id)
})
afterEach(() => vi.restoreAllMocks())

it('persists an owner-scoped intent before reserving without storing content', async () => {
  const fetchMock = vi.spyOn(window, 'fetch').mockImplementation(async () => {
    expect(listUploadIntents(localStorage, owner)).toEqual([intent])
    return ok(view('Pending')) as Response
  })
  const result = await beginReservedUpload(localStorage, owner, 3, 'Document')
  expect(result).toEqual({ intent, reservation: view('Pending') })
  expect(fetchMock).toHaveBeenCalledWith(
    `/api/workflow/parts/3/upload-reservations/${id}/Document`,
    {
      method: 'PUT',
      cache: 'no-store',
    },
  )
  expect(JSON.stringify(localStorage)).not.toContain('sheet.txt')
  expect(listUploadIntents(localStorage, other)).toEqual([])
})

it('never sends a reservation if durable storage fails', async () => {
  const fetchMock = vi.spyOn(window, 'fetch')
  vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
    throw new Error('quota exceeded')
  })
  await expect(
    beginReservedUpload(localStorage, owner, 3, 'Document'),
  ).rejects.toThrow('quota exceeded')
  expect(fetchMock).not.toHaveBeenCalled()
})

it('retains the intent after lost reserve, missing status and cancellation failure', async () => {
  const fetchMock = vi
    .spyOn(window, 'fetch')
    .mockRejectedValueOnce(new Error('connection lost'))
    .mockResolvedValueOnce({ ok: false, status: 404 } as Response)
    .mockResolvedValueOnce({ ok: false, status: 503 } as Response)
  await expect(
    beginReservedUpload(localStorage, owner, 3, 'Document'),
  ).rejects.toThrow('connection lost')
  expect(listUploadIntents(localStorage, owner)).toEqual([intent])
  await expect(
    getUploadReservation(localStorage, owner, intent),
  ).rejects.toThrow('404')
  await expect(
    cancelReservedUpload(localStorage, owner, intent),
  ).rejects.toThrow('503')
  expect(listUploadIntents(localStorage, owner)).toEqual([intent])
  expect(fetchMock).toHaveBeenCalledTimes(3)
})

it('explains a reserve conflict without assuming its cause or dropping the intent', async () => {
  vi.spyOn(window, 'fetch').mockResolvedValueOnce({
    ok: false,
    status: 409,
  } as Response)
  await expect(
    beginReservedUpload(localStorage, owner, 3, 'Document'),
  ).rejects.toThrow(
    /Another upload may be pending, or the request may conflict for another reason/,
  )
  expect(listUploadIntents(localStorage, owner)).toEqual([intent])
})

it('checks status, sends completion, and preserves the intent after success and conflict', async () => {
  const fetchMock = vi
    .spyOn(window, 'fetch')
    .mockResolvedValueOnce(ok(view('Pending')) as Response)
    .mockResolvedValueOnce(ok(view('Pending')) as Response)
    .mockResolvedValueOnce(ok(view('Completed', 42)) as Response)
    .mockResolvedValueOnce({ ok: false, status: 409 } as Response)
  await beginReservedUpload(localStorage, owner, 3, 'Document')
  await expect(
    getUploadReservation(localStorage, owner, intent),
  ).resolves.toEqual(view('Pending'))
  await expect(
    completeReservedUpload(localStorage, owner, intent, content),
  ).resolves.toEqual(view('Completed', 42))
  expect(fetchMock.mock.calls[2]).toEqual([
    `/api/workflow/parts/3/upload-reservations/${id}/Document/complete`,
    {
      method: 'POST',
      cache: 'no-store',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(content),
    },
  ])
  await expect(
    cancelReservedUpload(localStorage, owner, intent),
  ).rejects.toThrow('409')
  expect(listUploadIntents(localStorage, owner)).toEqual([intent])
})

it('retains the identity after a lost completion response and recovers the committed result', async () => {
  const fetchMock = vi
    .spyOn(window, 'fetch')
    .mockResolvedValueOnce(ok(view('Pending')) as Response)
    .mockRejectedValueOnce(new Error('response lost'))
    .mockResolvedValueOnce(ok(view('Completed', 42)) as Response)
  await beginReservedUpload(localStorage, owner, 3, 'Document')
  await expect(
    completeReservedUpload(localStorage, owner, intent, content),
  ).rejects.toThrow('response lost')
  const recovered = listUploadIntents(localStorage, owner)
  expect(recovered).toEqual([intent])
  await expect(
    getUploadReservation(localStorage, owner, recovered[0]),
  ).resolves.toEqual(view('Completed', 42))
  expect(fetchMock).toHaveBeenCalledTimes(3)
})

it('acknowledges only a freshly verified terminal reservation', async () => {
  vi.spyOn(window, 'fetch')
    .mockResolvedValueOnce(ok(view('Pending')) as Response)
    .mockResolvedValueOnce(ok(view('Pending')) as Response)
    .mockResolvedValueOnce({ ok: false, status: 404 } as Response)
    .mockResolvedValueOnce(ok(view('Cancelled')) as Response)
  await beginReservedUpload(localStorage, owner, 3, 'Document')
  await expect(
    acknowledgeReservedUpload(localStorage, owner, intent),
  ).rejects.toThrow('still pending')
  await expect(
    acknowledgeReservedUpload(localStorage, owner, intent),
  ).rejects.toThrow('404')
  expect(listUploadIntents(localStorage, owner)).toEqual([intent])
  await expect(
    acknowledgeReservedUpload(localStorage, owner, intent),
  ).resolves.toEqual(view('Cancelled'))
  expect(listUploadIntents(localStorage, owner)).toEqual([])
})

it('accepts a cancellation tombstone but never reports it as pending', async () => {
  vi.spyOn(window, 'fetch')
    .mockResolvedValueOnce(ok(view('Cancelled')) as Response)
    .mockResolvedValueOnce(ok(view('Cancelled')) as Response)
  const result = await beginReservedUpload(localStorage, owner, 3, 'Document')
  expect(result.reservation.status).toBe('Cancelled')
  await expect(
    cancelReservedUpload(localStorage, owner, intent),
  ).resolves.toEqual(view('Cancelled'))
})

it('rejects mismatched or invalid server responses without discarding the intent', async () => {
  vi.spyOn(window, 'fetch')
    .mockResolvedValueOnce(ok(view('Pending')) as Response)
    .mockResolvedValueOnce(
      ok({ ...view('Completed', 42), partId: 4 }) as Response,
    )
    .mockResolvedValueOnce(ok(view('Completed', null)) as Response)
    .mockResolvedValueOnce(ok(view('Pending')) as Response)
  await beginReservedUpload(localStorage, owner, 3, 'Document')
  await expect(
    getUploadReservation(localStorage, owner, intent),
  ).rejects.toThrow('uncertain')
  await expect(
    getUploadReservation(localStorage, owner, intent),
  ).rejects.toThrow('uncertain')
  await expect(
    cancelReservedUpload(localStorage, owner, intent),
  ).rejects.toThrow('uncertain')
  expect(listUploadIntents(localStorage, owner)).toEqual([intent])
})

it('rejects altered, foreign and corrupt intents before sending requests', async () => {
  const fetchMock = vi
    .spyOn(window, 'fetch')
    .mockResolvedValue(ok(view('Pending')) as Response)
  await beginReservedUpload(localStorage, owner, 3, 'Document')
  await expect(
    getUploadReservation(localStorage, other, intent),
  ).rejects.toThrow('current user')
  await expect(
    getUploadReservation(localStorage, owner, { ...intent, partId: 9 }),
  ).rejects.toThrow('does not match')
  localStorage.setItem(`qualitypilot.upload-intent.v1.${id}`, '{')
  expect(() => listUploadIntents(localStorage, owner)).toThrow('invalid')
  expect(fetchMock).toHaveBeenCalledTimes(1)
})
