import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import {
  acknowledgePartCorrection,
  cancelPartCorrection,
  listPartCorrectionIntents,
  preparePartCorrection,
  preparePartCorrectionCopy,
  retryPartCorrection,
  type CorrectionRequest,
} from './partCorrectionRecovery'
import { installCorrectionTestLocks } from './testCorrectionLocks'

const owner = { userId: 'owner', identityProvider: 'aad', userDetails: 'Admin' }
const operation = 'a52298eb-863f-4d33-9672-41efb13bd4fa'
const request: CorrectionRequest = {
  details: {
    name: 'New',
    description: 'Notes',
    manufacturer: '',
    designation: '',
    applicationDate: '2026-01-02T03:04:05.1234567',
  },
  expectedContentToken: 'v1:' + 'A'.repeat(64),
  expectedSubmissionId: 'a52298eb-863f-4d33-9672-41efb13bd4fb',
  expectedRowVersion: 'AAAAAAAAAAE=',
  expectedProductIds: [3, 5],
  reason: 'Correct typo',
  acknowledgeUnreviewedDetails: true,
}
const success = {
  ok: true,
  json: async () => ({ partId: 7, operationId: operation }),
}

beforeEach(() => {
  localStorage.clear()
  installCorrectionTestLocks()
  vi.spyOn(crypto, 'randomUUID').mockReturnValue(operation)
})
afterEach(() => {
  vi.restoreAllMocks()
  vi.unstubAllGlobals()
})

it('persists exact body before sending and replays the same operation after reload', async () => {
  const fetchMock = vi.fn().mockResolvedValue(success)
  vi.stubGlobal('fetch', fetchMock)
  const editable = structuredClone(request)
  const intent = await preparePartCorrection(localStorage, owner, 7, editable)
  expect(fetchMock).not.toHaveBeenCalled()
  editable.details.name = 'Changed locally'
  editable.expectedProductIds.push(9)
  const restored = listPartCorrectionIntents(localStorage, owner)[0]
  expect(restored).toEqual(intent)
  expect(JSON.parse(restored.body)).toEqual(request)
  await retryPartCorrection(localStorage, owner, restored)
  await retryPartCorrection(localStorage, owner, restored)
  expect(fetchMock).toHaveBeenCalledTimes(2)
  expect(fetchMock.mock.calls[0]).toEqual(fetchMock.mock.calls[1])
  expect(fetchMock).toHaveBeenCalledWith(
    `/api/corrections/admin/parts/7/operations/${operation}`,
    {
      method: 'PUT',
      cache: 'no-store',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(request),
    },
  )
  expect(listPartCorrectionIntents(localStorage, owner)).toEqual([intent])
})

it('routes copy retries and cancellation by confirmed product', async () => {
  const fetchMock = vi
    .fn()
    .mockResolvedValueOnce({
      ok: true,
      json: async () => ({
        sourcePartId: 7,
        productId: 3,
        partId: 19,
        operationId: operation,
      }),
    })
    .mockResolvedValueOnce({
      ok: true,
      json: async () => ({
        sourcePartId: 7,
        productId: 3,
        partId: 19,
        operationId: operation,
        status: 'committed',
      }),
    })
    .mockResolvedValueOnce({
      ok: true,
      json: async () => ({
        sourcePartId: 7,
        productId: 3,
        partId: null,
        operationId: operation,
        status: 'cancelled',
      }),
    })
  vi.stubGlobal('fetch', fetchMock)
  const copy = await preparePartCorrectionCopy(
    localStorage,
    owner,
    7,
    3,
    request,
  )
  expect(copy).toMatchObject({ kind: 'copy', partId: 7, productId: 3 })
  expect(listPartCorrectionIntents(localStorage, owner)).toEqual([copy])
  expect(await retryPartCorrection(localStorage, owner, copy)).toBe('committed')
  expect(await cancelPartCorrection(localStorage, owner, copy)).toBe(
    'committed',
  )
  expect(await cancelPartCorrection(localStorage, owner, copy)).toBe(
    'cancelled',
  )
  expect(fetchMock.mock.calls[0]).toEqual([
    `/api/corrections/admin/parts/7/products/3/copies/${operation}`,
    {
      method: 'POST',
      cache: 'no-store',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(request),
    },
  ])
  expect(fetchMock.mock.calls[1][0]).toBe(
    `/api/corrections/admin/parts/7/products/3/copies/${operation}/cancel`,
  )
  expect(fetchMock.mock.calls[1][1].body).toBe(JSON.stringify(request))
})

