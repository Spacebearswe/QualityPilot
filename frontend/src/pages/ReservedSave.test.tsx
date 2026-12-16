import {
  act,
  fireEvent,
  render,
  screen,
  waitFor,
  within,
} from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { partsApi } from '../data/partsApi'
import { productsApi } from '../data/productsApi'
import { PartsPage } from './PartsPage'

vi.mock('../data/partsApi', () => ({
  partsApi: {
    listForProduct: vi.fn(),
    listAll: vi.fn(),
    createForProduct: vi.fn(),
    update: vi.fn(),
    approvalHistory: vi.fn(),
    workflowAudit: vi.fn(),
    documents: vi.fn(),
    uploadProductSheet: vi.fn(),
    uploadPicture: vi.fn(),
  },
}))
vi.mock('../data/productsApi', () => ({ productsApi: { get: vi.fn() } }))

const owner = { userId: 'owner', identityProvider: 'aad' }
const id = 'a52298eb-863f-4d33-9672-41efb13bd4fa'
const part = {
  id: 3,
  name: 'Seal',
  description: '',
  manufacturer: '',
  designation: '',
  applicationDate: '2025-03-15T10:30:00.000Z',
}
const response = (status: string, attachmentId: number | null = null) => ({
  ok: true,
  json: async () => ({
    partId: 3,
    reservationId: id,
    kind: 'Document',
    status,
    attachmentId,
  }),
})

beforeEach(() => {
  vi.resetAllMocks()
  localStorage.clear()
  vi.stubEnv('VITE_RESERVED_UPLOADS', 'true')
  vi.spyOn(crypto, 'randomUUID').mockReturnValue(id)
  vi.mocked(productsApi.get).mockResolvedValue({ ...part, id: 7 })
  vi.mocked(partsApi.listForProduct).mockResolvedValue([part])
  vi.mocked(partsApi.approvalHistory).mockResolvedValue([])
  vi.mocked(partsApi.workflowAudit).mockResolvedValue([])
  vi.mocked(partsApi.documents).mockResolvedValue([])
  vi.mocked(partsApi.update).mockResolvedValue(undefined)
})
afterEach(() => {
  vi.restoreAllMocks()
  vi.unstubAllEnvs()
  vi.unstubAllGlobals()
})

async function selectAndSave() {
  const user = userEvent.setup()
  render(<PartsPage productId={7} onBack={vi.fn()} uploadOwner={owner} />)
  await user.click(await screen.findByRole('button', { name: 'Edit Seal' }))
  await user.upload(
    screen.getByLabelText('Product sheet file'),
    new File(['hello'], 'sheet.txt', { type: 'text/plain' }),
  )
  await user.click(screen.getByRole('button', { name: 'Save' }))
  return user
}

it('saves metadata then reserves and completes the selected attachment', async () => {
  const fetchMock = vi
    .fn()
    .mockResolvedValueOnce(response('Pending'))
    .mockResolvedValueOnce(response('Completed', 12))
  vi.stubGlobal('fetch', fetchMock)
  await selectAndSave()
  await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(2))
  expect(partsApi.update).toHaveBeenCalledTimes(1)
  expect(partsApi.uploadProductSheet).not.toHaveBeenCalled()
  const [url, options] = fetchMock.mock.calls[1]
  expect(url).toBe(
    `/api/workflow/parts/3/upload-reservations/${id}/Document/complete`,
  )
  expect(JSON.parse(options.body)).toEqual({
    name: 'sheet.txt',
    notes: '',
    contentType: 'text/plain',
    originalBase64: 'aGVsbG8=',
  })
  expect(
    await screen.findByRole('region', { name: 'Upload recovery' }),
  ).toHaveTextContent(id)
  expect(
    localStorage.getItem(`qualitypilot.upload-intent.v1.${id}`),
  ).not.toBeNull()
})

