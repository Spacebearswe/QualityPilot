import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { UploadRecovery } from './UploadRecovery'

const owner = { userId: 'owner', identityProvider: 'aad' }
const id = 'a52298eb-863f-4d33-9672-41efb13bd4fa'
const item = {
  partId: 3,
  reservationId: id,
  kind: 'Document',
  status: 'Pending',
  attachmentId: null,
}
const ok = (payload: unknown) =>
  ({ ok: true, json: async () => payload }) as Response

beforeEach(() => localStorage.clear())
afterEach(() => vi.restoreAllMocks())

it('discovers and explicitly restores a lost record, then cancels it through the existing flow', async () => {
  const user = userEvent.setup()
  const fetchMock = vi
    .spyOn(window, 'fetch')
    .mockResolvedValueOnce(ok({ items: [item], nextOffset: null }))
    .mockResolvedValueOnce(ok({ ...item, status: 'Cancelled' }))
  render(
    <UploadRecovery
      owner={owner}
      reservedUploads
      parts={[{ id: 3, name: 'Seal' }]}
    />,
  )
  await user.selectOptions(screen.getByLabelText('Part from this product'), '3')
  await user.click(screen.getByRole('button', { name: 'Find reservations' }))
  expect(
    await screen.findByRole('button', {
      name: `Restore recovery record ${id}`,
    }),
  ).toBeInTheDocument()
  expect(localStorage.length).toBe(0)
  await user.click(
    screen.getByRole('button', { name: `Restore recovery record ${id}` }),
  )
  expect(screen.getByText('Already in browser recovery.')).toBeInTheDocument()
  expect(
    localStorage.getItem(`qualitypilot.upload-intent.v1.${id}`),
  ).not.toBeNull()
  await user.click(screen.getByRole('button', { name: `Cancel upload ${id}` }))
  await user.click(
    within(screen.getByRole('dialog')).getByRole('button', {
      name: 'Confirm cancellation',
    }),
  )
  expect(
    await screen.findByText('Cancelled. This reservation cannot complete.'),
  ).toBeInTheDocument()
  expect(fetchMock.mock.calls[0][0]).toBe(
    '/api/workflow/parts/3/upload-reservations?offset=0',
  )
  expect(fetchMock.mock.calls[1][1]?.method).toBe('DELETE')
})

it('loads the next page only when requested and warns that empty results are not conclusive', async () => {
  const user = userEvent.setup()
  const items = Array.from({ length: 50 }, (_, index) => ({
    ...item,
    reservationId: `a52298eb-863f-4d33-9672-${String(index).padStart(12, '0')}`,
  }))
  const fetchMock = vi
    .spyOn(window, 'fetch')
    .mockResolvedValueOnce(ok({ items, nextOffset: 50 }))
    .mockResolvedValueOnce(ok({ items: [], nextOffset: null }))
  render(<UploadRecovery owner={owner} reservedUploads />)
  await user.type(screen.getByRole('textbox', { name: 'Part ID' }), '3')
  await user.click(screen.getByRole('button', { name: 'Find reservations' }))
  expect(
    await screen.findByRole('button', { name: 'Next page' }),
  ).toBeInTheDocument()
  expect(fetchMock).toHaveBeenCalledTimes(1)
  await user.click(screen.getByRole('button', { name: 'Next page' }))
  expect(
    await screen.findByText('No reservations found on this page.'),
  ).toBeInTheDocument()
  expect(
    screen.getByText(/An empty list or pending status cannot prove/),
  ).toBeInTheDocument()
  expect(fetchMock.mock.calls[1][0]).toBe(
    '/api/workflow/parts/3/upload-reservations?offset=50',
  )
})

it('surfaces errors without restoring records and hides discovery when the flag is off', async () => {
  const user = userEvent.setup()
  vi.spyOn(window, 'fetch').mockResolvedValue({
    ok: false,
    status: 503,
  } as Response)
  const { rerender } = render(<UploadRecovery owner={owner} reservedUploads />)
  await user.type(screen.getByRole('textbox', { name: 'Part ID' }), '3')
  await user.click(screen.getByRole('button', { name: 'Find reservations' }))
  expect(await screen.findByRole('alert')).toHaveTextContent('503')
  expect(localStorage.length).toBe(0)
  rerender(<UploadRecovery owner={owner} />)
  expect(screen.queryByText('Find server reservations')).not.toBeInTheDocument()
})

it('clears discovered results when the signed-in user changes', async () => {
  const user = userEvent.setup()
  vi.spyOn(window, 'fetch').mockResolvedValue(
    ok({ items: [item], nextOffset: null }),
  )
  const { rerender } = render(<UploadRecovery owner={owner} reservedUploads />)
  await user.type(screen.getByRole('textbox', { name: 'Part ID' }), '3')
  await user.click(screen.getByRole('button', { name: 'Find reservations' }))
  expect(
    await screen.findByRole('button', {
      name: `Restore recovery record ${id}`,
    }),
  ).toBeInTheDocument()
  rerender(
    <UploadRecovery owner={{ ...owner, userId: 'other' }} reservedUploads />,
  )
  expect(
    screen.queryByRole('button', { name: `Restore recovery record ${id}` }),
  ).not.toBeInTheDocument()
})