it('reports a fenced copy retry as cancelled and retains its exact intent', async () => {
  vi.stubGlobal(
    'fetch',
    vi.fn().mockResolvedValue({
      ok: true,
      json: async () => ({
        sourcePartId: 7,
        productId: 3,
        partId: null,
        operationId: operation,
        status: 'cancelled',
      }),
    }),
  )
  const copy = await preparePartCorrectionCopy(
    localStorage,
    owner,
    7,
    3,
    request,
  )
  expect(await retryPartCorrection(localStorage, owner, copy)).toBe('cancelled')
  expect(listPartCorrectionIntents(localStorage, owner)).toEqual([copy])
})

it('rejects copy intents outside the confirmed products and retains malformed outcomes', async () => {
  await expect(
    preparePartCorrectionCopy(localStorage, owner, 7, 9, request),
  ).rejects.toThrow('confirmed linked-product scope')
  const fetchMock = vi.fn().mockResolvedValue({
    ok: true,
    json: async () => ({
      sourcePartId: 7,
      productId: 5,
      partId: null,
      operationId: operation,
      status: 'cancelled',
    }),
  })
  vi.stubGlobal('fetch', fetchMock)
  const copy = await preparePartCorrectionCopy(
    localStorage,
    owner,
    7,
    3,
    request,
  )
  await expect(retryPartCorrection(localStorage, owner, copy)).rejects.toThrow(
    'Invalid correction response',
  )
  expect(listPartCorrectionIntents(localStorage, owner)).toEqual([copy])
})

it('serializes competing preparations and keeps only one intent for the same part', async () => {
  vi.mocked(crypto.randomUUID)
    .mockReturnValueOnce(operation)
    .mockReturnValueOnce('a52298eb-863f-4d33-9672-41efb13bd4fb')
  const fetchMock = vi.fn()
  vi.stubGlobal('fetch', fetchMock)
  const results = await Promise.allSettled([
    preparePartCorrection(localStorage, owner, 7, request),
    preparePartCorrection(
      localStorage,
      { ...owner, userId: 'other' },
      7,
      request,
    ),
  ])
  expect(results[0].status).toBe('fulfilled')
  expect(results[1].status).toBe('rejected')
  if (results[1].status === 'rejected')
    expect(results[1].reason).toHaveProperty(
      'message',
      expect.stringContaining('already exists'),
    )
  expect(listPartCorrectionIntents(localStorage, owner)).toHaveLength(1)
  expect(fetchMock).not.toHaveBeenCalled()
})

it('captures the request and identity before waiting for a competing tab', async () => {
  let release = () => {}
  let started = () => {}
  const acquired = new Promise<void>((resolve) => {
    started = resolve
  })
  const gate = new Promise<void>((resolve) => {
    release = resolve
  })
  const blocker = navigator.locks.request(
    'qualitypilot.part-correction-intents.v1',
    async () => {
      started()
      await gate
    },
  )
  await acquired
  const editable = structuredClone(request)
  const identity = { ...owner }
  const pending = preparePartCorrection(localStorage, identity, 7, editable)
  editable.details.name = 'Changed'
  identity.userDetails = 'Changed'
  release()
  await blocker
  const intent = await pending
  expect(JSON.parse(intent.body)).toEqual(request)
  expect(intent.owner).toEqual(owner)
})

it('fails closed when shared storage or browser locking is unavailable', async () => {
  const fetchMock = vi.fn()
  vi.stubGlobal('fetch', fetchMock)
  await expect(
    preparePartCorrection(sessionStorage, owner, 7, request),
  ).rejects.toThrow('shared local browser storage')
  const original = navigator
  vi.stubGlobal(
    'navigator',
    new Proxy(original, {
      get(target, property) {
        return property === 'locks'
          ? undefined
          : Reflect.get(target, property, target)
      },
    }),
  )
  await expect(
    preparePartCorrection(localStorage, owner, 7, request),
  ).rejects.toThrow('lock support')
  expect(localStorage.length).toBe(0)
  expect(fetchMock).not.toHaveBeenCalled()
})

