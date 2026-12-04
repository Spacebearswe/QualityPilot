import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter } from 'react-router'
import { beforeEach, expect, it, vi } from 'vitest'
import App from './App'
import { partsApi } from './data/partsApi'
import { productsApi } from './data/productsApi'
import type { Product } from './types/product'

vi.mock('./data/partsApi', () => ({
  partsApi: { listForProduct: vi.fn() },
}))
vi.mock('./data/productsApi', () => ({
  productsApi: { list: vi.fn(), get: vi.fn() },
}))

const product: Product = {
  id: 7,
  name: 'Valve',
  description: '',
  manufacturer: '',
  designation: '',
  applicationDate: '2025-03-15T10:30:00.000Z',
}

beforeEach(() => {
  vi.resetAllMocks()
  vi.mocked(productsApi.list).mockResolvedValue([product])
  vi.mocked(productsApi.get).mockResolvedValue(product)
  vi.mocked(partsApi.listForProduct).mockResolvedValue([])
})

it('opens the parts page of the selected product and returns', async () => {
  const user = userEvent.setup()
  render(
    <MemoryRouter>
      <App />
    </MemoryRouter>,
  )
  await user.click(await screen.findByRole('button', { name: 'Select Valve' }))
  expect(
    await screen.findByRole('heading', { name: 'Parts' }),
  ).toBeInTheDocument()
  expect(partsApi.listForProduct).toHaveBeenCalledWith(7)
  await user.click(screen.getByRole('button', { name: 'Back to products' }))
  expect(
    await screen.findByRole('heading', { name: 'Products' }),
  ).toBeInTheDocument()
})

it('redirects an invalid product id to the products page', async () => {
  render(
    <MemoryRouter initialEntries={['/products/abc/parts']}>
      <App />
    </MemoryRouter>,
  )
  expect(
    await screen.findByRole('heading', { name: 'Products' }),
  ).toBeInTheDocument()
})