it('creates the part once and reserves its picture', async () => {
  const user = userEvent.setup()
  const pictureId = 'b52298eb-863f-4d33-9672-41efb13bd4fa'
  vi.mocked(crypto.randomUUID).mockReturnValue(pictureId)
  vi.mocked(partsApi.listForProduct).mockResolvedValue([])
  vi.mocked(partsApi.listAll).mockResolvedValue([])
  vi.mocked(partsApi.createForProduct).mockImplementation(
    async (_productId, details) => ({ id: 4, ...details }),
  )
  const pictureResponse = (status: string, attachmentId: number | null) => ({
    ok: true,
    json: async () => ({
      partId: 4,
      reservationId: pictureId,
      kind: 'Picture',
      status,
      attachmentId,
    }),
  })
  const fetchMock = vi
    .fn()
    .mockResolvedValueOnce(pictureResponse('Pending', null))
    .mockResolvedValueOnce(pictureResponse('Completed', 21))
  vi.stubGlobal('fetch', fetchMock)
  render(<PartsPage productId={7} onBack={vi.fn()} uploadOwner={owner} />)
  await screen.findByText('No parts found.')
  await user.click(screen.getByRole('button', { name: 'Add part' }))
  await user.type(screen.getByRole('textbox', { name: 'Name' }), 'New part')
  await user.upload(
    screen.getByLabelText('Picture file'),
    new File(['image'], 'photo.png', { type: 'image/png' }),
  )
  await user.click(screen.getByRole('button', { name: 'Save' }))
  await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(2))
  expect(partsApi.createForProduct).toHaveBeenCalledTimes(1)
  expect(fetchMock.mock.calls[0][0]).toBe(
    `/api/workflow/parts/4/upload-reservations/${pictureId}/Picture`,
  )
  expect(JSON.parse(fetchMock.mock.calls[1][1].body).contentType).toBe(
    'image/png',
  )
  expect(partsApi.uploadPicture).not.toHaveBeenCalled()
})

it('does not reserve an attachment after an uncertain create', async () => {
  const user = userEvent.setup()
  vi.mocked(partsApi.listForProduct).mockResolvedValue([])
  vi.mocked(partsApi.listAll).mockResolvedValue([])
  vi.mocked(partsApi.createForProduct).mockRejectedValue(
    new Error('response lost'),
  )
  const fetchMock = vi.fn()
  vi.stubGlobal('fetch', fetchMock)
  render(<PartsPage productId={7} onBack={vi.fn()} uploadOwner={owner} />)
  await screen.findByText('No parts found.')
  await user.click(screen.getByRole('button', { name: 'Add part' }))
  await user.type(screen.getByRole('textbox', { name: 'Name' }), 'New part')
  await user.upload(
    screen.getByLabelText('Picture file'),
    new File(['image'], 'photo.png', { type: 'image/png' }),
  )
  await user.click(screen.getByRole('button', { name: 'Save' }))
  expect(
    await screen.findByText(/Part creation outcome is uncertain/),
  ).toBeInTheDocument()
  expect(screen.getByText('photo.png')).toBeInTheDocument()
  expect(fetchMock).not.toHaveBeenCalled()
  expect(localStorage.length).toBe(0)
  await user.click(screen.getByRole('button', { name: 'Save' }))
  expect(partsApi.createForProduct).toHaveBeenCalledTimes(1)
})

it('does not create or upload twice when the form is submitted twice immediately', async () => {
  const user = userEvent.setup()
  vi.mocked(partsApi.listForProduct).mockResolvedValue([])
  vi.mocked(partsApi.listAll).mockResolvedValue([])
  let finishCreate!: (value: typeof part) => void
  vi.mocked(partsApi.createForProduct).mockReturnValue(
    new Promise((resolve) => {
      finishCreate = resolve
    }),
  )
  const fetchMock = vi
    .fn()
    .mockResolvedValueOnce(response('Pending'))
    .mockResolvedValueOnce(response('Completed', 12))
  vi.stubGlobal('fetch', fetchMock)
  render(<PartsPage productId={7} onBack={vi.fn()} uploadOwner={owner} />)
  await screen.findByText('No parts found.')
  await user.click(screen.getByRole('button', { name: 'Add part' }))
  await user.type(screen.getByRole('textbox', { name: 'Name' }), 'Seal')
  await user.upload(
    screen.getByLabelText('Product sheet file'),
    new File(['hello'], 'sheet.txt', { type: 'text/plain' }),
  )
  const form = screen.getByRole('button', { name: 'Save' }).closest('form')
  if (!form) throw new Error('Part editor form was not found.')
  act(() => {
    fireEvent.submit(form)
    fireEvent.submit(form)
  })
  expect(partsApi.createForProduct).toHaveBeenCalledTimes(1)
  await act(async () => finishCreate(part))
  await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(2))
  expect(partsApi.createForProduct).toHaveBeenCalledTimes(1)
  expect(fetchMock.mock.calls.map((call) => call[1].method)).toEqual([
    'PUT',
    'POST',
  ])
  expect(crypto.randomUUID).toHaveBeenCalledTimes(1)
})

