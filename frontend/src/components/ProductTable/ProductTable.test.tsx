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