it('retains a resolved record when acknowledgement cannot acquire browser locking', async () => {
  const intent = await preparePartCorrection(localStorage, owner, 7, request)
  const fetchMock = vi.fn().mockResolvedValue({
    ok: true,
    json: async () => ({
      partId: 7,
      operationId: operation,
      status: 'cancelled',
    }),
  })
  vi.stubGlobal('fetch', fetchMock)
  const original = navigator
  vi.stubGlobal(
    'navigator',
    new Proxy(original, {
      get(target, property) {
        return property === 'locks'
          ? undefined
          : Reflect.get(target, property, target)
      },
    }),
  )
  await expect(
    acknowledgePartCorrection(localStorage, owner, intent, 'cancelled'),
  ).rejects.toThrow('lock support')
  expect(fetchMock).toHaveBeenCalledTimes(1)
  expect(listPartCorrectionIntents(localStorage, owner)).toEqual([intent])
})

it('retains and replays explicit null baseline values for an unsubmitted part', async () => {
  const fetchMock = vi.fn().mockResolvedValue(success)
  vi.stubGlobal('fetch', fetchMock)
  const unsubmitted = {
    ...request,
    expectedSubmissionId: null,
    expectedRowVersion: null,
    expectedProductIds: [],
  }
  const intent = await preparePartCorrection(
    localStorage,
    owner,
    7,
    unsubmitted,
  )
  await retryPartCorrection(localStorage, owner, intent)
  expect(fetchMock.mock.calls[0][1].body).toBe(JSON.stringify(unsubmitted))
  expect(
    listPartCorrectionIntents(localStorage, { ...owner, userId: 'other' }),
  ).toEqual([])
})

it('fails closed on storage failure, tampering, or changed identity', async () => {
  const fetchMock = vi.fn().mockResolvedValue(success)
  vi.stubGlobal('fetch', fetchMock)
  const setItem = Storage.prototype.setItem
  const spy = vi
    .spyOn(Storage.prototype, 'setItem')
    .mockImplementation(function (this: Storage, key, value) {
      setItem.call(this, key, value)
      throw new Error('write uncertain')
    })
  await expect(
    preparePartCorrection(localStorage, owner, 7, request),
  ).rejects.toThrow('A record may exist')
  spy.mockRestore()
  const intent = listPartCorrectionIntents(localStorage, owner)[0]
  expect(
    listPartCorrectionIntents(localStorage, {
      ...owner,
      userDetails: 'New display name',
    }),
  ).toEqual([intent])
  await expect(
    retryPartCorrection(
      localStorage,
      { ...owner, userDetails: 'New display name' },
      intent,
    ),
  ).rejects.toThrow('identity')
  await expect(
    preparePartCorrection(
      localStorage,
      { ...owner, userId: 'other' },
      7,
      request,
    ),
  ).rejects.toThrow('already exists')
  await expect(
    retryPartCorrection(localStorage, owner, {
      ...intent,
      body: JSON.stringify({ ...request, reason: 'other' }),
    }),
  ).rejects.toThrow('does not match')
  localStorage.setItem(
    'qualitypilot.part-correction-intent.v1.' + operation,
    JSON.stringify({
      ...intent,
      body: JSON.stringify({ ...request, reason: 'tampered' }),
    }),
  )
  await expect(
    retryPartCorrection(localStorage, owner, intent),
  ).rejects.toThrow('does not match')
  expect(fetchMock).not.toHaveBeenCalled()
})

it('retains the record on server, network and malformed response errors', async () => {
  const fetchMock = vi
    .fn()
    .mockResolvedValueOnce({ ok: false, status: 409 })
    .mockRejectedValueOnce(new Error('offline'))
    .mockResolvedValueOnce({
      ok: true,
      json: async () => ({ partId: 8, operationId: operation }),
    })
    .mockResolvedValueOnce({
      ok: true,
      json: async () => {
        throw new Error('bad json')
      },
    })
  vi.stubGlobal('fetch', fetchMock)
  const intent = await preparePartCorrection(localStorage, owner, 7, request)
  await expect(
    retryPartCorrection(localStorage, owner, intent),
  ).rejects.toThrow('409')
  await expect(
    retryPartCorrection(localStorage, owner, intent),
  ).rejects.toThrow('uncertain')
  await expect(
    retryPartCorrection(localStorage, owner, intent),
  ).rejects.toThrow('Invalid correction response')
  await expect(
    retryPartCorrection(localStorage, owner, intent),
  ).rejects.toThrow('Invalid correction response')
  expect(fetchMock).toHaveBeenCalledTimes(4)
  expect(listPartCorrectionIntents(localStorage, owner)).toEqual([intent])
})

