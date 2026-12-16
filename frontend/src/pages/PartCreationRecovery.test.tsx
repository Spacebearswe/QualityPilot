import { render, screen, waitFor, within } from '@testing-library/react'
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
    uploadPicture: vi.fn(),
    uploadProductSheet: vi.fn(),
  },
}))
vi.mock('../data/productsApi', () => ({ productsApi: { get: vi.fn() } }))

const owner = { userId: 'owner', identityProvider: 'aad' }
const requestId = 'a52298eb-863f-4d33-9672-41efb13bd4fa'
const details = {
  name: 'Valve',
  description: '',
  manufacturer: '',
  designation: '',
  applicationDate: '2025-03-15T10:30:00.000Z',
}
const result = (status: 'Completed' | 'Cancelled') => ({
  ok: true,
  json: async () => ({
    productId: 7,
    requestId,
    status,
    part: status === 'Completed' ? { id: 8, ...details } : null,
  }),
})
const key = `qualitypilot.part-creation-intent.v1.${requestId}`

beforeEach(() => {
  vi.resetAllMocks()
  localStorage.clear()
  vi.stubEnv('VITE_PART_CREATION_RECOVERY', 'true')
  vi.stubEnv('VITE_RESERVED_UPLOADS', 'false')
  vi.spyOn(crypto, 'randomUUID').mockReturnValue(requestId)
  vi.spyOn(window, 'confirm').mockReturnValue(true)
  vi.mocked(productsApi.get).mockResolvedValue({ id: 7, ...details })
  vi.mocked(partsApi.listForProduct).mockResolvedValue([])
  vi.mocked(partsApi.listAll).mockResolvedValue([])
  vi.mocked(partsApi.approvalHistory).mockResolvedValue([])
  vi.mocked(partsApi.workflowAudit).mockResolvedValue([])
  vi.mocked(partsApi.documents).mockResolvedValue([])
})
afterEach(() => {
  vi.restoreAllMocks()
  vi.unstubAllEnvs()
  vi.unstubAllGlobals()
})

async function openForm() {
  const user = userEvent.setup()
  await screen.findByText('No parts found.')
  await user.click(screen.getByRole('button', { name: 'Add part' }))
  await user.type(screen.getByRole('textbox', { name: 'Name' }), 'Seal')
  return user
}

it('persists before creation, retains selected files and never uploads against a historical result', async () => {
  const fetchMock = vi.fn().mockImplementation(async () => {
    expect(localStorage.getItem(key)).not.toBeNull()
    return result('Completed')
  })
  vi.stubGlobal('fetch', fetchMock)
  render(<PartsPage productId={7} onBack={vi.fn()} uploadOwner={owner} />)
  const user = await openForm()
  await user.upload(
    screen.getByLabelText('Picture file'),
    new File(['image'], 'photo.png', { type: 'image/png' }),
  )
  await user.click(screen.getByRole('button', { name: 'Save' }))
  expect(
    await screen.findByText(/Creation completed as part 8/),
  ).toBeInTheDocument()
  expect(screen.getByText('photo.png')).toBeInTheDocument()
  expect(partsApi.createForProduct).not.toHaveBeenCalled()
  expect(partsApi.uploadPicture).not.toHaveBeenCalled()
  expect(fetchMock).toHaveBeenCalledTimes(1)
  await user.click(screen.getByRole('button', { name: 'Save' }))
  expect(
    await screen.findByText(/existing creation recovery record/),
  ).toBeInTheDocument()
  expect(fetchMock).toHaveBeenCalledTimes(1)
  const panel = screen.getByRole('region', { name: 'Part creation recovery' })
  await user.click(
    within(panel).getByRole('button', { name: `Check creation ${requestId}` }),
  )
  await within(panel).findByText(/Completed as part 8/)
  await user.click(
    within(panel).getByRole('button', {
      name: `Acknowledge creation ${requestId}`,
    }),
  )
  await waitFor(() => expect(localStorage.getItem(key)).toBeNull())
  expect(
    screen.queryByRole('heading', { name: 'Create part' }),
  ).not.toBeInTheDocument()
  expect(partsApi.uploadPicture).not.toHaveBeenCalled()
})

