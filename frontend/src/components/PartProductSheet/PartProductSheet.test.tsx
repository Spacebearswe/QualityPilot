import { fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { partsApi } from '../../data/partsApi'
import { PartProductSheet } from './PartProductSheet'

vi.mock('../../data/partsApi', () => ({
  partsApi: {
    documents: vi.fn(),
    documentThumbnailUrl: (id: number) => `/api/documents/${id}/thumbnail`,
    documentContentUrl: (id: number) => `/api/documents/${id}/content`,
  },
}))

beforeEach(() => vi.resetAllMocks())
afterEach(() => {
  vi.restoreAllMocks()
  vi.unstubAllGlobals()
})

it('previews the newest unreplaced sheet and downloads its original with its filename', async () => {
  vi.mocked(partsApi.documents).mockResolvedValue([
    {
      id: 1,
      name: 'replaced.pdf',
      createdAt: '2026-03-01',
      replacedByDocumentId: 2,
    },
    {
      id: 2,
      name: 'old.pdf',
      createdAt: '2026-01-01',
      replacedByDocumentId: 0,
    },
    {
      id: 3,
      name: 'sheet.pdf',
      createdAt: '2026-02-01',
      replacedByDocumentId: 0,
    },
  ])
  const fetchMock = vi
    .fn()
    .mockResolvedValue({ ok: true, blob: async () => new Blob(['content']) })
  vi.stubGlobal('fetch', fetchMock)
  const create = vi
    .fn()
    .mockReturnValueOnce('blob:preview')
    .mockReturnValueOnce('blob:download')
  const revoke = vi.fn()
  vi.stubGlobal('URL', { createObjectURL: create, revokeObjectURL: revoke })
  const click = vi
    .spyOn(HTMLAnchorElement.prototype, 'click')
    .mockImplementation(function (this: HTMLAnchorElement) {
      expect(this.download).toBe('sheet.pdf')
      expect(this.href).toBe('blob:download')
    })
  const view = render(<PartProductSheet partId={7} />)
  expect(
    await screen.findByRole('img', { name: 'Preview of sheet.pdf' }),
  ).toHaveAttribute('src', 'blob:preview')
  expect(partsApi.documents).toHaveBeenCalledWith(7)
  expect(fetchMock.mock.calls[0][0]).toBe('/api/documents/3/thumbnail')
  fireEvent.click(
    screen.getByRole('button', { name: 'Download product sheet' }),
  )
  await waitFor(() => expect(click).toHaveBeenCalledTimes(1))
  expect(fetchMock.mock.calls[1][0]).toBe('/api/documents/3/content')
  view.unmount()
  expect(revoke).toHaveBeenCalledWith('blob:preview')
  await waitFor(() => expect(revoke).toHaveBeenCalledWith('blob:download'), {
    timeout: 2000,
  })
})

it('reports an unavailable thumbnail while allowing a download and reports download errors', async () => {
  vi.mocked(partsApi.documents).mockResolvedValue([
    {
      id: 9,
      name: 'sheet.txt',
      createdAt: '2026-01-01',
      replacedByDocumentId: 0,
    },
  ])
  vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ ok: false }))
  render(<PartProductSheet partId={7} />)
  expect(
    await screen.findByText('Product sheet thumbnail unavailable.'),
  ).toBeInTheDocument()
  fireEvent.click(
    screen.getByRole('button', { name: 'Download product sheet' }),
  )
  expect(
    await screen.findByText('Could not download the product sheet.'),
  ).toBeInTheDocument()
})

it('distinguishes no sheet from a failed document lookup', async () => {
  vi.mocked(partsApi.documents)
    .mockResolvedValueOnce([])
    .mockRejectedValueOnce(new Error('offline'))
  const view = render(<PartProductSheet partId={7} />)
  expect(
    await screen.findByText('No product sheet uploaded.'),
  ).toBeInTheDocument()
  view.rerender(<PartProductSheet partId={8} />)
  expect(await screen.findByRole('alert')).toHaveTextContent(
    'Could not load the product sheet.',
  )
  expect(
    screen.queryByRole('button', { name: 'Download product sheet' }),
  ).not.toBeInTheDocument()
})

it('does not show an older part when its delayed document request completes', async () => {
  let finish: (
    value: Awaited<ReturnType<typeof partsApi.documents>>,
  ) => void = () => {}
  vi.mocked(partsApi.documents)
    .mockImplementationOnce(
      () =>
        new Promise((resolve) => {
          finish = resolve
        }),
    )
    .mockResolvedValueOnce([])
  const view = render(<PartProductSheet partId={7} />)
  view.rerender(<PartProductSheet partId={8} />)
  expect(
    await screen.findByText('No product sheet uploaded.'),
  ).toBeInTheDocument()
  finish([
    {
      id: 2,
      name: 'old.pdf',
      createdAt: '2026-01-01',
      replacedByDocumentId: 0,
    },
  ])
  await waitFor(() =>
    expect(screen.queryByText('old.pdf')).not.toBeInTheDocument(),
  )
})
