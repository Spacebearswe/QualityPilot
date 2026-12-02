import { afterEach, describe, expect, it, vi } from 'vitest'
import { productsApi } from './productsApi'

const details = {
  name: 'Valve',
  description: 'Control valve',
  manufacturer: 'Acme',
  designation: 'V1',
  applicationDate: '2025-03-15T10:30:00.000Z',
}

afterEach(() => vi.unstubAllGlobals())

describe('productsApi', () => {
  it('sends product details as JSON when creating', async () => {
    const product = { id: 7, ...details }
    const fetch = vi
      .fn()
      .mockResolvedValue(new Response(JSON.stringify(product), { status: 201 }))
    vi.stubGlobal('fetch', fetch)

    await expect(productsApi.create(details)).resolves.toEqual(product)
    expect(fetch).toHaveBeenCalledWith(
      expect.stringMatching(/\/api\/products$/),
      {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(details),
      },
    )
  })

  it('handles empty successful responses for updates and deletes', async () => {
    const fetch = vi
      .fn()
      .mockImplementation(async () => new Response(null, { status: 204 }))
    vi.stubGlobal('fetch', fetch)

    await expect(productsApi.update(7, details)).resolves.toBeUndefined()
    await expect(productsApi.remove(7)).resolves.toBeUndefined()
    expect(fetch).toHaveBeenNthCalledWith(
      1,
      expect.stringMatching(/\/api\/products\/7$/),
      {
        method: 'PUT',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(details),
      },
    )
    expect(fetch).toHaveBeenNthCalledWith(
      2,
      expect.stringMatching(/\/api\/products\/7$/),
      {
        method: 'DELETE',
        headers: { 'Content-Type': 'application/json' },
      },
    )
  })

  it('surfaces server error messages and status fallback', async () => {
    const fetch = vi
      .fn()
      .mockResolvedValueOnce(
        new Response(JSON.stringify({ message: 'Unavailable' }), {
          status: 503,
        }),
      )
      .mockResolvedValueOnce(new Response('not json', { status: 500 }))
    vi.stubGlobal('fetch', fetch)

    await expect(productsApi.list()).rejects.toThrow('Unavailable')
    await expect(productsApi.list()).rejects.toThrow('Request failed (500)')
  })
})