it('rejects invalid cancellation responses and preserves the saved request', async () => {
  const intent = await preparePartCorrection(localStorage, owner, 7, request)
  const fetchMock = vi
    .fn()
    .mockResolvedValueOnce({ ok: false, status: 409 })
    .mockResolvedValueOnce({
      ok: true,
      json: async () => ({
        partId: 7,
        operationId: operation,
        status: 'pending',
      }),
    })
    .mockResolvedValueOnce({
      ok: true,
      json: async () => ({
        partId: 8,
        operationId: operation,
        status: 'cancelled',
      }),
    })
    .mockResolvedValueOnce({
      ok: true,
      json: async () => ({
        partId: 7,
        operationId: operation,
        status: 'committed',
      }),
    })
  vi.stubGlobal('fetch', fetchMock)
  await expect(
    cancelPartCorrection(localStorage, owner, intent),
  ).rejects.toThrow('409')
  await expect(
    cancelPartCorrection(localStorage, owner, intent),
  ).rejects.toThrow('Invalid cancellation')
  await expect(
    cancelPartCorrection(localStorage, owner, intent),
  ).rejects.toThrow('Invalid cancellation')
  await expect(
    acknowledgePartCorrection(localStorage, owner, intent, 'cancelled'),
  ).rejects.toThrow('outcome changed')
  expect(listPartCorrectionIntents(localStorage, owner)).toEqual([intent])
})

it('does not acknowledge a changed record or a failed storage removal', async () => {
  const intent = await preparePartCorrection(localStorage, owner, 7, request)
  const key = 'qualitypilot.part-correction-intent.v1.' + operation
  vi.stubGlobal(
    'fetch',
    vi
      .fn()
      .mockImplementationOnce(async () => {
        localStorage.setItem(
          key,
          JSON.stringify({
            ...intent,
            body: JSON.stringify({ ...request, reason: 'Changed' }),
          }),
        )
        return {
          ok: true,
          json: async () => ({
            partId: 7,
            operationId: operation,
            status: 'cancelled',
          }),
        }
      })
      .mockResolvedValue({
        ok: true,
        json: async () => ({
          partId: 7,
          operationId: operation,
          status: 'cancelled',
        }),
      }),
  )
  await expect(
    acknowledgePartCorrection(localStorage, owner, intent, 'cancelled'),
  ).rejects.toThrow('does not match')
  expect(localStorage.getItem(key)).toContain('Changed')
  localStorage.setItem(key, JSON.stringify(intent))
  vi.spyOn(Storage.prototype, 'removeItem').mockImplementation(() => {})
  await expect(
    acknowledgePartCorrection(localStorage, owner, intent, 'cancelled'),
  ).rejects.toThrow('could not be removed')
  expect(listPartCorrectionIntents(localStorage, owner)).toEqual([intent])
})

it('rejects invalid baseline, acknowledgement, scope, oversized and corrupt records', async () => {
  await expect(
    preparePartCorrection(
      localStorage,
      { ...owner, userDetails: '' },
      7,
      request,
    ),
  ).rejects.toThrow('Invalid')
  const noAcknowledgement = structuredClone(request)
  Reflect.set(noAcknowledgement, 'acknowledgeUnreviewedDetails', false)
  await expect(
    preparePartCorrection(localStorage, owner, 7, noAcknowledgement),
  ).rejects.toThrow('Invalid')
  await expect(
    preparePartCorrection(localStorage, owner, 7, {
      ...request,
      expectedRowVersion: null,
    }),
  ).rejects.toThrow('Invalid')
  await expect(
    preparePartCorrection(localStorage, owner, 7, {
      ...request,
      expectedProductIds: [3, 3],
    }),
  ).rejects.toThrow('Invalid')
  await expect(
    preparePartCorrection(localStorage, owner, 7, { ...request, reason: ' ' }),
  ).rejects.toThrow('Invalid')
  await expect(
    preparePartCorrection(localStorage, owner, 7, {
      ...request,
      details: { ...request.details, description: 'x'.repeat(65536) },
    }),
  ).rejects.toThrow('size limit')
  localStorage.setItem('qualitypilot.part-correction-intent.v1.bad', '{')
  expect(() => listPartCorrectionIntents(localStorage, owner)).toThrow(
    'Invalid correction recovery record',
  )
  await expect(
    preparePartCorrection(localStorage, owner, 7, request),
  ).rejects.toThrow('Invalid correction recovery record')
})
