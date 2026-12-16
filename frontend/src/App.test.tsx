import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter } from 'react-router'
import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import App from './App'
import { partsApi } from './data/partsApi'
import { productsApi } from './data/productsApi'
import type { Product } from './types/product'

vi.mock('./data/partsApi', () => ({
  partsApi: {
    listForProduct: vi.fn(),
    currentSubmission: vi.fn(),
    pictures: vi.fn(),
    documents: vi.fn(),
    approvalHistory: vi.fn(),
    workflowAudit: vi.fn(),
  },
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
          userId: 'owner',
          identityProvider: 'aad',
          userDetails: 'demo@example.com',
          userRoles: ['authenticated', role],
        },
      }),
    }),
  )
}

beforeEach(() => {
  vi.resetAllMocks()
  localStorage.clear()
  signInAs('editor')
  vi.mocked(productsApi.list).mockResolvedValue([product])
  vi.mocked(productsApi.get).mockResolvedValue(product)
  vi.mocked(partsApi.listForProduct).mockResolvedValue([
    { ...product, id: 8, name: 'Seal' },
  ])
  vi.mocked(partsApi.currentSubmission).mockImplementation(async (partId) => ({
    partId,
    submission: null,
  }))
  vi.mocked(partsApi.pictures).mockResolvedValue([])
  vi.mocked(partsApi.documents).mockResolvedValue([])
  vi.mocked(partsApi.approvalHistory).mockResolvedValue([])
  vi.mocked(partsApi.workflowAudit).mockResolvedValue([])
})

afterEach(() => vi.unstubAllEnvs())

it.each([
  ['admin', 'true', true],
  ['admin', 'false', false],
  ['editor', 'true', false],
  ['reader', 'true', false],
  ['approver', 'true', false],
])(
  'gates correction recovery for %s with flag %s',
  async (role, flag, visible) => {
    vi.stubEnv('VITE_PART_CORRECTION_RECOVERY', flag)
    signInAs(role)
    localStorage.setItem('qualitypilot.part-correction-intent.v1.bad', '{')
    render(
      <MemoryRouter>
        <App />
      </MemoryRouter>,
    )
    await screen.findByRole('heading', { name: 'Products' })
    if (visible)
      expect(
        await screen.findByRole('region', { name: 'Part correction recovery' }),
      ).toBeInTheDocument()
    else
      expect(
        screen.queryByRole('region', { name: 'Part correction recovery' }),
      ).not.toBeInTheDocument()
  },
)

it.each(['approver', 'admin'])(
  'passes the signed-in %s role to review controls',
  async (role) => {
    signInAs(role)
    const user = userEvent.setup()
    render(
      <MemoryRouter initialEntries={['/products/7/parts']}>
        <App />
      </MemoryRouter>,
    )
    await user.click(
      await screen.findByRole('button', { name: 'History Seal' }),
    )
    expect(
      await screen.findByText('This part has not been submitted.'),
    ).toBeInTheDocument()
    expect(!!screen.queryByRole('button', { name: 'Approval settings' })).toBe(
      role === 'admin',
    )
  },
)

it('allows an approver to navigate from products to a read-only part view', async () => {
  signInAs('approver')
  const user = userEvent.setup()
  render(
    <MemoryRouter>
      <App />
    </MemoryRouter>,
  )
  await user.click(await screen.findByRole('button', { name: 'Select Valve' }))
  await user.click(await screen.findByRole('button', { name: 'View Seal' }))
  expect(
    screen.getByRole('region', { name: 'Part details: Seal' }),
  ).toBeInTheDocument()
  expect(
    await screen.findByText('This part has not been submitted.'),
  ).toBeInTheDocument()
  expect(
    screen.queryByRole('button', { name: 'Edit Seal' }),
  ).not.toBeInTheDocument()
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

it.each([
  ['editor', true],
  ['reader', false],
])('shows recovery records only to an authorized %s', async (role, visible) => {
  signInAs(role)
  const id = 'a52298eb-863f-4d33-9672-41efb13bd4fa'
  localStorage.setItem(
    `qualitypilot.upload-intent.v1.${id}`,
    JSON.stringify({
      version: 1,
      reservationId: id,
      partId: 8,
      kind: 'Document',
      owner: { userId: 'owner', identityProvider: 'aad' },
    }),
  )
  render(
    <MemoryRouter initialEntries={['/products/7/parts']}>
      <App />
    </MemoryRouter>,
  )
  await screen.findByRole('heading', { name: 'Parts' })
  if (visible)
    expect(
      await screen.findByRole('region', { name: 'Upload recovery' }),
    ).toHaveTextContent(id)
  else
    expect(
      screen.queryByRole('region', { name: 'Upload recovery' }),
    ).not.toBeInTheDocument()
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
  expect(!!screen.queryByRole('button', { name: 'Add part' })).toBe(canEdit)
  expect(!!screen.queryByRole('button', { name: 'Edit Seal' })).toBe(canEdit)
  expect(!!screen.queryByRole('button', { name: 'Delete Seal' })).toBe(canEdit)
})
