import type { Part, PartDetails } from '../types/part'
import type { Product } from '../types/product'

const apiOrigin = import.meta.env.VITE_API_ORIGIN ?? ''

async function request<T>(path: string, init?: RequestInit): Promise<T> {
  const response = await fetch(`${apiOrigin}/api${path}`, {
    headers: { 'Content-Type': 'application/json' },
    ...init,
  })
  if (!response.ok) {
    const body = await response.json().catch(() => null)
    throw new Error(body?.message ?? `Request failed (${response.status})`)
  }
  return response.status === 204 ? (undefined as T) : response.json()
}

export const partsApi = {
  listAll: () => request<Part[]>('/product-parts'),
  link: (id: number, productId: number) =>
    request<void>(`/product-parts/${id}/products/${productId}`, {
      method: 'PUT',
    }),
  listForProduct: (productId: number) =>
    request<Part[]>(`/products/${productId}/parts`),
  createForProduct: (productId: number, details: PartDetails) =>
    request<Part>(`/products/${productId}/parts`, {
      method: 'POST',
      body: JSON.stringify(details),
    }),
  update: (id: number, details: PartDetails) =>
    request<void>(`/product-parts/${id}`, {
      method: 'PUT',
      body: JSON.stringify(details),
    }),
  remove: (id: number) =>
    request<void>(`/product-parts/${id}`, { method: 'DELETE' }),
  productsOf: (id: number) =>
    request<Product[]>(`/product-parts/${id}/products`),
  unlink: (id: number, productId: number) =>
    request<void>(`/product-parts/${id}/products/${productId}`, {
      method: 'DELETE',
    }),
}
