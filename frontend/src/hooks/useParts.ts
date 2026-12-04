import { useEffect, useState } from 'react'
import { partsApi } from '../data/partsApi'
import { productsApi } from '../data/productsApi'
import type { Part, PartDetails } from '../types/part'
import type { Product, ProductEditor } from '../types/product'

export type PendingRemoval = { part: Part; otherProducts: Product[] }

function errorMessage(error: unknown): string {
  return error instanceof Error
    ? error.message
    : 'An unexpected error occurred.'
}

export function useParts(productId: number) {
  const [productName, setProductName] = useState<string | null>(null)
  const [parts, setParts] = useState<Part[]>([])
  const [error, setError] = useState<string | null>(null)
  const [loading, setLoading] = useState(true)
  const [loadFailed, setLoadFailed] = useState(false)
  const [loadAttempt, setLoadAttempt] = useState(0)
  const [saving, setSaving] = useState(false)
  const [pendingRemoval, setPendingRemoval] = useState<PendingRemoval | null>(
    null,
  )

  useEffect(() => {
    let active = true
    Promise.all([
      productsApi.get(productId),
      partsApi.listForProduct(productId),
    ])
      .then(([product, items]) => {
        if (!active) return
        setProductName(product.name)
        setParts(items)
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
  }, [productId, loadAttempt])

  const retry = () => {
    setError(null)
    setLoadFailed(false)
    setLoading(true)
    setLoadAttempt((attempt) => attempt + 1)
  }

  const save = async (
    editor: ProductEditor,
    form: PartDetails,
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
        const part = await partsApi.createForProduct(productId, normalized)
        setParts((current) => [...current, part])
      } else {
        await partsApi.update(editor.id, normalized)
        setParts((current) =>
          current.map((part) =>
            part.id === editor.id ? { id: editor.id, ...normalized } : part,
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

  const removeFromList = (part: Part) =>
    setParts((current) => current.filter((item) => item.id !== part.id))

  const runRemoval = async (
    part: Part,
    action: () => Promise<void>,
  ): Promise<boolean> => {
    setSaving(true)
    setError(null)
    try {
      await action()
      removeFromList(part)
      setPendingRemoval(null)
      return true
    } catch (reason: unknown) {
      setError(errorMessage(reason))
      return false
    } finally {
      setSaving(false)
    }
  }

  // Deletes at once when only this product uses the part; otherwise asks first.
  const remove = async (part: Part): Promise<boolean> => {
    setSaving(true)
    setError(null)
    let otherProducts: Product[]
    try {
      const users = await partsApi.productsOf(part.id)
      otherProducts = users.filter((product) => product.id !== productId)
    } catch (reason: unknown) {
      setError(errorMessage(reason))
      setSaving(false)
      return false
    }
    setSaving(false)
    if (otherProducts.length > 0) {
      setPendingRemoval({ part, otherProducts })
      return false
    }
    if (!window.confirm(`Delete ${part.name}?`)) return false
    return runRemoval(part, () => partsApi.remove(part.id))
  }

  const unlink = (part: Part) =>
    runRemoval(part, () => partsApi.unlink(part.id, productId))

  const removeCompletely = (part: Part) =>
    runRemoval(part, () => partsApi.remove(part.id))

  const cancelRemoval = () => setPendingRemoval(null)

  // Parts that exist but are not yet linked to this product.
  const loadAvailable = async (): Promise<Part[] | null> => {
    setError(null)
    try {
      const all = await partsApi.listAll()
      const linked = new Set(parts.map((part) => part.id))
      return all.filter((part) => !linked.has(part.id))
    } catch (reason: unknown) {
      setError(errorMessage(reason))
      return null
    }
  }

  const linkExisting = async (part: Part): Promise<boolean> => {
    setSaving(true)
    setError(null)
    try {
      await partsApi.link(part.id, productId)
      setParts((current) => [...current, part])
      return true
    } catch (reason: unknown) {
      setError(errorMessage(reason))
      return false
    } finally {
      setSaving(false)
    }
  }

  return {
    productName,
    parts,
    error,
    setError,
    loading,
    loadFailed,
    saving,
    retry,
    save,
    remove,
    pendingRemoval,
    unlink,
    removeCompletely,
    cancelRemoval,
    loadAvailable,
    linkExisting,
  }
}
