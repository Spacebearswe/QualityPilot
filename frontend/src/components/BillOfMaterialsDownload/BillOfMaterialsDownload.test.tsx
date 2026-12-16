import { fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, expect, it, vi } from 'vitest'
import { BillOfMaterialsDownload } from './BillOfMaterialsDownload'

afterEach(() => {
  vi.restoreAllMocks()
  vi.unstubAllGlobals()
})

it('downloads a PDF for the selected product', async () => {
  const fetchMock = vi.fn().mockResolvedValue({
    ok: true,
    headers: new Headers({ 'Content-Type': 'application/pdf' }),
    blob: async () => new Blob(['pdf']),
  })
  vi.stubGlobal('fetch', fetchMock)
  const revoke = vi.fn()
  vi.stubGlobal('URL', {
    createObjectURL: () => 'blob:pdf',
    revokeObjectURL: revoke,
  })
  const click = vi
    .spyOn(HTMLAnchorElement.prototype, 'click')
    .mockImplementation(function (this: HTMLAnchorElement) {
      expect(this.download).toBe('bill-of-materials-7.pdf')
      expect(this.href).toBe('blob:pdf')
    })
  render(<BillOfMaterialsDownload productId={7} />)
  fireEvent.click(screen.getByRole('button', { name: 'Download BOM PDF' }))
  await waitFor(() => expect(click).toHaveBeenCalledOnce())
  expect(fetchMock.mock.calls[0][0]).toBe(
    '/api/products/7/bill-of-materials.pdf',
  )
  await waitFor(() => expect(revoke).toHaveBeenCalledWith('blob:pdf'), {
    timeout: 2000,
  })
})

it('reports download errors without saving an error page as a PDF', async () => {
  vi.stubGlobal(
    'fetch',
    vi.fn().mockResolvedValue({
      ok: true,
      headers: new Headers({ 'Content-Type': 'text/html' }),
    }),
  )
  const click = vi
    .spyOn(HTMLAnchorElement.prototype, 'click')
    .mockImplementation(() => {})
  render(<BillOfMaterialsDownload productId={7} />)
  fireEvent.click(screen.getByRole('button', { name: 'Download BOM PDF' }))
  expect(await screen.findByRole('alert')).toHaveTextContent(
    'The server did not return a PDF.',
  )
  expect(click).not.toHaveBeenCalled()
})

it('cancels the old request and allows a download after the product changes', async () => {
  const fetchMock = vi.fn().mockImplementation(
    (_url, options: RequestInit) =>
      new Promise((_resolve, reject) => {
        options.signal?.addEventListener('abort', () =>
          reject(new DOMException('Aborted', 'AbortError')),
        )
      }),
  )
  vi.stubGlobal('fetch', fetchMock)
  const { rerender } = render(<BillOfMaterialsDownload productId={7} />)
  fireEvent.click(screen.getByRole('button', { name: 'Download BOM PDF' }))
  expect(
    screen.getByRole('button', { name: 'Preparing PDF...' }),
  ).toBeDisabled()
  rerender(<BillOfMaterialsDownload productId={8} />)
  expect(fetchMock.mock.calls[0][1].signal.aborted).toBe(true)
  fireEvent.click(screen.getByRole('button', { name: 'Download BOM PDF' }))
  expect(fetchMock).toHaveBeenCalledTimes(2)
  expect(fetchMock.mock.calls[1][0]).toBe(
    '/api/products/8/bill-of-materials.pdf',
  )
})
