import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import {
  acknowledgePartCreation,
  cancelPartCreation,
  getPartCreationStatus,
  listPartCreationIntents,
  preparePartCreation,
  retryPartCreation,
} from './partCreationRecovery'

const owner = { userId: 'owner', identityProvider: 'aad' }
const id = 'a52298eb-863f-4d33-9672-41efb13bd4fa'
const details = {
  name: 'Seal',
  description: 'Notes',
  manufacturer: '',
  designation: '',
  applicationDate: '2026-01-02T03:04:05.000Z',
}
const part = { id: 8, ...details }
const completed = { productId: 7, requestId: id, status: 'Completed', part }
const cancelled = {
  productId: 7,
  requestId: id,
  status: 'Cancelled',
  part: null,
}
const response = (value: unknown) => ({ ok: true, json: async () => value })

beforeEach(() => {
  localStorage.clear()
  vi.spyOn(crypto, 'randomUUID').mockReturnValue(id)
})
afterEach(() => {
  vi.restoreAllMocks()
  vi.unstubAllGlobals()
})

describe('part creation recovery', () => {
  it('persists exact owner and details before explicitly sending and survives a reload', async () => {
    const fetchMock = vi.fn().mockResolvedValue(response(completed))
    vi.stubGlobal('fetch', fetchMock)
    const editableDetails = { ...details }
    const intent = preparePartCreation(localStorage, owner, 7, editableDetails)
    expect(fetchMock).not.toHaveBeenCalled()
    editableDetails.description = 'Changed locally'
    expect(listPartCreationIntents(localStorage, owner)).toEqual([intent])
    expect(
      listPartCreationIntents(localStorage, { ...owner, userId: 'Owner' }),
    ).toEqual([])
    expect(intent.details.description).toBe('Notes')
    const restored = listPartCreationIntents(localStorage, owner)[0]
    expect(await retryPartCreation(localStorage, owner, restored)).toEqual(
      completed,
    )
    expect(fetchMock).toHaveBeenCalledWith(
      `/api/workflow/products/7/part-creations/${id}`,
      {
        method: 'PUT',
        cache: 'no-store',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(intent.details),
      },
    )
    expect(listPartCreationIntents(localStorage, owner)).toEqual([intent])
  })

  it('retains the request when status is missing or the server returns an error', async () => {
    const fetchMock = vi
      .fn()
      .mockResolvedValueOnce({ ok: false, status: 404 })
      .mockResolvedValueOnce({ ok: false, status: 503 })
    vi.stubGlobal('fetch', fetchMock)
    const intent = preparePartCreation(localStorage, owner, 7, details)
    await expect(
      getPartCreationStatus(localStorage, owner, intent),
    ).rejects.toThrow('delayed request')
    await expect(
      cancelPartCreation(localStorage, owner, intent),
    ).rejects.toThrow('503')
    expect(fetchMock.mock.calls[1][0]).toBe(
      `/api/workflow/products/7/part-creations/${id}/cancel`,
    )
    expect(fetchMock.mock.calls[1][1].body).toBe(JSON.stringify(intent.details))
    expect(listPartCreationIntents(localStorage, owner)).toEqual([intent])
    expect(() => preparePartCreation(localStorage, owner, 7, details)).toThrow(
      'existing creation recovery record',
    )
  })

  it.each([
    { ...completed, requestId: '00000000-0000-0000-0000-000000000001' },
    { ...completed, productId: 9 },
    { ...completed, part: { ...part, id: 0 } },
    { ...completed, part: { ...part, name: null } },
    { ...cancelled, part },
    { ...completed, status: 'Pending' },
  ])('retains the request after a malformed result', async (value) => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(response(value)))
    const intent = preparePartCreation(localStorage, owner, 7, details)
    await expect(
      retryPartCreation(localStorage, owner, intent),
    ).rejects.toThrow('Invalid creation response')
    expect(listPartCreationIntents(localStorage, owner)).toEqual([intent])
  })

  it('checks status again before acknowledging and never treats missing status as terminal', async () => {
    const fetchMock = vi
      .fn()
      .mockResolvedValueOnce(response(completed))
      .mockResolvedValueOnce({ ok: false, status: 404 })
      .mockResolvedValueOnce(response(completed))
    vi.stubGlobal('fetch', fetchMock)
    const intent = preparePartCreation(localStorage, owner, 7, details)
    const result = await getPartCreationStatus(localStorage, owner, intent)
    await expect(
      acknowledgePartCreation(localStorage, owner, intent, result),
    ).rejects.toThrow('delayed request')
    expect(listPartCreationIntents(localStorage, owner)).toEqual([intent])
    await acknowledgePartCreation(localStorage, owner, intent, result)
    expect(listPartCreationIntents(localStorage, owner)).toEqual([])
    expect(fetchMock).toHaveBeenCalledTimes(3)
  })

  it('rejects stale acknowledgement and mismatched or tampered owner and details', async () => {
    const fetchMock = vi.fn().mockResolvedValue(response(cancelled))
    vi.stubGlobal('fetch', fetchMock)
    const intent = preparePartCreation(localStorage, owner, 7, details)
    await expect(
      acknowledgePartCreation(localStorage, owner, intent, {
        ...completed,
        status: 'Completed',
      }),
    ).rejects.toThrow('changed')
    await expect(
      retryPartCreation(localStorage, { ...owner, userId: 'other' }, intent),
    ).rejects.toThrow('does not belong')
    await expect(
      retryPartCreation(localStorage, owner, {
        ...intent,
        details: { ...details, name: 'Other' },
      }),
    ).rejects.toThrow('does not match')
    expect(fetchMock).toHaveBeenCalledTimes(1)
    expect(listPartCreationIntents(localStorage, owner)).toEqual([intent])
  })

  it('preserves a record if writing succeeds but verification fails before sending', () => {
    const fetchMock = vi.fn()
    vi.stubGlobal('fetch', fetchMock)
    const setItem = Storage.prototype.setItem
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(function (
      this: Storage,
      key,
      value,
    ) {
      setItem.call(this, key, value)
      throw new Error('Storage write could not be verified')
    })
    expect(() => preparePartCreation(localStorage, owner, 7, details)).toThrow(
      'A record may exist',
    )
    expect(fetchMock).not.toHaveBeenCalled()
    expect(listPartCreationIntents(localStorage, owner)).toHaveLength(1)
  })

  it('retains the record on conflict or network failure without automatically retrying', async () => {
    const fetchMock = vi
      .fn()
      .mockResolvedValueOnce({ ok: false, status: 409 })
      .mockRejectedValueOnce(new Error('network unavailable'))
    vi.stubGlobal('fetch', fetchMock)
    const intent = preparePartCreation(localStorage, owner, 7, details)
    await expect(
      retryPartCreation(localStorage, owner, intent),
    ).rejects.toThrow('409')
    await expect(
      retryPartCreation(localStorage, owner, intent),
    ).rejects.toThrow('network unavailable')
    expect(fetchMock).toHaveBeenCalledTimes(2)
    expect(fetchMock.mock.calls[0]).toEqual(fetchMock.mock.calls[1])
    expect(listPartCreationIntents(localStorage, owner)).toEqual([intent])
  })

  it('retains a cancelled intent when acknowledgement cannot remove it', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(response(cancelled)))
    const intent = preparePartCreation(localStorage, owner, 7, details)
    const result = await cancelPartCreation(localStorage, owner, intent)
    vi.spyOn(Storage.prototype, 'removeItem').mockImplementation(() => {
      throw new Error('removal denied')
    })
    await expect(
      acknowledgePartCreation(localStorage, owner, intent, result),
    ).rejects.toThrow('removal denied')
    expect(listPartCreationIntents(localStorage, owner)).toEqual([intent])
  })

  it('fails closed for corrupt records, oversized data, invalid identity and invalid date', () => {
    localStorage.setItem('qualitypilot.part-creation-intent.v1.bad', '{')
    expect(() => preparePartCreation(localStorage, owner, 7, details)).toThrow(
      'Invalid creation recovery record',
    )
    localStorage.clear()
    expect(() =>
      preparePartCreation(localStorage, { ...owner, userId: '' }, 7, details),
    ).toThrow('Invalid')
    expect(() =>
      preparePartCreation(localStorage, owner, 7, {
        ...details,
        applicationDate: 'invalid',
      }),
    ).toThrow('Invalid')
    expect(() =>
      preparePartCreation(localStorage, owner, 7, {
        ...details,
        description: 'x'.repeat(65536),
      }),
    ).toThrow('size limit')
    expect(localStorage.length).toBe(0)
  })
})
