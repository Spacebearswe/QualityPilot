import {
  fireEvent,
  render,
  screen,
  waitFor,
  within,
} from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { productsApi } from '../data/productsApi'
import type { Product } from '../types/product'
import { ProductsPage } from './ProductsPage'

vi.mock('../data/productsApi', () => ({
  productsApi: {
    list: vi.fn(),
    create: vi.fn(),
    update: vi.fn(),
    remove: vi.fn(),
  },
}))

const product: Product = {
  id: 7,
  name: 'Valve',
  description: 'Control valve',
  manufacturer: 'Acme',
  designation: 'V1',
  applicationDate: '2025-03-15T10:30:00.000Z',
}

beforeEach(() => {
  vi.resetAllMocks()
  vi.mocked(productsApi.list).mockResolvedValue([product])
})

describe('ProductsPage', () => {
  it('shows loading and then the products', async () => {
    let resolveList!: (items: Product[]) => void
    vi.mocked(productsApi.list).mockReturnValue(
      new Promise((resolve) => {
        resolveList = resolve
      }),
    )
    render(<ProductsPage />)
    expect(screen.getByLabelText('Loading products')).toBeInTheDocument()
    expect(
      screen.getByRole('button', { name: 'Create product' }),
    ).toBeDisabled()
    resolveList([product])
    expect(
      await screen.findByRole('cell', { name: 'Valve' }),
    ).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Create product' })).toBeEnabled()
    expect(
      screen.getByRole('button', { name: 'Bill of materials' }),
    ).toBeDisabled()
  })

  it('shows an error and retries a failed load', async () => {
    const user = userEvent.setup()
    vi.mocked(productsApi.list)
      .mockRejectedValueOnce(new Error('Network failed'))
      .mockResolvedValueOnce([])
    render(<ProductsPage />)
    expect(await screen.findByRole('alert')).toHaveTextContent('Network failed')
    expect(
      screen.getByRole('button', { name: 'Create product' }),
    ).toBeDisabled()
    await user.click(screen.getByRole('button', { name: 'Retry' }))
    expect(await screen.findByText('No products found.')).toBeInTheDocument()
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
    expect(productsApi.list).toHaveBeenCalledTimes(2)
  })

  it('creates a product with the selected local date', async () => {
    const user = userEvent.setup()
    vi.mocked(productsApi.list).mockResolvedValue([])
    vi.mocked(productsApi.create).mockImplementation(async (details) => ({
      id: 8,
      ...details,
    }))
    render(<ProductsPage />)
    await screen.findByText('No products found.')
    await user.click(screen.getByRole('button', { name: 'Create product' }))
    await user.type(screen.getByRole('textbox', { name: 'Name' }), 'Pump')
    await user.type(
      screen.getByRole('textbox', { name: 'Description' }),
      'Water pump',
    )
    await user.type(
      screen.getByRole('textbox', { name: 'Manufacturer' }),
      'Acme',
    )
    await user.type(screen.getByRole('textbox', { name: 'Designation' }), 'P1')
    fireEvent.change(screen.getByLabelText(/Application date and time/), {
      target: { value: '2025-06-01T12:34:56' },
    })
    await user.click(screen.getByRole('button', { name: 'Save' }))
    await waitFor(() =>
      expect(productsApi.create).toHaveBeenCalledWith({
        name: 'Pump',
        description: 'Water pump',
        manufacturer: 'Acme',
        designation: 'P1',
        applicationDate: new Date('2025-06-01T12:34:56').toISOString(),
      }),
    )
    expect(
      await screen.findByRole('cell', { name: 'Pump' }),
    ).toBeInTheDocument()
    expect(
      screen.queryByRole('heading', { name: 'Create product' }),
    ).not.toBeInTheDocument()
  })

  it('creates a product with only the required fields', async () => {
    const user = userEvent.setup()
    vi.mocked(productsApi.list).mockResolvedValue([])
    vi.mocked(productsApi.create).mockImplementation(async (details) => ({
      id: 8,
      ...details,
    }))
    render(<ProductsPage />)
    await screen.findByText('No products found.')
    await user.click(screen.getByRole('button', { name: 'Create product' }))
    expect(screen.getByRole('textbox', { name: 'Name' })).toBeRequired()
    expect(screen.getByLabelText(/Application date and time/)).toBeRequired()
    expect(
      screen.getByRole('textbox', { name: 'Description' }),
    ).not.toBeRequired()
    expect(
      screen.getByRole('textbox', { name: 'Manufacturer' }),
    ).not.toBeRequired()
    expect(
      screen.getByRole('textbox', { name: 'Designation' }),
    ).not.toBeRequired()
    await user.type(screen.getByRole('textbox', { name: 'Name' }), 'Pump')
    fireEvent.change(screen.getByLabelText(/Application date and time/), {
      target: { value: '2025-06-01T12:34:56' },
    })
    await user.click(screen.getByRole('button', { name: 'Save' }))
    await waitFor(() =>
      expect(productsApi.create).toHaveBeenCalledWith({
        name: 'Pump',
        description: '',
        manufacturer: '',
        designation: '',
        applicationDate: new Date('2025-06-01T12:34:56').toISOString(),
      }),
    )
    expect(
      await screen.findByRole('cell', { name: 'Pump' }),
    ).toBeInTheDocument()
  })

  it('updates and displays normalized optional fields', async () => {
    const user = userEvent.setup()
    vi.mocked(productsApi.update).mockResolvedValue(undefined)
    render(<ProductsPage />)
    await user.click(await screen.findByRole('button', { name: 'Edit Valve' }))
    const description = screen.getByRole('textbox', { name: 'Description' })
    const manufacturer = screen.getByRole('textbox', { name: 'Manufacturer' })
    const designation = screen.getByRole('textbox', { name: 'Designation' })
    await user.clear(description)
    await user.type(description, '   ')
    await user.clear(manufacturer)
    await user.type(manufacturer, '  Maker  ')
    await user.clear(designation)
    await user.click(screen.getByRole('button', { name: 'Save' }))
    await waitFor(() =>
      expect(productsApi.update).toHaveBeenCalledWith(7, {
        name: product.name,
        description: '',
        manufacturer: 'Maker',
        designation: '',
        applicationDate: product.applicationDate,
      }),
    )
    expect(
      await screen.findByRole('cell', { name: 'Maker' }),
    ).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Edit Valve' }))
    expect(screen.getByRole('textbox', { name: 'Description' })).toHaveValue('')
    expect(screen.getByRole('textbox', { name: 'Manufacturer' })).toHaveValue(
      'Maker',
    )
    expect(screen.getByRole('textbox', { name: 'Designation' })).toHaveValue('')
  })

  it('edits a product and preserves its application date if unchanged', async () => {
    const user = userEvent.setup()
    vi.mocked(productsApi.update).mockResolvedValue(undefined)
    render(<ProductsPage />)
    await user.click(await screen.findByRole('button', { name: 'Edit Valve' }))
    const name = screen.getByRole('textbox', { name: 'Name' })
    await user.clear(name)
    await user.type(name, 'Valve 2')
    await user.click(screen.getByRole('button', { name: 'Save' }))
    await waitFor(() =>
      expect(productsApi.update).toHaveBeenCalledWith(7, {
        name: 'Valve 2',
        description: product.description,
        manufacturer: product.manufacturer,
        designation: product.designation,
        applicationDate: product.applicationDate,
      }),
    )
    expect(
      await screen.findByRole('cell', { name: 'Valve 2' }),
    ).toBeInTheDocument()
  })

  it('keeps the editor open when saving fails', async () => {
    const user = userEvent.setup()
    vi.mocked(productsApi.update).mockRejectedValue(new Error('Save failed'))
    render(<ProductsPage />)
    await user.click(await screen.findByRole('button', { name: 'Edit Valve' }))
    await user.click(screen.getByRole('button', { name: 'Save' }))
    expect(await screen.findByRole('alert')).toHaveTextContent('Save failed')
    expect(
      screen.getByRole('heading', { name: 'Edit product' }),
    ).toBeInTheDocument()
  })

  it('validates whitespace-only text without saving', async () => {
    const user = userEvent.setup()
    render(<ProductsPage />)
    await user.click(await screen.findByRole('button', { name: 'Edit Valve' }))
    const name = screen.getByRole('textbox', { name: 'Name' })
    await user.clear(name)
    await user.type(name, '   ')
    await user.click(screen.getByRole('button', { name: 'Save' }))
    expect(screen.getByRole('alert')).toHaveTextContent('Name is required.')
    expect(productsApi.update).not.toHaveBeenCalled()
  })

  it('cancels deletion or deletes the selected product and closes its editor', async () => {
    const user = userEvent.setup()
    const confirm = vi
      .spyOn(window, 'confirm')
      .mockReturnValueOnce(false)
      .mockReturnValueOnce(true)
    vi.mocked(productsApi.remove).mockResolvedValue(undefined)
    render(<ProductsPage />)
    await user.click(await screen.findByRole('button', { name: 'Edit Valve' }))
    await user.click(screen.getByRole('button', { name: 'Delete Valve' }))
    expect(productsApi.remove).not.toHaveBeenCalled()
    await user.click(screen.getByRole('button', { name: 'Delete Valve' }))
    await waitFor(() => expect(productsApi.remove).toHaveBeenCalledWith(7))
    expect(await screen.findByText('No products found.')).toBeInTheDocument()
    expect(
      screen.queryByRole('heading', { name: 'Edit product' }),
    ).not.toBeInTheDocument()
    expect(confirm).toHaveBeenCalledWith('Delete Valve?')
  })

  it('keeps the product visible when deletion fails', async () => {
    const user = userEvent.setup()
    vi.spyOn(window, 'confirm').mockReturnValue(true)
    vi.mocked(productsApi.remove).mockRejectedValue(new Error('Delete failed'))
    render(<ProductsPage />)
    await user.click(
      await screen.findByRole('button', { name: 'Delete Valve' }),
    )
    expect(await screen.findByRole('alert')).toHaveTextContent('Delete failed')
    expect(
      within(screen.getByRole('table', { name: 'Products' })).getByText(
        'Valve',
      ),
    ).toBeInTheDocument()
  })
})
