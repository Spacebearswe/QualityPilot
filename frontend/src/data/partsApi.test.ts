import { afterEach, expect, it, vi } from 'vitest'
import { partsApi } from './partsApi'

afterEach(() => vi.unstubAllGlobals())

it('lists and creates parts under the product', async () => {
  const fetchMock = vi
    .fn()
    .mockResolvedValue({ ok: true, status: 200, json: async () => [] })
  vi.stubGlobal('fetch', fetchMock)
  await partsApi.listForProduct(7)
  await partsApi.createForProduct(7, {
    name: 'Seal',
    description: '',
    manufacturer: '',
    designation: '',
    applicationDate: '2025-01-01T00:00:00.000Z',
  })
  expect(fetchMock.mock.calls[0][0]).toBe('/api/products/7/parts')
  expect(fetchMock.mock.calls[1][0]).toBe('/api/products/7/parts')
  expect(fetchMock.mock.calls[1][1].method).toBe('POST')
})

it('uses the part document listing and original and thumbnail routes', async () => {
  const fetchMock = vi
    .fn()
    .mockResolvedValue({ ok: true, status: 200, json: async () => [] })
  vi.stubGlobal('fetch', fetchMock)
  await expect(partsApi.documents(3)).resolves.toEqual([])
  expect(fetchMock.mock.calls[0][0]).toBe('/api/product-parts/3/documents')
  expect(partsApi.documentThumbnailUrl(9)).toBe('/api/documents/9/thumbnail')
  expect(partsApi.documentContentUrl(9)).toBe('/api/documents/9/content')
})

it('uploads a multipart document associated with a part', async () => {
  const fetchMock = vi.fn().mockResolvedValue({ ok: true, status: 201 })
  vi.stubGlobal('fetch', fetchMock)
  const file = new File(['data'], 'sheet.txt', { type: 'text/plain' })
  await partsApi.uploadProductSheet(3, file)
  const [url, options] = fetchMock.mock.calls[0]
  expect(url).toBe('/api/documents/upload-multipart')
  expect(options.method).toBe('POST')
  expect(options.headers).toBeUndefined()
  expect(options.body.get('PartId')).toBe('3')
  expect(options.body.get('Name')).toBe('sheet.txt')
  expect(options.body.get('File')).toBe(file)
})

it('uploads a multipart picture associated with a part', async () => {
  const fetchMock = vi.fn().mockResolvedValue({ ok: true, status: 201 })
  vi.stubGlobal('fetch', fetchMock)
  const file = new File(['image'], 'photo.png', { type: 'image/png' })
  await partsApi.uploadPicture(9, file)
  const [url, options] = fetchMock.mock.calls[0]
  expect(url).toBe('/api/pictures/upload-multipart')
  expect(options.method).toBe('POST')
  expect(options.headers).toBeUndefined()
  expect(options.body.get('PartId')).toBe('9')
  expect(options.body.get('Name')).toBe('photo.png')
  expect(options.body.get('File')).toBe(file)
})

it('updates and removes parts by id', async () => {
  const fetchMock = vi.fn().mockResolvedValue({ ok: true, status: 204 })
  vi.stubGlobal('fetch', fetchMock)
  await partsApi.update(3, {
    name: 'Seal',
    description: '',
    manufacturer: '',
    designation: '',
    applicationDate: '2025-01-01T00:00:00.000Z',
  })
  await partsApi.remove(3)
  expect(fetchMock.mock.calls[0][0]).toBe('/api/product-parts/3')
  expect(fetchMock.mock.calls[0][1].method).toBe('PUT')
  expect(fetchMock.mock.calls[1][1].method).toBe('DELETE')
})

it('loads the workflow audit for a part', async () => {
  const entries = [{ eventId: 'event-1', eventType: 'Correction' }]
  const fetchMock = vi.fn().mockResolvedValue({
    ok: true,
    status: 200,
    json: async () => entries,
  })
  vi.stubGlobal('fetch', fetchMock)

  await expect(partsApi.workflowAudit(3)).resolves.toEqual(entries)
  expect(fetchMock).toHaveBeenCalledWith('/api/workflow/parts/3/audit', {
    headers: { 'Content-Type': 'application/json' },
  })
})

it('uses the workflow endpoints for the saved part', async () => {
  const submission = {
    submissionId: 'submission-1',
    partId: 3,
    isCurrent: true,
    rowVersion: 'AQ==',
    isPartLocked: false,
    isUsable: false,
    steps: [],
  }
  const fetchMock = vi
    .fn()
    .mockResolvedValueOnce({
      ok: true,
      status: 200,
      json: async () => ({ partId: 3, submission: null }),
    })
    .mockResolvedValueOnce({
      ok: true,
      status: 200,
      json: async () => ({ partId: 3, contentToken: 'v1:TOKEN' }),
    })
    .mockResolvedValueOnce({
      ok: true,
      status: 201,
      json: async () => submission,
    })
  vi.stubGlobal('fetch', fetchMock)

  await expect(partsApi.currentSubmission(3)).resolves.toEqual({
    partId: 3,
    submission: null,
  })
  await expect(partsApi.contentToken(3)).resolves.toEqual({
    partId: 3,
    contentToken: 'v1:TOKEN',
  })
  const requestId = 'c52298eb-863f-4d33-9672-41efb13bd4fa'
  await expect(
    partsApi.submitForApproval(3, requestId, 'v1:TOKEN'),
  ).resolves.toEqual(submission)
  expect(fetchMock).toHaveBeenNthCalledWith(
    1,
    '/api/workflow/parts/3/submission',
    { headers: { 'Content-Type': 'application/json' } },
  )
  expect(fetchMock).toHaveBeenNthCalledWith(
    2,
    '/api/workflow/parts/3/content-token',
    {
      headers: { 'Content-Type': 'application/json' },
    },
  )
  expect(fetchMock).toHaveBeenNthCalledWith(3, '/api/workflow/parts/3/submit', {
    headers: { 'Content-Type': 'application/json' },
    method: 'POST',
    body: JSON.stringify({
      reason: null,
      requestId,
      expectedContentToken: 'v1:TOKEN',
    }),
  })
})

it('sends a versioned approval decision with its reason', async () => {
  const result = { changed: true, submission: { submissionId: 'abc' } }
  const fetchMock = vi
    .fn()
    .mockResolvedValue({ ok: true, status: 200, json: async () => result })
  vi.stubGlobal('fetch', fetchMock)
  await expect(
    partsApi.decideApproval(
      'abc',
      'row-version',
      'applied',
      'Stop',
      'Needs work',
    ),
  ).resolves.toEqual(result)
  expect(fetchMock).toHaveBeenCalledWith(
    '/api/workflow/submissions/abc/decide',
    {
      headers: { 'Content-Type': 'application/json' },
      method: 'POST',
      body: JSON.stringify({
        rowVersion: 'row-version',
        stepKey: 'applied',
        status: 'Stop',
        reason: 'Needs work',
      }),
    },
  )
})

it('throws the server message on failure', async () => {
  vi.stubGlobal(
    'fetch',
    vi.fn().mockResolvedValue({
      ok: false,
      status: 404,
      json: async () => ({ message: 'Not found' }),
    }),
  )
  await expect(partsApi.listForProduct(1)).rejects.toThrow('Not found')
})
