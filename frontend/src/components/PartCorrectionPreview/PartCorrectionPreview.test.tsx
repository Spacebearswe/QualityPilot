import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, expect, it, vi } from 'vitest'
import { installCorrectionTestLocks } from '../../data/testCorrectionLocks'
import { PartCorrectionPreview } from './PartCorrectionPreview'

const preparation = {
  partId: 7,
  details: {
    name: 'Valve',
    description: 'Old',
    manufacturer: 'Maker',
    designation: 'A',
    applicationDate: '2026-01-02T03:04:05.1234567',
  },
  products: [
    { id: 2, name: 'First' },
    { id: 4, name: 'Second' },
  ],
  contentToken: 'v1:' + 'A'.repeat(64),
  submissionId: null,
  rowVersion: null,
}
const owner = { userId: 'owner', identityProvider: 'aad', userDetails: 'Admin' }
const operation = 'a52298eb-863f-4d33-9672-41efb13bd4fa'
const intentKey = `qualitypilot.part-correction-intent.v1.${operation}`

afterEach(() => {
  localStorage.clear()
  vi.restoreAllMocks()
  vi.unstubAllGlobals()
  vi.unstubAllEnvs()
})

it('previews a shared part without saving, and confirms before discarding changes', async () => {
  const fetchMock = vi
    .fn()
    .mockResolvedValue({ ok: true, json: async () => preparation })
  vi.stubGlobal('fetch', fetchMock)
  const confirm = vi
    .spyOn(window, 'confirm')
    .mockReturnValueOnce(false)
    .mockReturnValueOnce(true)
  const user = userEvent.setup()
  render(<PartCorrectionPreview partId={7} />)
  expect(fetchMock).not.toHaveBeenCalled()
  await user.click(
    screen.getByRole('button', { name: 'Open correction preview' }),
  )
  const region = screen.getByRole('region', {
    name: 'Administrator part correction preview',
  })
  expect(
    await within(region).findByDisplayValue('2026-01-02T03:04:05.1234567'),
  ).toBeInTheDocument()
  expect(within(region).getByText(/This part is shared/)).toBeInTheDocument()
  expect(within(region).getByText('First (ID 2)')).toBeInTheDocument()
  expect(within(region).getByText('Second (ID 4)')).toBeInTheDocument()
  expect(
    within(region).getByText(/Preview changes are unsaved/),
  ).toBeInTheDocument()
  expect(
    within(region).getByRole('button', { name: 'Save correction' }),
  ).toBeDisabled()
  await user.clear(
    within(region).getByRole('textbox', { name: 'Preview name' }),
  )
  await user.type(
    within(region).getByRole('textbox', { name: 'Preview name' }),
    'Updated',
  )
  await user.click(
    within(region).getByRole('button', { name: 'Close correction preview' }),
  )
  expect(within(region).getByDisplayValue('Updated')).toBeInTheDocument()
  await user.click(
    within(region).getByRole('button', { name: 'Close correction preview' }),
  )
  expect(within(region).queryByDisplayValue('Updated')).not.toBeInTheDocument()
  expect(confirm).toHaveBeenCalledTimes(2)
  expect(fetchMock).toHaveBeenCalledTimes(1)
  expect(fetchMock.mock.calls[0][1].method).toBe('GET')
})

it('saves a corrected copy for only the confirmed product after persisting recovery intent', async () => {
  vi.stubEnv('VITE_PART_CORRECTION_WRITES', 'true')
  vi.stubEnv('VITE_PART_CORRECTION_RECOVERY', 'true')
  installCorrectionTestLocks()
  vi.spyOn(crypto, 'randomUUID').mockReturnValue(operation)
  vi.spyOn(window, 'confirm').mockReturnValue(true)
  const fetchMock = vi
    .fn()
    .mockImplementation(async (_url: string, init?: RequestInit) => {
      if (init?.method === 'GET')
        return { ok: true, json: async () => preparation }
      expect(localStorage.getItem(intentKey)).not.toBeNull()
      return {
        ok: true,
        json: async () => ({
          sourcePartId: 7,
          productId: 4,
          partId: 19,
          operationId: operation,
        }),
      }
    })
  vi.stubGlobal('fetch', fetchMock)
  const onOperationCompleted = vi.fn()
  const user = userEvent.setup()
  render(
    <PartCorrectionPreview
      partId={7}
      owner={owner}
      onOperationCompleted={onOperationCompleted}
    />,
  )
  await user.click(
    screen.getByRole('button', { name: 'Open correction preview' }),
  )
  const region = screen.getByRole('region', {
    name: 'Administrator part correction preview',
  })
  await within(region).findByDisplayValue('Valve')
  await user.type(
    within(region).getByRole('textbox', { name: 'Preview correction reason' }),
    ' Fix typo ',
  )
  await user.click(
    within(region).getByRole('radio', {
      name: /Create a corrected, unsubmitted copy/,
    }),
  )
  await user.click(within(region).getByRole('radio', { name: 'Second (ID 4)' }))
  await user.click(
    within(region).getByRole('checkbox', { name: /I acknowledge/ }),
  )
  await user.click(
    within(region).getByRole('button', { name: 'Save correction' }),
  )

  expect(window.confirm).toHaveBeenCalledWith(
    expect.stringContaining('Second (ID 4) only'),
  )
  expect(fetchMock).toHaveBeenCalledTimes(2)
  expect(fetchMock.mock.calls[1][0]).toBe(
    `/api/corrections/admin/parts/7/products/4/copies/${operation}`,
  )
  expect(fetchMock.mock.calls[1][1].body).toBe(
    JSON.stringify({
      details: preparation.details,
      expectedContentToken: preparation.contentToken,
      expectedSubmissionId: null,
      expectedRowVersion: null,
      expectedProductIds: [2, 4],
      reason: 'Fix typo',
      acknowledgeUnreviewedDetails: true,
    }),
  )
  const saved = JSON.parse(localStorage.getItem(intentKey)!)
  expect(saved).toMatchObject({ kind: 'copy', partId: 7, productId: 4 })
  expect(
    await within(region).findByText(/Copy operation committed/),
  ).toBeInTheDocument()
  expect(onOperationCompleted).toHaveBeenCalledTimes(1)
})