it('retains the first successful upload when the second reservation fails', async () => {
  const user = userEvent.setup()
  const pictureId = 'b52298eb-863f-4d33-9672-41efb13bd4fa'
  vi.mocked(crypto.randomUUID)
    .mockReturnValueOnce(id)
    .mockReturnValueOnce(pictureId)
  const fetchMock = vi
    .fn()
    .mockResolvedValueOnce(response('Pending'))
    .mockResolvedValueOnce(response('Completed', 12))
    .mockRejectedValueOnce(new Error('picture reservation lost'))
  vi.stubGlobal('fetch', fetchMock)
  render(<PartsPage productId={7} onBack={vi.fn()} uploadOwner={owner} />)
  await user.click(await screen.findByRole('button', { name: 'Edit Seal' }))
  await user.upload(
    screen.getByLabelText('Product sheet file'),
    new File(['hello'], 'sheet.txt', { type: 'text/plain' }),
  )
  await user.upload(
    screen.getByLabelText('Picture file'),
    new File(['image'], 'photo.png', { type: 'image/png' }),
  )
  await user.click(screen.getByRole('button', { name: 'Save' }))
  expect(
    await screen.findByText(/picture reservation lost/),
  ).toBeInTheDocument()
  expect(fetchMock).toHaveBeenCalledTimes(3)
  expect(screen.queryByText('sheet.txt')).not.toBeInTheDocument()
  expect(screen.queryByText('photo.png')).not.toBeInTheDocument()
  const panel = await screen.findByRole('region', { name: 'Upload recovery' })
  expect(panel).toHaveTextContent(id)
  expect(panel).toHaveTextContent(pictureId)
  expect(partsApi.uploadPicture).not.toHaveBeenCalled()
})

it('keeps only the second file selected if its recovery storage fails after the first completes', async () => {
  const user = userEvent.setup()
  const pictureId = 'b52298eb-863f-4d33-9672-41efb13bd4fa'
  vi.mocked(crypto.randomUUID)
    .mockReturnValueOnce(id)
    .mockReturnValueOnce(pictureId)
  const originalSetItem = Storage.prototype.setItem
  vi.spyOn(Storage.prototype, 'setItem').mockImplementation(function (
    this: Storage,
    key,
    value,
  ) {
    if (key === `qualitypilot.upload-intent.v1.${pictureId}`)
      throw new Error('Storage full')
    originalSetItem.call(this, key, value)
  })
  const fetchMock = vi
    .fn()
    .mockResolvedValueOnce(response('Pending'))
    .mockResolvedValueOnce(response('Completed', 12))
  vi.stubGlobal('fetch', fetchMock)
  render(<PartsPage productId={7} onBack={vi.fn()} uploadOwner={owner} />)
  await user.click(await screen.findByRole('button', { name: 'Edit Seal' }))
  await user.upload(
    screen.getByLabelText('Product sheet file'),
    new File(['hello'], 'sheet.txt', { type: 'text/plain' }),
  )
  await user.upload(
    screen.getByLabelText('Picture file'),
    new File(['image'], 'photo.png', { type: 'image/png' }),
  )
  await user.click(screen.getByRole('button', { name: 'Save' }))
  expect(
    await screen.findByText(/picture upload did not start: Storage full/),
  ).toBeInTheDocument()
  expect(screen.queryByText('sheet.txt')).not.toBeInTheDocument()
  expect(screen.getByText('photo.png')).toBeInTheDocument()
  expect(fetchMock).toHaveBeenCalledTimes(2)
  expect(
    localStorage.getItem(`qualitypilot.upload-intent.v1.${id}`),
  ).not.toBeNull()
  expect(
    localStorage.getItem(`qualitypilot.upload-intent.v1.${pictureId}`),
  ).toBeNull()
})

