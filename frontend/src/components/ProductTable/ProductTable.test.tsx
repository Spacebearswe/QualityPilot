import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { expect, it, vi } from 'vitest'
import type { Product } from '../../types/product'
import { ProductTable } from './ProductTable'

it('shows product details and forwards edit and delete actions', async () => {
  const user = userEvent.setup()
  const product: Product = {
    id: 1,
    name: 'Pump',
    description: 'Water pump',
    manufacturer: 'Acme',
    designation: 'P1',
    applicationDate: '2025-01-01T00:00:00Z',
  }
  const onEdit = vi.fn()
  const onRemove = vi.fn()
  render(
    <ProductTable
      products={[product]}
      editor={{ mode: 'edit', id: 1 }}
      loading={false}
      loadFailed={false}
      saving={false}
      onRetry={vi.fn()}
      onEdit={onEdit}
      onRemove={onRemove}
    />,
  )
  const row = screen.getByRole('cell', { name: 'Pump' }).closest('tr')
  expect(row).toHaveClass('Mui-selected')
  expect(row).toHaveTextContent('Acme')
  expect(row).toHaveTextContent('P1')
  await user.click(
    within(screen.getByRole('table', { name: 'Products' })).getByRole(
      'button',
      { name: 'Edit Pump' },
    ),
  )
  await user.click(screen.getByRole('button', { name: 'Delete Pump' }))
  expect(onEdit).toHaveBeenCalledWith(product)
  expect(onRemove).toHaveBeenCalledWith(product)
})

it('provides a keyboard-focusable scrolling region with sticky table headings', () => {
  render(
    <ProductTable
      products={[]}
      editor={null}
      loading={false}
      loadFailed={false}
      saving={false}
      onRetry={vi.fn()}
      onEdit={vi.fn()}
      onRemove={vi.fn()}
    />,
  )

  const region = screen.getByRole('region', { name: 'Products table' })
  expect(region).toHaveAttribute('tabindex', '0')
  expect(region).toHaveStyle({ overflow: 'auto', minHeight: '0' })
  expect(within(region).getByRole('table', { name: 'Products' })).toHaveClass(
    'MuiTable-stickyHeader',
  )
  expect(within(region).getByText('No products found.')).toBeInTheDocument()
})

it('shows Select only when a select handler is given and does not call edit', async () => {
  const user = userEvent.setup()
  const product: Product = {
    id: 1,
    name: 'Pump',
    description: '',
    manufacturer: '',
    designation: '',
    applicationDate: '2025-01-01T00:00:00Z',
  }
  const props = {
    products: [product],
    editor: null,
    loading: false,
    loadFailed: false,
    saving: false,
    onRetry: vi.fn(),
    onEdit: vi.fn(),
    onRemove: vi.fn(),
  }
  const { rerender } = render(<ProductTable {...props} />)
  expect(
    screen.queryByRole('button', { name: 'Select Pump' }),
  ).not.toBeInTheDocument()
  const onSelect = vi.fn()
  rerender(<ProductTable {...props} onSelect={onSelect} />)
  await user.click(screen.getByRole('button', { name: 'Select Pump' }))
  expect(onSelect).toHaveBeenCalledWith(product)
  expect(props.onEdit).not.toHaveBeenCalled()
})

it('sorts all product data columns in both directions without changing the input', async () => {
  const user = userEvent.setup()
  const products: Product[] = [
    {
      id: 1,
      name: 'Valve',
      manufacturer: 'Zeta',
      designation: 'P2',
      description: '',
      applicationDate: '',
    },
    {
      id: 2,
      name: 'Axle',
      manufacturer: 'Acme',
      designation: 'P10',
      description: '',
      applicationDate: '',
    },
    {
      id: 3,
      name: 'Bolt',
      manufacturer: 'Beta',
      designation: 'P1',
      description: '',
      applicationDate: '',
    },
  ]
  render(
    <ProductTable
      products={products}
      editor={null}
      loading={false}
      loadFailed={false}
      saving={false}
      onRetry={vi.fn()}
      onEdit={vi.fn()}
      onRemove={vi.fn()}
    />,
  )
  const table = screen.getByRole('table', { name: 'Products' })
  const names = () =>
    within(table)
      .getAllByRole('row')
      .slice(1)
      .map((row) => within(row).getAllByRole('cell')[0].textContent)
  const heading = (name: string) => within(table).getByRole('button', { name })
  for (const name of ['Name', 'Manufacturer', 'Designation']) {
    const icon = heading(name).querySelector('.MuiTableSortLabel-icon')
    expect(icon).toBeVisible()
    expect(icon).toHaveStyle({ opacity: '1' })
  }
  expect(names()).toEqual(['Axle', 'Bolt', 'Valve'])
  expect(
    within(table).getByRole('columnheader', { name: 'Name' }),
  ).toHaveAttribute('aria-sort', 'ascending')
  await user.click(heading('Name'))
  expect(names()).toEqual(['Valve', 'Bolt', 'Axle'])
  expect(
    within(table).getByRole('columnheader', { name: 'Name' }),
  ).toHaveAttribute('aria-sort', 'descending')
  await user.click(heading('Manufacturer'))
  expect(names()).toEqual(['Axle', 'Bolt', 'Valve'])
  await user.click(heading('Manufacturer'))
  expect(names()).toEqual(['Valve', 'Bolt', 'Axle'])
  await user.click(heading('Designation'))
  expect(names()).toEqual(['Bolt', 'Valve', 'Axle'])
  await user.click(heading('Designation'))
  expect(names()).toEqual(['Axle', 'Valve', 'Bolt'])
  expect(products.map((product) => product.name)).toEqual([
    'Valve',
    'Axle',
    'Bolt',
  ])
})