it('recovers after reload, explicitly retries the same request, and rechecks before acknowledgement', async () => {
  const fetchMock = vi
    .fn()
    .mockRejectedValueOnce(new Error('response lost'))
    .mockResolvedValueOnce(result('Completed'))
    .mockResolvedValueOnce(result('Completed'))
  vi.stubGlobal('fetch', fetchMock)
  const page = render(
    <PartsPage productId={7} onBack={vi.fn()} uploadOwner={owner} />,
  )
  const user = await openForm()
  await user.click(screen.getByRole('button', { name: 'Save' }))
  expect(
    await screen.findByText(/Part creation outcome is uncertain/),
  ).toBeInTheDocument()
  const original = fetchMock.mock.calls[0]
  page.unmount()
  render(<PartsPage productId={7} onBack={vi.fn()} uploadOwner={owner} />)
  const panel = await screen.findByRole('region', {
    name: 'Part creation recovery',
  })
  expect(
    await within(panel).findByText(new RegExp(requestId)),
  ).toBeInTheDocument()
  await user.click(
    within(panel).getByRole('button', { name: `Retry creation ${requestId}` }),
  )
  expect(
    await within(panel).findByText(/Completed as part 8/),
  ).toBeInTheDocument()
  expect(fetchMock.mock.calls[1]).toEqual(original)
  await user.click(
    within(panel).getByRole('button', {
      name: `Acknowledge creation ${requestId}`,
    }),
  )
  await waitFor(() => expect(localStorage.getItem(key)).toBeNull())
  expect(fetchMock).toHaveBeenCalledTimes(3)
  expect(fetchMock.mock.calls[2][1].method).toBe('GET')
})

it('keeps an uncertain record after 404 and permits explicit cancellation and acknowledgement', async () => {
  localStorage.setItem(
    key,
    JSON.stringify({ version: 1, requestId, productId: 7, owner, details }),
  )
  const fetchMock = vi
    .fn()
    .mockResolvedValueOnce({ ok: false, status: 404 })
    .mockResolvedValueOnce(result('Cancelled'))
    .mockResolvedValueOnce(result('Cancelled'))
  vi.stubGlobal('fetch', fetchMock)
  const user = userEvent.setup()
  render(<PartsPage productId={7} onBack={vi.fn()} uploadOwner={owner} />)
  const panel = screen.getByRole('region', { name: 'Part creation recovery' })
  await user.click(
    await within(panel).findByRole('button', {
      name: `Check creation ${requestId}`,
    }),
  )
  expect(
    await within(panel).findByText(/delayed request may still arrive/),
  ).toBeInTheDocument()
  expect(localStorage.getItem(key)).not.toBeNull()
  await user.click(
    within(panel).getByRole('button', { name: `Cancel creation ${requestId}` }),
  )
  expect(
    await within(panel).findByText(/this request ID is fenced/),
  ).toBeInTheDocument()
  expect(fetchMock.mock.calls[1][1].method).toBe('POST')
  await user.click(
    within(panel).getByRole('button', {
      name: `Acknowledge creation ${requestId}`,
    }),
  )
  await waitFor(() => expect(localStorage.getItem(key)).toBeNull())
})

it('fails closed without identity or when storage cannot be written', async () => {
  const fetchMock = vi.fn()
  vi.stubGlobal('fetch', fetchMock)
  const page = render(
    <PartsPage productId={7} onBack={vi.fn()} uploadOwner={null} />,
  )
  const user = await openForm()
  await user.click(screen.getByRole('button', { name: 'Save' }))
  expect(
    await screen.findByText(
      'A complete signed-in identity is required for creation recovery.',
    ),
  ).toBeInTheDocument()
  expect(fetchMock).not.toHaveBeenCalled()
  page.unmount()
  vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
    throw new Error('denied')
  })
  render(<PartsPage productId={7} onBack={vi.fn()} uploadOwner={owner} />)
  const next = await openForm()
  await next.click(screen.getByRole('button', { name: 'Save' }))
  expect(await screen.findByText(/A record may exist/)).toBeInTheDocument()
  expect(fetchMock).not.toHaveBeenCalled()
  expect(partsApi.createForProduct).not.toHaveBeenCalled()
})

it('shows only the current owner records after identity changes', async () => {
  localStorage.setItem(
    key,
    JSON.stringify({ version: 1, requestId, productId: 7, owner, details }),
  )
  const page = render(
    <PartsPage productId={7} onBack={vi.fn()} uploadOwner={owner} />,
  )
  const panel = screen.getByRole('region', { name: 'Part creation recovery' })
  expect(
    await within(panel).findByText(new RegExp(requestId)),
  ).toBeInTheDocument()
  page.rerender(
    <PartsPage
      productId={7}
      onBack={vi.fn()}
      uploadOwner={{ ...owner, userId: 'other' }}
    />,
  )
  expect(
    within(
      screen.getByRole('region', { name: 'Part creation recovery' }),
    ).queryByText(new RegExp(requestId)),
  ).not.toBeInTheDocument()
})