it('keeps an uncertain result and prevents another upload until reviewed', async () => {
  const fetchMock = vi
    .fn()
    .mockResolvedValueOnce(response('Pending'))
    .mockRejectedValueOnce(new Error('response lost'))
    .mockResolvedValueOnce(response('Completed', 12))
    .mockResolvedValueOnce(response('Completed', 12))
  vi.stubGlobal('fetch', fetchMock)
  const user = await selectAndSave()
  expect(await screen.findByText(/response lost/)).toHaveTextContent(
    'upload may have completed',
  )
  expect(screen.queryByText('sheet.txt')).not.toBeInTheDocument()
  await user.upload(
    screen.getByLabelText('Product sheet file'),
    new File(['hello'], 'sheet.txt', { type: 'text/plain' }),
  )
  await user.click(screen.getByRole('button', { name: 'Save' }))
  expect(
    await screen.findByText(/Review the existing upload recovery records/),
  ).toBeInTheDocument()
  expect(partsApi.update).toHaveBeenCalledTimes(1)
  expect(fetchMock).toHaveBeenCalledTimes(2)
  await user.click(screen.getByRole('button', { name: `Check status ${id}` }))
  await user.click(
    await screen.findByRole('button', { name: `Acknowledge upload ${id}` }),
  )
  const dialog = screen.getByRole('dialog')
  expect(
    within(dialog).getByText(/uploading it again creates a duplicate/),
  ).toBeInTheDocument()
  await user.click(
    within(dialog).getByRole('button', { name: 'Confirm acknowledgement' }),
  )
  await waitFor(() =>
    expect(
      localStorage.getItem(`qualitypilot.upload-intent.v1.${id}`),
    ).toBeNull(),
  )
  expect(screen.queryByText('sheet.txt')).not.toBeInTheDocument()
})

it('preserves a lost reservation attempt and does not send the file', async () => {
  const fetchMock = vi
    .fn()
    .mockRejectedValueOnce(new Error('reservation response lost'))
  vi.stubGlobal('fetch', fetchMock)
  await selectAndSave()
  expect(
    await screen.findByText(/reservation response lost/),
  ).toBeInTheDocument()
  expect(fetchMock).toHaveBeenCalledTimes(1)
  expect(fetchMock.mock.calls[0][1].method).toBe('PUT')
  expect(
    await screen.findByRole('region', { name: 'Upload recovery' }),
  ).toHaveTextContent(id)
  expect(partsApi.uploadProductSheet).not.toHaveBeenCalled()
})

