import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { expect, it, vi } from 'vitest'
import type { WorkflowSubmission } from '../../data/partsApi'
import type { PartApprovalState } from '../ApprovalStatus/approvalUtils'
import { ProductTable } from './ProductTable'

const part = (
  id: number,
  name: string,
  manufacturer: string,
  designation: string,
) => ({
  id,
  name,
  manufacturer,
  designation,
  description: '',
  applicationDate: '2026-01-01T00:00:00Z',
})
const parts = [
  part(1, 'Valve', 'Zeta', 'B'),
  part(2, 'Axle', 'Acme', 'C'),
  part(3, 'Bolt', 'Beta', 'A'),
]
function submission(status: string): WorkflowSubmission {
  return {
    submissionId: 'id',
    partId: 1,
    isCurrent: true,
    rowVersion: '',
    isPartLocked: false,
    isUsable: false,
    steps: ['applied', 'technical', 'environmental'].map((key) => ({
      key,
      name: key,
      status,
      reviewerRoles: [],
      locksPartWhenApproved: false,
    })),
  }
}
const approvals: Record<number, PartApprovalState> = {
  1: { kind: 'loaded', submission: submission('Ok') },
  2: { kind: 'loaded', submission: submission('Stop') },
  3: { kind: 'loaded', submission: null },
}

it('sorts each part data column in both directions and displays actual approval steps', async () => {
  const user = userEvent.setup()
  render(
    <ProductTable
      label="Parts"
      products={parts}
      approvals={approvals}
      editor={null}
      loading={false}
      loadFailed={false}
      saving={false}
      onRetry={vi.fn()}
      onEdit={vi.fn()}
      onRemove={vi.fn()}
    />,
  )
  const table = screen.getByRole('table', { name: 'Parts' })
  for (const name of [
    'Name',
    'Manufacturer',
    'Designation',
    'Approval status',
  ]) {
    const icon = within(table)
      .getByRole('button', { name })
      .querySelector('.MuiTableSortLabel-icon')
    expect(icon).toBeVisible()
    expect(icon).toHaveStyle({ opacity: '1' })
  }
  const names = () =>
    within(table)
      .getAllByRole('row')
      .slice(1)
      .map((row) => within(row).getAllByRole('cell')[0].textContent)
  expect(names()).toEqual(['Axle', 'Bolt', 'Valve'])
  await user.click(within(table).getByRole('button', { name: 'Name' }))
  expect(names()).toEqual(['Valve', 'Bolt', 'Axle'])
  await user.click(within(table).getByRole('button', { name: 'Manufacturer' }))
  expect(names()).toEqual(['Axle', 'Bolt', 'Valve'])
  await user.click(within(table).getByRole('button', { name: 'Manufacturer' }))
  expect(names()).toEqual(['Valve', 'Bolt', 'Axle'])
  await user.click(within(table).getByRole('button', { name: 'Designation' }))
  expect(names()).toEqual(['Bolt', 'Valve', 'Axle'])
  await user.click(within(table).getByRole('button', { name: 'Designation' }))
  expect(names()).toEqual(['Axle', 'Valve', 'Bolt'])
  await user.click(
    within(table).getByRole('button', { name: 'Approval status' }),
  )
  expect(names()).toEqual(['Axle', 'Bolt', 'Valve'])
  await user.click(
    within(table).getByRole('button', { name: 'Approval status' }),
  )
  expect(names()).toEqual(['Valve', 'Bolt', 'Axle'])
  expect(within(table).getAllByRole('img', { name: /Applied:/ })).toHaveLength(
    3,
  )
  expect(
    within(table).getByRole('img', { name: 'Technical: Stop' }),
  ).toBeInTheDocument()
  expect(
    within(table).getByRole('img', { name: 'Environment: Not submitted' }),
  ).toBeInTheDocument()
})

it('keeps unavailable approval results last in either direction', async () => {
  const user = userEvent.setup()
  render(
    <ProductTable
      label="Bill of materials"
      products={parts}
      approvals={{ ...approvals, 1: { kind: 'error' } }}
      editor={null}
      loading={false}
      loadFailed={false}
      saving={false}
      onRetry={vi.fn()}
      onEdit={vi.fn()}
      onRemove={vi.fn()}
      showActions={false}
    />,
  )
  const table = screen.getByRole('table', { name: 'Bill of materials' })
  const names = () =>
    within(table)
      .getAllByRole('row')
      .slice(1)
      .map((row) => within(row).getAllByRole('cell')[0].textContent)
  await user.click(
    within(table).getByRole('button', { name: 'Approval status' }),
  )
  expect(names()).toEqual(['Axle', 'Bolt', 'Valve'])
  await user.click(
    within(table).getByRole('button', { name: 'Approval status' }),
  )
  expect(names()).toEqual(['Bolt', 'Axle', 'Valve'])
  expect(within(table).queryByText('Actions')).not.toBeInTheDocument()
})
