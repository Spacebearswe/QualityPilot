export interface Product {
  id: number
  name: string
  description: string
  manufacturer: string
  designation: string
  applicationDate: string
}

export type ProductDetails = Omit<Product, 'id'>

export type ProductEditor = { mode: 'create' } | { mode: 'edit'; id: number }