it('retains a conflicted reservation through missing status and failed cancellation until confirmed and acknowledged', async () => {
  const fetchMock = vi
    .fn()
    .mockResolvedValueOnce({ ok: false, status: 409 })
    .mockResolvedValueOnce({ ok: false, status: 404 })
    .mockResolvedValueOnce({ ok: false, status: 503 })
    .mockResolvedValueOnce(response('Cancelled'))
    .mockResolvedValueOnce({ ok: false, status: 503 })
    .mockResolvedValueOnce(response('Cancelled'))
  vi.stubGlobal('fetch', fetchMock)
  const user = await selectAndSave()
  expect(
    await screen.findByText(/Reservation conflict \(409\)/),
  ).toHaveTextContent('may conflict for another reason')
  const key = `qualitypilot.upload-intent.v1.${id}`
  expect(localStorage.getItem(key)).not.toBeNull()
  expect(fetchMock).toHaveBeenCalledTimes(1)
  expect(screen.queryByText('sheet.txt')).not.toBeInTheDocument()
  await user.upload(
    screen.getByLabelText('Product sheet file'),
    new File(['hello'], 'sheet.txt', { type: 'text/plain' }),
  )
  await user.click(screen.getByRole('button', { name: 'Save' }))
  expect(
    await screen.findByText(/Review the existing upload recovery records/),
  ).toBeInTheDocument()
  expect(fetchMock).toHaveBeenCalledTimes(1)
  await user.click(screen.getByRole('button', { name: `Check status ${id}` }))
  expect(
    await screen.findByText(/Reservation not found \(404\)/),
  ).toHaveTextContent('does not prove a delayed request has stopped')
  expect(localStorage.getItem(key)).not.toBeNull()
  await user.click(screen.getByRole('button', { name: `Cancel upload ${id}` }))
  await user.click(
    within(screen.getByRole('dialog')).getByRole('button', {
      name: 'Confirm cancellation',
    }),
  )
  expect(
    await screen.findByText(/Upload request failed \(503\)/),
  ).toBeInTheDocument()
  expect(localStorage.getItem(key)).not.toBeNull()
  expect(
    screen.queryByRole('button', { name: `Acknowledge upload ${id}` }),
  ).not.toBeInTheDocument()
  await user.click(
    await screen.findByRole('button', { name: `Cancel upload ${id}` }),
  )
  await user.click(
    within(screen.getByRole('dialog')).getByRole('button', {
      name: 'Confirm cancellation',
    }),
  )
  await user.click(
    await screen.findByRole('button', { name: `Acknowledge upload ${id}` }),
  )
  await user.click(
    within(screen.getByRole('dialog')).getByRole('button', {
      name: 'Confirm acknowledgement',
    }),
  )
  expect(
    await screen.findByText(/Upload request failed \(503\)/),
  ).toBeInTheDocument()
  expect(localStorage.getItem(key)).not.toBeNull()
  await user.click(
    await screen.findByRole('button', { name: `Acknowledge upload ${id}` }),
  )
  await user.click(
    within(screen.getByRole('dialog')).getByRole('button', {
      name: 'Confirm acknowledgement',
    }),
  )
  await waitFor(() => expect(localStorage.getItem(key)).toBeNull())
  expect(screen.queryByText('sheet.txt')).not.toBeInTheDocument()
  expect(fetchMock.mock.calls.map((call) => call[1].method)).toEqual([
    'PUT',
    'GET',
    'DELETE',
    'DELETE',
    'GET',
    'GET',
  ])
  expect(partsApi.update).toHaveBeenCalledTimes(1)
})

it('does not send an upload when intent storage fails', async () => {
  const fetchMock = vi.fn()
  vi.stubGlobal('fetch', fetchMock)
  vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
    throw new Error('Storage full')
  })
  await selectAndSave()
  expect(await screen.findByText(/Storage full/)).toHaveTextContent(
    'upload did not start',
  )
  expect(screen.getByText('sheet.txt')).toBeInTheDocument()
  expect(fetchMock).not.toHaveBeenCalled()
  expect(partsApi.uploadProductSheet).not.toHaveBeenCalled()
})

it('keeps a file selected when reading it fails before reservation', async () => {
  const fetchMock = vi.fn()
  vi.stubGlobal('fetch', fetchMock)
  vi.spyOn(FileReader.prototype, 'readAsDataURL').mockImplementation(function (
    this: FileReader,
  ) {
    this.dispatchEvent(new ProgressEvent('error'))
  })
  await selectAndSave()
  expect(
    await screen.findByText(/Could not read the selected file/),
  ).toHaveTextContent('upload did not start')
  expect(screen.getByText('sheet.txt')).toBeInTheDocument()
  expect(fetchMock).not.toHaveBeenCalled()
  expect(localStorage.getItem(`qualitypilot.upload-intent.v1.${id}`)).toBeNull()
})