it('saves a shared correction to every confirmed product using the correction route', async () => {
  vi.stubEnv('VITE_PART_CORRECTION_WRITES', 'true')
  vi.stubEnv('VITE_PART_CORRECTION_RECOVERY', 'true')
  installCorrectionTestLocks()
  vi.spyOn(crypto, 'randomUUID').mockReturnValue(operation)
  vi.spyOn(window, 'confirm').mockReturnValue(true)
  const fetchMock = vi
    .fn()
    .mockResolvedValueOnce({ ok: true, json: async () => preparation })
    .mockImplementationOnce(async (url: string, init?: RequestInit) => {
      expect(url).toBe(`/api/corrections/admin/parts/7/operations/${operation}`)
      expect(localStorage.getItem(intentKey)).not.toBeNull()
      expect(init?.method).toBe('PUT')
      return {
        ok: true,
        json: async () => ({ partId: 7, operationId: operation }),
      }
    })
  vi.stubGlobal('fetch', fetchMock)
  const user = userEvent.setup()
  render(<PartCorrectionPreview partId={7} owner={owner} />)
  await user.click(
    screen.getByRole('button', { name: 'Open correction preview' }),
  )
  const region = screen.getByRole('region', {
    name: 'Administrator part correction preview',
  })
  await within(region).findByDisplayValue('Valve')
  await user.type(
    within(region).getByRole('textbox', { name: 'Preview correction reason' }),
    ' Shared fix ',
  )
  await user.click(
    within(region).getByRole('checkbox', { name: /I acknowledge/ }),
  )
  await user.click(
    within(region).getByRole('button', { name: 'Save correction' }),
  )
  expect(window.confirm).toHaveBeenCalledWith(
    expect.stringContaining('First (ID 2), Second (ID 4)'),
  )
  expect(JSON.parse(localStorage.getItem(intentKey)!).kind).toBeUndefined()
  expect(
    await within(region).findByText(/Shared correction committed/),
  ).toBeInTheDocument()
})

it('shows preparation errors and retries without writing', async () => {
  const fetchMock = vi
    .fn()
    .mockResolvedValueOnce({ ok: false, status: 503 })
    .mockResolvedValueOnce({ ok: true, json: async () => preparation })
  vi.stubGlobal('fetch', fetchMock)
  const user = userEvent.setup()
  render(<PartCorrectionPreview partId={7} />)
  await user.click(
    screen.getByRole('button', { name: 'Open correction preview' }),
  )
  expect(
    await screen.findByText(/Could not load correction preparation \(503\)/),
  ).toBeInTheDocument()
  await user.click(screen.getByRole('button', { name: 'Retry preparation' }))
  expect(await screen.findByDisplayValue('Valve')).toBeInTheDocument()
  expect(fetchMock).toHaveBeenCalledTimes(2)
  expect(fetchMock.mock.calls.every((call) => call[1].method === 'GET')).toBe(
    true,
  )
})

it('aborts the baseline request when the preview closes', async () => {
  const fetchMock = vi.fn().mockImplementation(() => new Promise(() => {}))
  vi.stubGlobal('fetch', fetchMock)
  const user = userEvent.setup()
  render(<PartCorrectionPreview partId={7} />)
  await user.click(
    screen.getByRole('button', { name: 'Open correction preview' }),
  )
  const signal: AbortSignal = fetchMock.mock.calls[0][1].signal
  expect(signal.aborted).toBe(false)
  await user.click(
    screen.getByRole('button', { name: 'Close correction preview' }),
  )
  expect(signal.aborted).toBe(true)
})
