import { fireEvent, render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { partsApi } from '../data/partsApi'
import { productsApi } from '../data/productsApi'
import type { Part } from '../types/part'
import { PartsPage } from './PartsPage'

vi.mock('../data/partsApi', () => ({
  partsApi: {
    listAll: vi.fn(),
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
    expect(screen.getByRole('button', { name: 'Create part' })).toBeDisabled()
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
    await user.click(screen.getByRole('button', { name: 'Create part' }))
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
  })

  it('links an existing part from another product', async () => {
    const user = userEvent.setup()
    const other: Part = { ...part, id: 9, name: 'Gasket' }
    vi.mocked(partsApi.listForProduct).mockResolvedValue([])
    vi.mocked(partsApi.listAll).mockResolvedValue([other])
    vi.mocked(partsApi.link).mockResolvedValue(undefined)
    render(<PartsPage productId={7} onBack={vi.fn()} />)
    await screen.findByText('No parts found.')
    await user.click(screen.getByRole('button', { name: 'Create part' }))
    await user.click(await screen.findByRole('button', { name: 'Use Gasket' }))
    await waitFor(() => expect(partsApi.link).toHaveBeenCalledWith(9, 7))
    expect(partsApi.createForProduct).not.toHaveBeenCalled()
    expect(
      await screen.findByRole('cell', { name: 'Gasket' }),
    ).toBeInTheDocument()
  })

  it('does not offer parts already linked and can still create a new part', async () => {
    const user = userEvent.setup()
    const other: Part = { ...part, id: 9, name: 'Gasket' }
    vi.mocked(partsApi.listAll).mockResolvedValue([part, other])
    render(<PartsPage productId={7} onBack={vi.fn()} />)
    await screen.findByRole('cell', { name: 'Seal' })
    await user.click(screen.getByRole('button', { name: 'Create part' }))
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
