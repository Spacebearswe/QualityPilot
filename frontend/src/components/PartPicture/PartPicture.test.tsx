import { render, screen, waitFor } from '@testing-library/react'
import { afterEach, expect, it, vi } from 'vitest'
import { partsApi } from '../../data/partsApi'
import { PartPicture } from './PartPicture'

vi.mock('../../data/partsApi', () => ({
  partsApi: {
    pictures: vi.fn(),
    pictureUrl: vi.fn((id: number) => `/api/pictures/${id}/content`),
  },
}))
afterEach(() => {
  vi.unstubAllGlobals()
})

it('loads the newest unreplaced saved picture and releases the object URL', async () => {
  vi.mocked(partsApi.pictures).mockResolvedValue([
    { id: 1, name: 'old', createdAt: '2025-01-01', replacedByPictureId: 2 },
    {
      id: 2,
      name: 'new.jpg',
      createdAt: '2026-01-01',
      replacedByPictureId: 0,
    },
  ])
  const fetchMock = vi
    .fn()
    .mockResolvedValue({ ok: true, blob: async () => new Blob(['image']) })
  vi.stubGlobal('fetch', fetchMock)
  const create = vi.fn().mockReturnValue('blob:test')
  const revoke = vi.fn()
  vi.stubGlobal('URL', { createObjectURL: create, revokeObjectURL: revoke })
  const view = render(<PartPicture partId={7} />)
  expect(await screen.findByRole('img', { name: 'new.jpg' })).toHaveAttribute(
    'src',
    'blob:test',
  )
  expect(partsApi.pictures).toHaveBeenCalledWith(7)
  expect(fetchMock.mock.calls[0][0]).toBe('/api/pictures/2/content')
  view.unmount()
  expect(revoke).toHaveBeenCalledWith('blob:test')
})

it('shows empty and failed picture states', async () => {
  vi.mocked(partsApi.pictures)
    .mockResolvedValueOnce([])
    .mockRejectedValueOnce(new Error('unavailable'))
  const view = render(<PartPicture partId={7} />)
  expect(await screen.findByText('No picture uploaded.')).toBeInTheDocument()
  view.unmount()
  render(<PartPicture partId={8} />)
  await waitFor(() =>
    expect(screen.getByRole('alert')).toHaveTextContent(
      'Could not load the part picture.',
    ),
  )
})
