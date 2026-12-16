import {
  fireEvent,
  render,
  screen,
  waitFor,
  within,
} from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { partsApi } from '../data/partsApi'
import { productsApi } from '../data/productsApi'
import type { Part } from '../types/part'
import { PartsPage } from './PartsPage'

vi.mock('../data/partsApi', () => ({
  partsApi: {
    listAll: vi.fn(),
    approvalHistory: vi.fn(),
    workflowAudit: vi.fn(),
    currentSubmission: vi.fn(),
    pictures: vi.fn(),
    documents: vi.fn(),
    submitForApproval: vi.fn(),
    decideApproval: vi.fn(),
    uploadProductSheet: vi.fn(),
    uploadPicture: vi.fn(),
    link: vi.fn(),
    listForProduct: vi.fn(),
    createForProduct: vi.fn(),
    update: vi.fn(),
    remove: vi.fn(),
    productsOf: vi.fn(),
    unlink: vi.fn(),
  },
}))
vi.mock('../data/productsApi', () => ({
  productsApi: { get: vi.fn() },
}))

const part: Part = {
  id: 3,
  name: 'Seal',
  description: 'Rubber seal',
  manufacturer: 'Acme',
  designation: 'S1',
  applicationDate: '2025-03-15T10:30:00.000Z',
}

beforeEach(() => {
  vi.resetAllMocks()
  vi.mocked(productsApi.get).mockResolvedValue({
    ...part,
    id: 7,
    name: 'Valve',
  })
  vi.mocked(partsApi.listForProduct).mockResolvedValue([part])
  vi.mocked(partsApi.listAll).mockResolvedValue([part])
  vi.mocked(partsApi.approvalHistory).mockResolvedValue([])
  vi.mocked(partsApi.workflowAudit).mockResolvedValue([])
  vi.mocked(partsApi.pictures).mockResolvedValue([])
  vi.mocked(partsApi.documents).mockResolvedValue([])
  vi.mocked(partsApi.currentSubmission).mockImplementation(async (partId) => ({
    partId,
    submission: null,
  }))
  vi.mocked(partsApi.productsOf).mockResolvedValue([{ ...part, id: 7 }])
})

