import { afterEach, expect, it, vi } from 'vitest'
import { partsApi } from './partsApi'

afterEach(() => vi.unstubAllGlobals())

it('lists and creates parts under the product', async () => {
  const fetchMock = vi
    .fn()
    .mockResolvedValue({ ok: true, status: 200, json: async () => [] })
  vi.stubGlobal('fetch', fetchMock)
  await partsApi.listForProduct(7)
  await partsApi.createForProduct(7, {
    name: 'Seal',
    description: '',
    manufacturer: '',
    designation: '',
    applicationDate: '2025-01-01T00:00:00.000Z',
  })
  expect(fetchMock.mock.calls[0][0]).toBe('/api/products/7/parts')
  expect(fetchMock.mock.calls[1][0]).toBe('/api/products/7/parts')
  expect(fetchMock.mock.calls[1][1].method).toBe('POST')
})

it('updates and removes parts by id', async () => {
  const fetchMock = vi.fn().mockResolvedValue({ ok: true, status: 204 })
  vi.stubGlobal('fetch', fetchMock)
  await partsApi.update(3, {
    name: 'Seal',
    description: '',
    manufacturer: '',
    designation: '',
    applicationDate: '2025-01-01T00:00:00.000Z',
  })
  await partsApi.remove(3)
  expect(fetchMock.mock.calls[0][0]).toBe('/api/product-parts/3')
  expect(fetchMock.mock.calls[0][1].method).toBe('PUT')
  expect(fetchMock.mock.calls[1][1].method).toBe('DELETE')
})

it('throws the server message on failure', async () => {
  vi.stubGlobal(
    'fetch',
    vi.fn().mockResolvedValue({
      ok: false,
      status: 404,
      json: async () => ({ message: 'Not found' }),
    }),
  )
  await expect(partsApi.listForProduct(1)).rejects.toThrow('Not found')
})
