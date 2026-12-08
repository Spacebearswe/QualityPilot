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

function signInAs(role: string) {
  vi.stubGlobal(
    'fetch',
    vi.fn().mockResolvedValue({
      ok: true,
      json: async () => ({
        clientPrincipal: {
          userDetails: 'demo@example.com',
          userRoles: ['authenticated', role],
        },
      }),
    }),
  )
}

beforeEach(() => {
  vi.resetAllMocks()
  signInAs('editor')
  vi.mocked(productsApi.list).mockResolvedValue([product])
  vi.mocked(productsApi.get).mockResolvedValue(product)
  vi.mocked(partsApi.listForProduct).mockResolvedValue([
    { ...product, id: 8, name: 'Seal' },
  ])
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

it.each([
  ['reader', false],
  ['approver', false],
  ['editor', true],
  ['admin', true],
])('applies %s permissions on products and parts', async (role, canEdit) => {
  signInAs(role)
  const user = userEvent.setup()
  render(
    <MemoryRouter>
      <App />
    </MemoryRouter>,
  )
  expect(await screen.findByText('demo@example.com')).toBeInTheDocument()
  expect(screen.getByRole('link', { name: 'Sign out' })).toHaveAttribute(
    'href',
    '/.auth/logout',
  )
  const select = await screen.findByRole('button', { name: 'Select Valve' })
  expect(!!screen.queryByRole('button', { name: 'Create product' })).toBe(
    canEdit,
  )
  expect(!!screen.queryByRole('button', { name: 'Edit Valve' })).toBe(canEdit)
  expect(!!screen.queryByRole('button', { name: 'Delete Valve' })).toBe(canEdit)
  await user.click(select)
  await screen.findByRole('cell', { name: 'Seal' })
  expect(!!screen.queryByRole('button', { name: 'Create part' })).toBe(canEdit)
  expect(!!screen.queryByRole('button', { name: 'Edit Seal' })).toBe(canEdit)
  expect(!!screen.queryByRole('button', { name: 'Delete Seal' })).toBe(canEdit)
})