describe('PartsPage', () => {
  it('shows the Parts header, the product and its parts', async () => {
    render(<PartsPage productId={7} onBack={vi.fn()} />)
    expect(
      screen.getByRole('heading', { level: 1, name: 'Parts' }),
    ).toBeInTheDocument()
    expect(
      await screen.findByRole('cell', { name: 'Seal' }),
    ).toBeInTheDocument()
    expect(screen.getByText('Product: Valve')).toBeInTheDocument()
    expect(partsApi.listForProduct).toHaveBeenCalledWith(7)
    expect(
      screen.queryByRole('button', { name: 'Select Seal' }),
    ).not.toBeInTheDocument()
  })

  it('shows only the selected product parts and their approval states in the BOM', async () => {
    const user = userEvent.setup()
    render(<PartsPage productId={7} onBack={vi.fn()} />)
    await screen.findByRole('cell', { name: 'Seal' })
    await user.click(screen.getByRole('button', { name: 'Bill of materials' }))
    const dialog = screen.getByRole('dialog', {
      name: 'Bill of materials: Valve',
    })
    expect(
      within(dialog).getByRole('cell', { name: 'Seal' }),
    ).toBeInTheDocument()
    expect(
      await within(dialog).findByRole('img', {
        name: 'Applied: Not submitted',
      }),
    ).toBeInTheDocument()
    expect(
      within(dialog).queryByRole('button', { name: 'Edit Seal' }),
    ).not.toBeInTheDocument()
    expect(partsApi.listForProduct).toHaveBeenCalledWith(7)
    await user.click(within(dialog).getByRole('button', { name: 'Close' }))
    await waitFor(() =>
      expect(
        screen.queryByRole('dialog', { name: 'Bill of materials: Valve' }),
      ).not.toBeInTheDocument(),
    )
  })

  it('goes back to the products page', async () => {
    const user = userEvent.setup()
    const onBack = vi.fn()
    render(<PartsPage productId={7} onBack={onBack} />)
    await user.click(screen.getByRole('button', { name: 'Back to products' }))
    expect(onBack).toHaveBeenCalled()
  })

  it('shows an error and retries a failed load', async () => {
    const user = userEvent.setup()
    vi.mocked(partsApi.listForProduct)
      .mockRejectedValueOnce(new Error('Network failed'))
      .mockResolvedValueOnce([])
    render(<PartsPage productId={7} onBack={vi.fn()} />)
    expect(await screen.findByRole('alert')).toHaveTextContent('Network failed')
    expect(screen.getByRole('button', { name: 'Add part' })).toBeDisabled()
    await user.click(screen.getByRole('button', { name: 'Retry' }))
    expect(await screen.findByText('No parts found.')).toBeInTheDocument()
  })

  it('creates a part linked to the current product', async () => {
    const user = userEvent.setup()
    vi.mocked(partsApi.listForProduct).mockResolvedValue([])
    vi.mocked(partsApi.listAll).mockResolvedValue([])
    vi.mocked(partsApi.createForProduct).mockImplementation(
      async (_productId, details) => ({ id: 4, ...details }),
    )
    render(<PartsPage productId={7} onBack={vi.fn()} />)
    await screen.findByText('No parts found.')
    await user.click(screen.getByRole('button', { name: 'Add part' }))
    expect(
      screen.getByRole('heading', { name: 'Create part' }),
    ).toBeInTheDocument()
    await user.type(screen.getByRole('textbox', { name: 'Name' }), 'Gasket')
    fireEvent.change(screen.getByLabelText(/Application date and time/), {
      target: { value: '2025-06-01T12:34:56' },
    })
    await user.click(screen.getByRole('button', { name: 'Save' }))
    await waitFor(() =>
      expect(partsApi.createForProduct).toHaveBeenCalledWith(7, {
        name: 'Gasket',
        description: '',
        manufacturer: '',
        designation: '',
        applicationDate: new Date('2025-06-01T12:34:56').toISOString(),
      }),
    )
    expect(
      await screen.findByRole('cell', { name: 'Gasket' }),
    ).toBeInTheDocument()
    expect(partsApi.submitForApproval).not.toHaveBeenCalled()
  })

  it('pauses creation after a lost response until explicit risk acknowledgement', async () => {
    const user = userEvent.setup()
    vi.mocked(partsApi.listForProduct)
      .mockResolvedValueOnce([])
      .mockRejectedValueOnce(new Error('refresh failed'))
      .mockResolvedValue([part])
    vi.mocked(partsApi.listAll).mockResolvedValue([])
    vi.mocked(partsApi.createForProduct)
      .mockRejectedValueOnce(new Error('response lost'))
      .mockImplementationOnce(async (_id, details) => ({ id: 8, ...details }))
    render(<PartsPage productId={7} onBack={vi.fn()} />)
    await screen.findByText('No parts found.')
    await user.click(screen.getByRole('button', { name: 'Add part' }))
    await user.type(screen.getByRole('textbox', { name: 'Name' }), 'Gasket')
    await user.upload(
      screen.getByLabelText('Product sheet file'),
      new File(['sheet'], 'sheet.txt', { type: 'text/plain' }),
    )
    await user.click(screen.getByRole('button', { name: 'Save' }))
    expect(
      await screen.findByText(/Part creation outcome is uncertain/),
    ).toHaveTextContent('response lost')
    expect(screen.getByText('sheet.txt')).toBeInTheDocument()
    expect(partsApi.uploadProductSheet).not.toHaveBeenCalled()
    await user.click(screen.getByRole('button', { name: 'Save' }))
    expect(partsApi.createForProduct).toHaveBeenCalledTimes(1)
    await user.click(
      within(
        screen
          .getByText(/Review the uncertain part creation/)
          .closest('[role="alert"]')!,
      ).getByRole('button', { name: 'Close' }),
    )
    await user.click(screen.getByRole('button', { name: 'Cancel' }))
    expect(screen.getByText(/This pause is lost/)).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Add part' }))
    await user.type(screen.getByRole('textbox', { name: 'Name' }), 'Gasket')
    await user.click(screen.getByRole('button', { name: 'Save' }))
    expect(partsApi.createForProduct).toHaveBeenCalledTimes(1)
    await user.click(screen.getByRole('button', { name: 'Cancel' }))
    await user.click(screen.getByRole('button', { name: 'Refresh parts' }))
    expect(await screen.findByText('refresh failed')).toBeInTheDocument()
    expect(screen.getByText(/This pause is lost/)).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Refresh parts' }))
    expect(
      await screen.findByRole('cell', { name: 'Seal' }),
    ).toBeInTheDocument()
    await user.click(
      screen.getByRole('button', { name: 'Review create retry risk' }),
    )
    let dialog = screen.getByRole('dialog')
    expect(
      within(dialog).getByText(/earlier request could still arrive/),
    ).toBeInTheDocument()
    await user.click(
      within(dialog).getByRole('button', { name: 'Keep paused' }),
    )
    expect(screen.getByText(/This pause is lost/)).toBeInTheDocument()
    await user.click(
      await screen.findByRole('button', { name: 'Review create retry risk' }),
    )
    dialog = screen.getByRole('dialog')
    await user.click(
      within(dialog).getByRole('button', { name: 'Allow another create' }),
    )
    expect(screen.queryByText(/This pause is lost/)).not.toBeInTheDocument()
    await user.click(await screen.findByRole('button', { name: 'Add part' }))
    await user.type(screen.getByRole('textbox', { name: 'Name' }), 'Gasket')
    await user.click(screen.getByRole('button', { name: 'Save' }))
    expect(
      await screen.findByRole('cell', { name: 'Gasket' }),
    ).toBeInTheDocument()
    expect(partsApi.createForProduct).toHaveBeenCalledTimes(2)
  })

  it.each([
    ['zero ID', JSON.stringify({ ...part, id: 0 })],
    ['missing ID', JSON.stringify({ ...part, id: undefined })],
    ['missing metadata', JSON.stringify({ ...part, name: undefined })],
  ])(
    'pauses creation and does not upload for a response with %s',
    async (_label, response) => {
      const user = userEvent.setup()
      vi.mocked(partsApi.listForProduct).mockResolvedValue([])
      vi.mocked(partsApi.listAll).mockResolvedValue([])
      vi.mocked(partsApi.createForProduct).mockResolvedValue(
        JSON.parse(response),
      )
      render(<PartsPage productId={7} onBack={vi.fn()} />)
      await screen.findByText('No parts found.')
      await user.click(screen.getByRole('button', { name: 'Add part' }))
      await user.type(screen.getByRole('textbox', { name: 'Name' }), 'Gasket')
      await user.upload(
        screen.getByLabelText('Product sheet file'),
        new File(['sheet'], 'sheet.txt', { type: 'text/plain' }),
      )
      await user.click(screen.getByRole('button', { name: 'Save' }))
      expect(
        await screen.findByText(/create response did not contain a valid part/),
      ).toBeInTheDocument()
      expect(screen.getByText('sheet.txt')).toBeInTheDocument()
      expect(partsApi.uploadProductSheet).not.toHaveBeenCalled()
      await user.click(screen.getByRole('button', { name: 'Save' }))
      expect(partsApi.createForProduct).toHaveBeenCalledTimes(1)
    },
  )

  it('does not pause creation for a file rejected before the request', async () => {
    const user = userEvent.setup()
    vi.mocked(partsApi.listForProduct).mockResolvedValue([])
    vi.mocked(partsApi.listAll).mockResolvedValue([])
    vi.mocked(partsApi.createForProduct).mockImplementation(
      async (_id, details) => ({ id: 8, ...details }),
    )
    vi.mocked(partsApi.uploadProductSheet).mockResolvedValue(undefined)
    render(<PartsPage productId={7} onBack={vi.fn()} />)
    await screen.findByText('No parts found.')
    await user.click(screen.getByRole('button', { name: 'Add part' }))
    await user.type(screen.getByRole('textbox', { name: 'Name' }), 'Gasket')
    await user.upload(
      screen.getByLabelText('Product sheet file'),
      new File([], 'empty.txt', { type: 'text/plain' }),
    )
    await user.click(screen.getByRole('button', { name: 'Save' }))
    expect(
      await screen.findByText(/Choose a non-empty PDF/),
    ).toBeInTheDocument()
    expect(partsApi.createForProduct).not.toHaveBeenCalled()
    expect(screen.queryByText(/This pause is lost/)).not.toBeInTheDocument()
    await user.upload(
      screen.getByLabelText('Product sheet file'),
      new File(['sheet'], 'sheet.txt', { type: 'text/plain' }),
    )
    await user.click(screen.getByRole('button', { name: 'Save' }))
    await waitFor(() =>
      expect(partsApi.uploadProductSheet).toHaveBeenCalledTimes(1),
    )
    expect(partsApi.createForProduct).toHaveBeenCalledTimes(1)
  })

  it('uploads the selected product sheet after creating a part', async () => {
    const user = userEvent.setup()
    vi.mocked(partsApi.listForProduct).mockResolvedValue([])
    vi.mocked(partsApi.listAll).mockResolvedValue([])
    vi.mocked(partsApi.createForProduct).mockImplementation(
      async (_id, details) => ({ id: 4, ...details }),
    )
    vi.mocked(partsApi.uploadProductSheet).mockResolvedValue(undefined)
    const { container } = render(<PartsPage productId={7} onBack={vi.fn()} />)
    await screen.findByText('No parts found.')
    await user.click(screen.getByRole('button', { name: 'Add part' }))
    expect(screen.getByText('Product sheet')).toBeInTheDocument()
    expect(screen.getAllByText('No file has been selected')).toHaveLength(2)
    const input =
      container.querySelector<HTMLInputElement>('input[type="file"]')!
    expect(input).toHaveAttribute('accept', '.pdf,.txt,.docx')
    const file = new File(['sheet'], 'sheet.txt', { type: 'text/plain' })
    await user.upload(input, file)
    expect(screen.getByText('sheet.txt')).toBeInTheDocument()
    await user.type(screen.getByRole('textbox', { name: 'Name' }), 'Gasket')
    await user.click(screen.getByRole('button', { name: 'Save' }))
    await waitFor(() =>
      expect(partsApi.uploadProductSheet).toHaveBeenCalledWith(4, file),
    )
    expect(
      await screen.findByRole('cell', { name: 'Gasket' }),
    ).toBeInTheDocument()
  })

  it('keeps the saved part when the product sheet upload fails', async () => {
    const user = userEvent.setup()
    vi.mocked(partsApi.listForProduct).mockResolvedValue([])
    vi.mocked(partsApi.listAll).mockResolvedValue([])
    vi.mocked(partsApi.createForProduct).mockImplementation(
      async (_id, details) => ({ id: 4, ...details }),
    )
    vi.mocked(partsApi.uploadProductSheet)
      .mockRejectedValueOnce(new Error('Upload failed'))
      .mockResolvedValueOnce(undefined)
    vi.mocked(partsApi.update).mockResolvedValue(undefined)
    const { container } = render(<PartsPage productId={7} onBack={vi.fn()} />)
    await screen.findByText('No parts found.')
    await user.click(screen.getByRole('button', { name: 'Add part' }))
    await user.upload(
      container.querySelector<HTMLInputElement>('input[type="file"]')!,
      new File(['sheet'], 'sheet.pdf', { type: 'application/pdf' }),
    )
    await user.type(screen.getByRole('textbox', { name: 'Name' }), 'Gasket')
    await user.click(screen.getByRole('button', { name: 'Save' }))
    expect(await screen.findByRole('alert')).toHaveTextContent(
      'The part was saved, but the product sheet upload failed',
    )
    await user.click(screen.getByRole('button', { name: 'Save' }))
    await waitFor(() =>
      expect(partsApi.uploadProductSheet).toHaveBeenCalledTimes(2),
    )
    expect(partsApi.createForProduct).toHaveBeenCalledTimes(1)
    expect(partsApi.update).toHaveBeenCalledWith(4, expect.anything())
  })

  it('uploads a sheet for an existing part', async () => {
    const user = userEvent.setup()
    vi.mocked(partsApi.update).mockResolvedValue(undefined)
    vi.mocked(partsApi.uploadProductSheet).mockResolvedValue(undefined)
    const { container } = render(<PartsPage productId={7} onBack={vi.fn()} />)
    await user.click(await screen.findByRole('button', { name: 'Edit Seal' }))
    expect(
      await screen.findByText('No product sheet uploaded.'),
    ).toBeInTheDocument()
    expect(partsApi.documents).toHaveBeenCalledWith(3)
    const file = new File(['sheet'], 'sheet.docx', {
      type: 'application/vnd.openxmlformats-officedocument.wordprocessingml.document',
    })
    await user.upload(
      container.querySelector<HTMLInputElement>('input[type="file"]')!,
      file,
    )
    await user.click(screen.getByRole('button', { name: 'Save' }))
    await waitFor(() =>
      expect(partsApi.uploadProductSheet).toHaveBeenCalledWith(3, file),
    )
  })

  it('rejects unsupported files before saving a part', async () => {
    const user = userEvent.setup({ applyAccept: false })
    const { container } = render(<PartsPage productId={7} onBack={vi.fn()} />)
    await user.click(await screen.findByRole('button', { name: 'Edit Seal' }))
    await user.upload(
      container.querySelector<HTMLInputElement>('input[type="file"]')!,
      new File(['data'], 'sheet.exe'),
    )
    await user.click(screen.getByRole('button', { name: 'Save' }))
    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Choose a non-empty PDF, TXT or DOCX file',
    )
    expect(partsApi.update).not.toHaveBeenCalled()
    expect(partsApi.uploadProductSheet).not.toHaveBeenCalled()
  })

  it.each(['photo.png', 'photo.jpg', 'photo.jpeg'])(
    'uploads %s for an existing part',
    async (name) => {
      const user = userEvent.setup()
      vi.mocked(partsApi.update).mockResolvedValue(undefined)
      vi.mocked(partsApi.uploadPicture).mockResolvedValue(undefined)
      const { container } = render(<PartsPage productId={7} onBack={vi.fn()} />)
      await user.click(await screen.findByRole('button', { name: 'Edit Seal' }))
      expect(screen.getByText('Picture')).toBeInTheDocument()
      const input = container.querySelector<HTMLInputElement>(
        'input[aria-label="Picture file"]',
      )!
      expect(input).toHaveAttribute('accept', '.jpg,.jpeg,.png')
      const file = new File(['image'], name, {
        type: name.endsWith('.png') ? 'image/png' : 'image/jpeg',
      })
      await user.upload(input, file)
      expect(screen.getByText(name)).toBeInTheDocument()
      await user.click(screen.getByRole('button', { name: 'Save' }))
      await waitFor(() =>
        expect(partsApi.uploadPicture).toHaveBeenCalledWith(3, file),
      )
    },
  )

  it('rejects unsupported picture files before saving', async () => {
    const user = userEvent.setup({ applyAccept: false })
    const { container } = render(<PartsPage productId={7} onBack={vi.fn()} />)
    await user.click(await screen.findByRole('button', { name: 'Edit Seal' }))
    await user.upload(
      container.querySelector<HTMLInputElement>(
        'input[aria-label="Picture file"]',
      )!,
      new File(['image'], 'photo.gif', { type: 'image/gif' }),
    )
    await user.click(screen.getByRole('button', { name: 'Save' }))
    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Choose a non-empty JPEG or PNG picture',
    )
    expect(partsApi.update).not.toHaveBeenCalled()
    expect(partsApi.uploadPicture).not.toHaveBeenCalled()
  })

  it.each([0, 10 * 1024 * 1024 + 1])(
    'rejects a picture with %i bytes before saving',
    async (size) => {
      const user = userEvent.setup()
      const { container } = render(<PartsPage productId={7} onBack={vi.fn()} />)
      await user.click(await screen.findByRole('button', { name: 'Edit Seal' }))
      const input = container.querySelector<HTMLInputElement>(
        'input[aria-label="Picture file"]',
      )!
      await user.upload(
        input,
        new File([new Uint8Array(size)], 'photo.png', { type: 'image/png' }),
      )
      await user.click(screen.getByRole('button', { name: 'Save' }))
      expect(await screen.findByRole('alert')).toHaveTextContent(
        'Choose a non-empty JPEG or PNG picture no larger than 10 MB.',
      )
      expect(partsApi.update).not.toHaveBeenCalled()
      expect(partsApi.uploadPicture).not.toHaveBeenCalled()
    },
  )

  it('does not re-upload a successful product sheet when retrying a failed picture upload', async () => {
    const user = userEvent.setup()
    vi.mocked(partsApi.listForProduct).mockResolvedValue([])
    vi.mocked(partsApi.listAll).mockResolvedValue([])
    vi.mocked(partsApi.createForProduct).mockImplementation(
      async (_id, details) => ({ id: 4, ...details }),
    )
    vi.mocked(partsApi.update).mockResolvedValue(undefined)
    vi.mocked(partsApi.uploadProductSheet).mockResolvedValue(undefined)
    vi.mocked(partsApi.uploadPicture)
      .mockRejectedValueOnce(new Error('Upload failed'))
      .mockResolvedValueOnce(undefined)
    const { container } = render(<PartsPage productId={7} onBack={vi.fn()} />)
    await screen.findByText('No parts found.')
    await user.click(screen.getByRole('button', { name: 'Add part' }))
    await user.upload(
      container.querySelector<HTMLInputElement>(
        'input[aria-label="Product sheet file"]',
      )!,
      new File(['sheet'], 'sheet.txt', { type: 'text/plain' }),
    )
    const picture = new File(['image'], 'photo.jpg', { type: 'image/jpeg' })
    await user.upload(
      container.querySelector<HTMLInputElement>(
        'input[aria-label="Picture file"]',
      )!,
      picture,
    )
    await user.type(screen.getByRole('textbox', { name: 'Name' }), 'Gasket')
    await user.click(screen.getByRole('button', { name: 'Save' }))
    expect(await screen.findByRole('alert')).toHaveTextContent(
      'The part was saved, but the picture upload failed',
    )
    expect(screen.getByText('photo.jpg')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Save' }))
    await waitFor(() => expect(partsApi.uploadPicture).toHaveBeenCalledTimes(2))
    expect(partsApi.uploadPicture).toHaveBeenLastCalledWith(4, picture)
    expect(partsApi.uploadProductSheet).toHaveBeenCalledTimes(1)
    expect(partsApi.createForProduct).toHaveBeenCalledTimes(1)
  })

  it('links an existing part from another product', async () => {
    const user = userEvent.setup()
    const other: Part = { ...part, id: 9, name: 'Gasket' }
    vi.mocked(partsApi.listForProduct).mockResolvedValue([])
    vi.mocked(partsApi.listAll).mockResolvedValue([other])
    vi.mocked(partsApi.link).mockResolvedValue(undefined)
    vi.mocked(partsApi.currentSubmission).mockResolvedValue({
      partId: 9,
      submission: {
        submissionId: 'submission-9',
        partId: 9,
        isCurrent: true,
        rowVersion: 'version',
        isPartLocked: true,
        isUsable: false,
        steps: ['applied', 'technical', 'environmental'].map((key, index) => ({
          key,
          name: key,
          reviewerRoles: ['approver'],
          locksPartWhenApproved: key === 'applied',
          status: index === 0 ? 'Ok' : 'Pending',
        })),
      },
    })
    render(<PartsPage productId={7} onBack={vi.fn()} />)
    await screen.findByText('No parts found.')
    await user.click(screen.getByRole('button', { name: 'Add part' }))
    const dialog = screen.getByRole('dialog', { name: 'Add part' })
    expect(
      await within(dialog).findByRole('img', { name: 'Applied: Ok' }),
    ).toBeInTheDocument()
    await user.click(within(dialog).getByText('Gasket'))
    expect(partsApi.link).not.toHaveBeenCalled()
    await user.click(within(dialog).getByRole('button', { name: 'Use Gasket' }))
    await waitFor(() => expect(partsApi.link).toHaveBeenCalledWith(9, 7))
    expect(partsApi.createForProduct).not.toHaveBeenCalled()
    expect(
      await screen.findByRole('cell', { name: 'Gasket' }),
    ).toBeInTheDocument()
  })

  it('shows product names for available parts in a scrollable table', async () => {
    const user = userEvent.setup()
    const gasket: Part = { ...part, id: 9, name: 'Gasket' }
    const washer: Part = { ...part, id: 10, name: 'Washer' }
    vi.mocked(partsApi.listAll).mockResolvedValue([part, gasket, washer])
    vi.mocked(partsApi.productsOf).mockImplementation(async (id) =>
      id === 9
        ? [
            { ...part, id: 11, name: 'Pump' },
            { ...part, id: 12, name: 'Motor' },
          ]
        : [],
    )
    render(<PartsPage productId={7} onBack={vi.fn()} />)
    await screen.findByRole('cell', { name: 'Seal' })
    await user.click(screen.getByRole('button', { name: 'Add part' }))

    const region = await screen.findByRole('region', {
      name: 'Available parts',
    })
    expect(region).toHaveAttribute('tabindex', '0')
    expect(region).toHaveStyle({ overflow: 'auto', maxHeight: '55dvh' })
    expect(
      within(region).getByRole('columnheader', { name: 'Used in products' }),
    ).toBeInTheDocument()
    const gasketRow = within(region)
      .getByRole('button', { name: 'Use Gasket' })
      .closest('tr')!
    expect(within(gasketRow).getByText('Pump, Motor')).toBeInTheDocument()
    const washerRow = within(region)
      .getByRole('button', { name: 'Use Washer' })
      .closest('tr')!
    expect(
      within(washerRow).getByText('Not used by any products'),
    ).toBeInTheDocument()
    expect(partsApi.productsOf).toHaveBeenCalledTimes(2)
    expect(partsApi.productsOf).not.toHaveBeenCalledWith(3)
  })

  it('reports an error if product associations cannot be loaded', async () => {
    const user = userEvent.setup()
    vi.mocked(partsApi.listAll).mockResolvedValue([{ ...part, id: 9 }])
    vi.mocked(partsApi.productsOf).mockRejectedValue(
      new Error('Could not load products'),
    )
    render(<PartsPage productId={7} onBack={vi.fn()} />)
    await screen.findByRole('cell', { name: 'Seal' })
    await user.click(screen.getByRole('button', { name: 'Add part' }))

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Could not load products',
    )
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Add part' })).toBeEnabled()
  })

  it('does not offer parts already linked and can still create a new part', async () => {
    const user = userEvent.setup()
    const other: Part = { ...part, id: 9, name: 'Gasket' }
    vi.mocked(partsApi.listAll).mockResolvedValue([part, other])
    render(<PartsPage productId={7} onBack={vi.fn()} />)
    await screen.findByRole('cell', { name: 'Seal' })
    await user.click(screen.getByRole('button', { name: 'Add part' }))
    expect(
      await screen.findByRole('button', { name: 'Use Gasket' }),
    ).toBeInTheDocument()
    expect(
      screen.queryByRole('button', { name: 'Use Seal' }),
    ).not.toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Create new part' }))
    expect(
      await screen.findByRole('heading', { name: 'Create part' }),
    ).toBeInTheDocument()
  })

  it('lets an admin show and hide approval history beside the workflow audit', async () => {
    const user = userEvent.setup()
    vi.mocked(partsApi.approvalHistory).mockResolvedValue([
      {
        id: 1,
        approvalAuditId: 'audit-1',
        approvalTypeId: 7,
        eventType: 'StatusChanged',
        previousStatus: 'Pending',
        newStatus: 'Ok',
        occurredAt: '2026-12-14T09:00:00',
        userDetails: 'alice@example.com',
        reason: 'Reviewed',
      },
    ])
    render(<PartsPage productId={7} onBack={vi.fn()} roles={['admin']} />)
    await user.click(await screen.findByRole('button', { name: 'Edit Seal' }))
    expect(
      screen.queryByRole('heading', { name: 'Approval history' }),
    ).not.toBeInTheDocument()
    expect(partsApi.approvalHistory).not.toHaveBeenCalled()
    const toggle = screen.getByRole('button', { name: 'Show approval lists' })
    expect(toggle).toHaveAttribute('aria-expanded', 'false')
    expect(partsApi.workflowAudit).not.toHaveBeenCalled()
    await user.click(toggle)
    expect(
      await screen.findByText('No workflow audit entries yet.'),
    ).toBeInTheDocument()
    expect(await screen.findByText('Pending → Ok')).toBeInTheDocument()
    expect(screen.getByText('alice@example.com')).toBeInTheDocument()
    expect(screen.getByText('Reviewed')).toBeInTheDocument()
    expect(partsApi.approvalHistory).toHaveBeenCalledWith(3)
    expect(
      screen
        .getByRole('heading', { name: 'Workflow audit' })
        .compareDocumentPosition(
          screen.getByRole('heading', { name: 'Approval history' }),
        ) & Node.DOCUMENT_POSITION_FOLLOWING,
    ).toBeTruthy()
    const notice = screen.getByText(/Saving does not submit this part/)
    const approvalButton = screen.getByRole('button', {
      name: 'Submit for approval',
    })
    const saveButton = screen.getByRole('button', { name: 'Save' })
    expect(approvalButton).toHaveAttribute('type', 'button')
    expect(notice.parentElement).toHaveStyle({ textAlign: 'center' })
    expect(
      screen.getByLabelText('Picture file').compareDocumentPosition(notice) &
        Node.DOCUMENT_POSITION_FOLLOWING,
    ).toBeTruthy()
    expect(
      approvalButton.compareDocumentPosition(
        screen.getByRole('button', { name: 'Cancel' }),
      ) & Node.DOCUMENT_POSITION_FOLLOWING,
    ).toBeTruthy()
    expect(
      approvalButton.compareDocumentPosition(saveButton) &
        Node.DOCUMENT_POSITION_FOLLOWING,
    ).toBeTruthy()
    expect(
      screen
        .getByRole('heading', { name: 'Approval history' })
        .compareDocumentPosition(notice) & Node.DOCUMENT_POSITION_FOLLOWING,
    ).toBeTruthy()
    expect(
      screen
        .getByRole('heading', { name: 'Edit part' })
        .compareDocumentPosition(
          screen.getByRole('heading', { name: 'Approval history' }),
        ) & Node.DOCUMENT_POSITION_FOLLOWING,
    ).toBeTruthy()
    await user.click(
      screen.getByRole('button', { name: 'Hide approval lists' }),
    )
    expect(
      screen.queryByText('No workflow audit entries yet.'),
    ).not.toBeInTheDocument()
    expect(
      screen.queryByRole('heading', { name: 'Approval history' }),
    ).not.toBeInTheDocument()
    expect(
      screen.getByRole('heading', { name: 'Workflow audit' }),
    ).toBeInTheDocument()
  })

  it('submits the saved part and refreshes the status and audit', async () => {
    const user = userEvent.setup()
    const submission = {
      submissionId: 'submission-1',
      partId: 3,
      isCurrent: true,
      rowVersion: 'version',
      isPartLocked: false,
      isUsable: false,
      steps: ['applied', 'technical', 'environmental'].map((key) => ({
        key,
        name: key,
        reviewerRoles: ['approver'],
        locksPartWhenApproved: key === 'applied',
        status: 'Pending',
      })),
    }
    vi.mocked(partsApi.submitForApproval).mockImplementation(async () => {
      vi.mocked(partsApi.currentSubmission).mockResolvedValue({
        partId: 3,
        submission,
      })
      return submission
    })
    render(<PartsPage productId={7} onBack={vi.fn()} roles={['admin']} />)
    await user.click(await screen.findByRole('button', { name: 'Edit Seal' }))
    await user.click(
      screen.getByRole('button', { name: 'Show approval lists' }),
    )
    const submit = screen.getByRole('button', { name: 'Submit for approval' })
    await waitFor(() => expect(submit).toBeEnabled())
    await user.click(submit)
    const dialog = screen.getByRole('dialog', {
      name: 'Submit Seal for approval?',
    })
    expect(
      within(dialog).getByText(/does not verify it against what you viewed/),
    ).toBeInTheDocument()
    await user.click(
      within(dialog).getByRole('button', { name: 'Confirm submission' }),
    )
    expect(
      await screen.findByText('Part submitted for approval.'),
    ).toBeInTheDocument()
    expect(partsApi.submitForApproval).toHaveBeenCalledOnce()
    expect(partsApi.submitForApproval).toHaveBeenCalledWith(3)
    await waitFor(() =>
      expect(screen.queryByRole('dialog')).not.toBeInTheDocument(),
    )
    expect(
      await within(screen.getByRole('table', { name: 'Parts' })).findByRole(
        'img',
        { name: 'Applied: Pending' },
      ),
    ).toBeInTheDocument()
    expect(
      screen.getByRole('button', { name: 'Submit for approval' }),
    ).toBeDisabled()
    await waitFor(() =>
      expect(
        vi.mocked(partsApi.workflowAudit).mock.calls.length,
      ).toBeGreaterThan(1),
    )
  })

  it('requires saved changes and reports an uncertain submission outcome', async () => {
    const user = userEvent.setup()
    vi.mocked(partsApi.submitForApproval).mockRejectedValue(
      new Error('Network failed'),
    )
    render(<PartsPage productId={7} onBack={vi.fn()} />)
    await user.click(await screen.findByRole('button', { name: 'Edit Seal' }))
    const submit = screen.getByRole('button', { name: 'Submit for approval' })
    await waitFor(() => expect(submit).toBeEnabled())
    await user.type(screen.getByRole('textbox', { name: 'Name' }), ' changed')
    expect(submit).toBeDisabled()
    expect(screen.getByText(/Save or discard changes/)).toBeInTheDocument()
    await user.clear(screen.getByRole('textbox', { name: 'Name' }))
    await user.type(screen.getByRole('textbox', { name: 'Name' }), 'Seal')
    await user.click(submit)
    await user.click(
      within(screen.getByRole('dialog')).getByRole('button', {
        name: 'Cancel',
      }),
    )
    expect(partsApi.submitForApproval).not.toHaveBeenCalled()
    await user.click(submit)
    await user.click(
      within(screen.getByRole('dialog')).getByRole('button', {
        name: 'Confirm submission',
      }),
    )
    expect(
      await screen.findByText(
        /Submission could not be confirmed: Network failed/,
      ),
    ).toHaveTextContent('may still have succeeded or be delayed')
  })

  it('blocks submission when status is unavailable or a file is selected', async () => {
    const user = userEvent.setup()
    vi.mocked(partsApi.currentSubmission).mockRejectedValueOnce(
      new Error('Unavailable'),
    )
    render(<PartsPage productId={7} onBack={vi.fn()} />)
    await user.click(await screen.findByRole('button', { name: 'Edit Seal' }))
    expect(
      await screen.findByText(/Approval status is unavailable/),
    ).toBeInTheDocument()
    const submit = screen.getByRole('button', { name: 'Submit for approval' })
    expect(submit).toBeDisabled()
    await user.click(screen.getByRole('button', { name: 'Refresh status' }))
    await waitFor(() => expect(submit).toBeEnabled())
    await user.upload(
      screen.getByLabelText('Picture file'),
      new File(['image'], 'part.png', { type: 'image/png' }),
    )
    expect(submit).toBeDisabled()
    expect(partsApi.submitForApproval).not.toHaveBeenCalled()
  })

  it('hides both lists and the gear from read-only users', async () => {
    const user = userEvent.setup()
    render(
      <PartsPage
        productId={7}
        onBack={vi.fn()}
        canEdit={false}
        roles={['reader']}
      />,
    )
    await user.click(
      await screen.findByRole('button', { name: 'History Seal' }),
    )
    expect(
      screen.queryByRole('button', { name: 'Show approval lists' }),
    ).not.toBeInTheDocument()
    expect(
      screen.queryByRole('heading', { name: 'Approval history' }),
    ).not.toBeInTheDocument()
    expect(partsApi.approvalHistory).not.toHaveBeenCalled()
    expect(
      screen.getByRole('heading', { name: 'Workflow audit' }),
    ).toBeInTheDocument()
    expect(
      screen.queryByText('No workflow audit entries yet.'),
    ).not.toBeInTheDocument()
    expect(partsApi.workflowAudit).not.toHaveBeenCalled()
    expect(
      screen.queryByRole('button', { name: 'Edit Seal' }),
    ).not.toBeInTheDocument()
    expect(
      screen.queryByRole('button', { name: 'Submit for approval' }),
    ).not.toBeInTheDocument()
  })

  it('shows an error when history cannot be loaded', async () => {
    const user = userEvent.setup()
    vi.mocked(partsApi.approvalHistory).mockRejectedValue(
      new Error('History unavailable'),
    )
    render(<PartsPage productId={7} onBack={vi.fn()} roles={['admin']} />)
    await user.click(await screen.findByRole('button', { name: 'Edit Seal' }))
    await user.click(
      screen.getByRole('button', { name: 'Show approval lists' }),
    )
    expect(await screen.findByText('History unavailable')).toBeInTheDocument()
    expect(
      await screen.findByText('No workflow audit entries yet.'),
    ).toBeInTheDocument()
  })

  it('edits a part', async () => {
    const user = userEvent.setup()
    vi.mocked(partsApi.update).mockResolvedValue(undefined)
    render(<PartsPage productId={7} onBack={vi.fn()} />)
    await user.click(await screen.findByRole('button', { name: 'Edit Seal' }))
    expect(
      screen.getByRole('heading', { name: 'Edit part' }),
    ).toBeInTheDocument()
    const name = screen.getByRole('textbox', { name: 'Name' })
    await user.clear(name)
    await user.type(name, 'Seal 2')
    await user.click(screen.getByRole('button', { name: 'Save' }))
    await waitFor(() =>
      expect(partsApi.update).toHaveBeenCalledWith(3, {
        name: 'Seal 2',
        description: part.description,
        manufacturer: part.manufacturer,
        designation: part.designation,
        applicationDate: part.applicationDate,
      }),
    )
    expect(
      await screen.findByRole('cell', { name: 'Seal 2' }),
    ).toBeInTheDocument()
    expect(partsApi.submitForApproval).not.toHaveBeenCalled()
  })

  it('deletes a part after confirmation', async () => {
    const user = userEvent.setup()
    vi.spyOn(window, 'confirm').mockReturnValue(true)
    vi.mocked(partsApi.remove).mockResolvedValue(undefined)
    render(<PartsPage productId={7} onBack={vi.fn()} />)
    await user.click(await screen.findByRole('button', { name: 'Delete Seal' }))
    await waitFor(() => expect(partsApi.remove).toHaveBeenCalledWith(3))
    expect(await screen.findByText('No parts found.')).toBeInTheDocument()
  })

  it('asks to unlink or delete when other products use the part', async () => {
    const user = userEvent.setup()
    const confirm = vi.spyOn(window, 'confirm')
    vi.mocked(partsApi.productsOf).mockResolvedValue([
      { ...part, id: 7 },
      { ...part, id: 8, name: 'Pump' },
    ])
    vi.mocked(partsApi.unlink).mockResolvedValue(undefined)
    render(<PartsPage productId={7} onBack={vi.fn()} />)
    await user.click(await screen.findByRole('button', { name: 'Delete Seal' }))
    expect(await screen.findByText(/also used by:/)).toHaveTextContent('Pump')
    expect(confirm).not.toHaveBeenCalled()
    await user.click(
      screen.getByRole('button', { name: 'Unlink from this product' }),
    )
    await waitFor(() => expect(partsApi.unlink).toHaveBeenCalledWith(3, 7))
    expect(partsApi.remove).not.toHaveBeenCalled()
    expect(await screen.findByText('No parts found.')).toBeInTheDocument()
  })

  it('deletes completely when chosen in the dialog', async () => {
    const user = userEvent.setup()
    vi.mocked(partsApi.productsOf).mockResolvedValue([
      { ...part, id: 7 },
      { ...part, id: 8, name: 'Pump' },
    ])
    vi.mocked(partsApi.remove).mockResolvedValue(undefined)
    render(<PartsPage productId={7} onBack={vi.fn()} />)
    await user.click(await screen.findByRole('button', { name: 'Delete Seal' }))
    await user.click(
      await screen.findByRole('button', { name: 'Delete completely' }),
    )
    await waitFor(() => expect(partsApi.remove).toHaveBeenCalledWith(3))
    expect(partsApi.unlink).not.toHaveBeenCalled()
  })

  it('keeps the part when the dialog is cancelled', async () => {
    const user = userEvent.setup()
    vi.mocked(partsApi.productsOf).mockResolvedValue([
      { ...part, id: 7 },
      { ...part, id: 8, name: 'Pump' },
    ])
    render(<PartsPage productId={7} onBack={vi.fn()} />)
    await user.click(await screen.findByRole('button', { name: 'Delete Seal' }))
    await user.click(await screen.findByRole('button', { name: 'Cancel' }))
    expect(partsApi.remove).not.toHaveBeenCalled()
    expect(partsApi.unlink).not.toHaveBeenCalled()
    expect(
      await screen.findByRole('cell', { name: 'Seal' }),
    ).toBeInTheDocument()
  })
})
