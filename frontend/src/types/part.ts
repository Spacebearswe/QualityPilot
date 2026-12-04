import type { Product, ProductDetails } from './product'

// A part has the same fields as a product; it is always linked to a product.
export type Part = Product

export type PartDetails = ProductDetails
