import { useEffect, useState } from 'react'
import { productsApi } from '../data/productsApi'
import type { Product, ProductDetails, ProductEditor } from '../types/product'

function errorMessage(error: unknown): string {
  return error instanceof Error
    ? error.message
    : 'An unexpected error occurred.'
}

export function useProducts() {
  const [products, setProducts] = useState<Product[]>([])
  const [error, setError] = useState<string | null>(null)
  const [loading, setLoading] = useState(true)
  const [loadFailed, setLoadFailed] = useState(false)
  const [loadAttempt, setLoadAttempt] = useState(0)
  const [saving, setSaving] = useState(false)

  useEffect(() => {
    let active = true
    productsApi
      .list()
      .then((items) => {
        if (active) setProducts(items)
      })
      .catch((reason: unknown) => {
        if (active) {
          setLoadFailed(true)
          setError(errorMessage(reason))
        }
      })
      .finally(() => {
        if (active) setLoading(false)
      })
    return () => {
      active = false
    }
  }, [loadAttempt])

  const retry = () => {
    setError(null)
    setLoadFailed(false)
    setLoading(true)
    setLoadAttempt((attempt) => attempt + 1)
  }

  const save = async (
    editor: ProductEditor,
    form: ProductDetails,
  ): Promise<boolean> => {
    setSaving(true)
    setError(null)
    const normalized = {
      ...form,
      description: form.description.trim(),
      manufacturer: form.manufacturer.trim(),
      designation: form.designation.trim(),
    }
    try {
      if (editor.mode === 'create') {
        const product = await productsApi.create(normalized)
        setProducts((current) => [...current, product])
      } else {
        await productsApi.update(editor.id, normalized)
        setProducts((current) =>
          current.map((product) =>
            product.id === editor.id
              ? { id: editor.id, ...normalized }
              : product,
          ),
        )
      }
      return true
    } catch (reason: unknown) {
      setError(errorMessage(reason))
      return false
    } finally {
      setSaving(false)
    }
  }

  const remove = async (product: Product): Promise<boolean> => {
    if (!window.confirm(`Delete ${product.name}?`)) return false
    setSaving(true)
    setError(null)
    try {
      await productsApi.remove(product.id)
      setProducts((current) => current.filter((item) => item.id !== product.id))
      return true
    } catch (reason: unknown) {
      setError(errorMessage(reason))
      return false
    } finally {
      setSaving(false)
    }
  }

  return {
    products,
    error,
    setError,
    loading,
    loadFailed,
    saving,
    retry,
    save,
    remove,
  }
}
