import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { UploadRecovery } from './UploadRecovery'

const owner = { userId: 'owner', identityProvider: 'aad' }
const id = 'a52298eb-863f-4d33-9672-41efb13bd4fa'
const otherId = 'b52298eb-863f-4d33-9672-41efb13bd4fa'
const key = (value: string) => `qualitypilot.upload-intent.v1.${value}`
const record = (reservationId: string, userId = 'owner') => ({
  version: 1,
  reservationId,
  partId: 3,
  kind: 'Document',
  owner: { ...owner, userId },
})
const response = (status: string, attachmentId: number | null = null) => ({
  ok: true,
  json: async () => ({
    partId: 3,
    reservationId: id,
    kind: 'Document',
    status,
    attachmentId,
  }),
})

beforeEach(() => localStorage.clear())
afterEach(() => vi.restoreAllMocks())

it('filters by exact user and provider and checks pending state without retrying upload', async () => {
  const user = userEvent.setup()
  localStorage.setItem(key(id), JSON.stringify(record(id)))
  localStorage.setItem(key(otherId), JSON.stringify(record(otherId, 'another')))
  const fetchMock = vi
    .spyOn(window, 'fetch')
    .mockResolvedValue(response('Pending') as Response)
  render(<UploadRecovery owner={owner} />)
  expect(await screen.findByText(new RegExp(id))).toBeInTheDocument()
  expect(screen.queryByText(new RegExp(otherId))).not.toBeInTheDocument()
  expect(fetchMock).not.toHaveBeenCalled()
  await user.click(screen.getByRole('button', { name: `Check status ${id}` }))
  expect(
    await screen.findByText(/Pending\. A delayed request may still complete/),
  ).toBeInTheDocument()
  expect(fetchMock).toHaveBeenCalledTimes(1)
  expect(fetchMock.mock.calls[0][1]?.method).toBe('GET')
})

it('requires confirmation and displays a cancellation tombstone', async () => {
  const user = userEvent.setup()
  localStorage.setItem(key(id), JSON.stringify(record(id)))
  const fetchMock = vi
    .spyOn(window, 'fetch')
    .mockResolvedValue(response('Cancelled') as Response)
  render(<UploadRecovery owner={owner} />)
  await user.click(
    await screen.findByRole('button', { name: `Cancel upload ${id}` }),
  )
  const dialog = screen.getByRole('dialog')
  expect(
    within(dialog).getByText(
      /does not cancel other reservations or legacy uploads/,
    ),
  ).toBeInTheDocument()
  expect(fetchMock).not.toHaveBeenCalled()
  await user.click(within(dialog).getByRole('button', { name: 'Keep upload' }))
  expect(fetchMock).not.toHaveBeenCalled()
  await user.click(
    await screen.findByRole('button', { name: `Cancel upload ${id}` }),
  )
  await user.click(
    within(screen.getByRole('dialog')).getByRole('button', {
      name: 'Confirm cancellation',
    }),
  )
  expect(
    await screen.findByText('Cancelled. This reservation cannot complete.'),
  ).toBeInTheDocument()
  expect(fetchMock.mock.calls[0][1]?.method).toBe('DELETE')
  expect(localStorage.getItem(key(id))).not.toBeNull()
})

it('treats a failed status lookup as uncertain and preserves the record', async () => {
  const user = userEvent.setup()
  localStorage.setItem(key(id), JSON.stringify(record(id)))
  vi.spyOn(window, 'fetch').mockResolvedValue({
    ok: false,
    status: 404,
  } as Response)
  render(<UploadRecovery owner={owner} />)
  await user.click(
    await screen.findByRole('button', { name: `Check status ${id}` }),
  )
  expect(await screen.findByRole('alert')).toHaveTextContent('404')
  expect(screen.getByRole('alert')).toHaveTextContent(
    'does not prove a delayed request has stopped',
  )
  expect(screen.getByRole('alert')).toHaveTextContent(
    'Do not assume the upload is safe to retry',
  )
  expect(
    screen.getByText('Status not checked or uncertain.'),
  ).toBeInTheDocument()
  expect(localStorage.getItem(key(id))).not.toBeNull()
})

it('leaves a cancellation conflict uncertain until status is checked', async () => {
  const user = userEvent.setup()
  localStorage.setItem(key(id), JSON.stringify(record(id)))
  vi.spyOn(window, 'fetch')
    .mockResolvedValueOnce({ ok: false, status: 409 } as Response)
    .mockResolvedValueOnce(response('Completed', 12) as Response)
  render(<UploadRecovery owner={owner} />)
  await user.click(screen.getByRole('button', { name: `Cancel upload ${id}` }))
  await user.click(
    within(screen.getByRole('dialog')).getByRole('button', {
      name: 'Confirm cancellation',
    }),
  )
  expect(await screen.findByRole('alert')).toHaveTextContent('409')
  expect(
    screen.getByText('Status not checked or uncertain.'),
  ).toBeInTheDocument()
  await user.click(
    await screen.findByRole('button', { name: `Check status ${id}` }),
  )
  expect(
    await screen.findByText(/Completed as attachment 12/),
  ).toBeInTheDocument()
  expect(localStorage.getItem(key(id))).not.toBeNull()
})

it('shows completed as a point-in-time result and does not cancel it', async () => {
  const user = userEvent.setup()
  localStorage.setItem(key(id), JSON.stringify(record(id)))
  vi.spyOn(window, 'fetch').mockResolvedValue(
    response('Completed', 12) as Response,
  )
  render(<UploadRecovery owner={owner} />)
  await user.click(
    await screen.findByRole('button', { name: `Check status ${id}` }),
  )
  expect(
    await screen.findByText(
      /Completed as attachment 12\. Its current contents may have changed/,
    ),
  ).toBeInTheDocument()
  expect(
    screen.getByRole('button', { name: `Cancel upload ${id}` }),
  ).toBeDisabled()
})

it('switches records when the signed-in identity changes', () => {
  localStorage.setItem(key(id), JSON.stringify(record(id)))
  localStorage.setItem(key(otherId), JSON.stringify(record(otherId, 'another')))
  const { rerender } = render(<UploadRecovery owner={owner} />)
  expect(screen.getByText(new RegExp(id))).toBeInTheDocument()
  rerender(<UploadRecovery owner={{ ...owner, userId: 'another' }} />)
  expect(screen.queryByText(new RegExp(id))).not.toBeInTheDocument()
  expect(screen.getByText(new RegExp(otherId))).toBeInTheDocument()
})

it('fails closed on unavailable identity or corrupt storage', async () => {
  const { rerender } = render(<UploadRecovery owner={null} />)
  expect(screen.getByRole('alert')).toHaveTextContent(
    'no complete user identity',
  )
  localStorage.setItem(key(id), '{')
  rerender(<UploadRecovery owner={owner} />)
  expect(await screen.findByRole('alert')).toHaveTextContent('invalid')
  expect(
    screen.queryByRole('button', { name: /Cancel upload/ }),
  ).not.toBeInTheDocument()
})