it('retains the selection when a recovery record is written but cannot be verified', async () => {
  const fetchMock = vi.fn()
  vi.stubGlobal('fetch', fetchMock)
  const originalGetItem = Storage.prototype.getItem
  let writes = 0
  const originalSetItem = Storage.prototype.setItem
  vi.spyOn(Storage.prototype, 'setItem').mockImplementation(function (
    this: Storage,
    key,
    value,
  ) {
    originalSetItem.call(this, key, value)
    writes++
  })
  vi.spyOn(Storage.prototype, 'getItem').mockImplementation(function (
    this: Storage,
    key,
  ) {
    if (writes && key === `qualitypilot.upload-intent.v1.${id}`)
      throw new Error('Storage unavailable')
    return originalGetItem.call(this, key)
  })
  await selectAndSave()
  expect(
    await screen.findByText(/upload did not start: Storage unavailable/),
  ).toHaveTextContent('Check upload recovery for any record before retrying')
  expect(screen.getByText('sheet.txt')).toBeInTheDocument()
  expect(fetchMock).not.toHaveBeenCalled()
  expect(
    originalGetItem.call(localStorage, `qualitypilot.upload-intent.v1.${id}`),
  ).not.toBeNull()
})

it('keeps the unattempted picture selected if the first upload is uncertain', async () => {
  const user = userEvent.setup()
  const fetchMock = vi
    .fn()
    .mockRejectedValueOnce(new Error('reservation response lost'))
  vi.stubGlobal('fetch', fetchMock)
  render(<PartsPage productId={7} onBack={vi.fn()} uploadOwner={owner} />)
  await user.click(await screen.findByRole('button', { name: 'Edit Seal' }))
  await user.upload(
    screen.getByLabelText('Product sheet file'),
    new File(['hello'], 'sheet.txt', { type: 'text/plain' }),
  )
  await user.upload(
    screen.getByLabelText('Picture file'),
    new File(['image'], 'photo.png', { type: 'image/png' }),
  )
  await user.click(screen.getByRole('button', { name: 'Save' }))
  expect(
    await screen.findByText(/reservation response lost/),
  ).toHaveTextContent(
    'The selected picture was not attempted and remains selected.',
  )
  expect(screen.queryByText('sheet.txt')).not.toBeInTheDocument()
  expect(screen.getByText('photo.png')).toBeInTheDocument()
  expect(fetchMock).toHaveBeenCalledTimes(1)
})

it('does not save or fall back to legacy upload without a complete identity', async () => {
  const user = userEvent.setup()
  render(<PartsPage productId={7} onBack={vi.fn()} uploadOwner={null} />)
  await user.click(await screen.findByRole('button', { name: 'Edit Seal' }))
  await user.upload(
    screen.getByLabelText('Product sheet file'),
    new File(['hello'], 'sheet.txt', { type: 'text/plain' }),
  )
  await user.click(screen.getByRole('button', { name: 'Save' }))
  expect(
    await screen.findByText(/complete signed-in identity is required/),
  ).toBeInTheDocument()
  expect(partsApi.update).not.toHaveBeenCalled()
  expect(partsApi.uploadProductSheet).not.toHaveBeenCalled()
})

it('blocks another reserved upload after explicitly restoring a discovered record', async () => {
  const user = userEvent.setup()
  const fetchMock = vi.fn().mockResolvedValue({
    ok: true,
    json: async () => ({
      items: [
        {
          partId: 3,
          reservationId: id,
          kind: 'Document',
          status: 'Pending',
          attachmentId: null,
        },
      ],
      nextOffset: null,
    }),
  })
  vi.stubGlobal('fetch', fetchMock)
  render(<PartsPage productId={7} onBack={vi.fn()} uploadOwner={owner} />)
  await user.selectOptions(
    await screen.findByLabelText('Part from this product'),
    '3',
  )
  await user.click(screen.getByRole('button', { name: 'Find reservations' }))
  await user.click(
    await screen.findByRole('button', {
      name: `Restore recovery record ${id}`,
    }),
  )
  await user.click(screen.getByRole('button', { name: 'Edit Seal' }))
  await user.upload(
    screen.getByLabelText('Product sheet file'),
    new File(['hello'], 'sheet.txt', { type: 'text/plain' }),
  )
  await user.click(screen.getByRole('button', { name: 'Save' }))
  expect(
    await screen.findByText(/Review the existing upload recovery records/),
  ).toBeInTheDocument()
  expect(partsApi.update).not.toHaveBeenCalled()
  expect(fetchMock).toHaveBeenCalledTimes(1)
})
