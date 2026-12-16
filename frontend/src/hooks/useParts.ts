import { useEffect, useRef, useState } from 'react'
import { partsApi } from '../data/partsApi'
import {
  preparePartCreation,
  retryPartCreation,
} from '../data/partCreationRecovery'
import { productsApi } from '../data/productsApi'
import { uploadReservedFile } from '../data/reservedFileUpload'
import { listUploadIntents, type UploadOwner } from '../data/uploadRecovery'
import type { Part, PartDetails } from '../types/part'
import type { Product, ProductEditor } from '../types/product'

export type PendingRemoval = { part: Part; otherProducts: Product[] }
export type AvailablePart = { part: Part; products: Product[] }

function errorMessage(error: unknown): string {
  return error instanceof Error
    ? error.message
    : 'An unexpected error occurred.'
}

function isPart(value: unknown): value is Part {
  if (typeof value !== 'object' || value === null) return false
  return (
    'id' in value &&
    typeof value.id === 'number' &&
    Number.isSafeInteger(value.id) &&
    value.id > 0 &&
    value.id <= 2147483647 &&
    'name' in value &&
    typeof value.name === 'string' &&
    'description' in value &&
    typeof value.description === 'string' &&
    'manufacturer' in value &&
    typeof value.manufacturer === 'string' &&
    'designation' in value &&
    typeof value.designation === 'string' &&
    'applicationDate' in value &&
    typeof value.applicationDate === 'string'
  )
}

export function useParts(
  productId: number,
  reservedUploads = false,
  uploadOwner?: UploadOwner | null,
  creationRecovery = false,
) {
  const [productName, setProductName] = useState<string | null>(null)
  const [parts, setParts] = useState<Part[]>([])
  const [error, setError] = useState<string | null>(null)
  const [loading, setLoading] = useState(true)
  const [loadFailed, setLoadFailed] = useState(false)
  const [loadAttempt, setLoadAttempt] = useState(0)
  const [saving, setSaving] = useState(false)
  const [uncertainCreate, setUncertainCreate] = useState(false)
  const uncertainCreateRef = useRef(false)
  const linkingRef = useRef(false)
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
    attachments: {
      productSheet: File | null
      picture: File | null
      onProductSheetUploaded: () => void
      onPictureUploaded: () => void
    },
  ): Promise<boolean | { savedId: number }> => {
    const { productSheet, picture, onProductSheetUploaded, onPictureUploaded } =
      attachments
    setSaving(true)
    setError(null)
    if (editor.mode === 'create' && uncertainCreateRef.current) {
      setError(
        'Review the uncertain part creation before creating another part.',
      )
      setSaving(false)
      return false
    }
    if (
      productSheet &&
      (!/\.(pdf|txt|docx)$/i.test(productSheet.name) ||
        productSheet.size > 10 * 1024 * 1024 ||
        productSheet.size === 0)
    ) {
      setError('Choose a non-empty PDF, TXT or DOCX file no larger than 10 MB.')
      setSaving(false)
      return false
    }
    if (
      picture &&
      (!/\.(jpe?g|png)$/i.test(picture.name) ||
        picture.size > 10 * 1024 * 1024 ||
        picture.size === 0)
    ) {
      setError('Choose a non-empty JPEG or PNG picture no larger than 10 MB.')
      setSaving(false)
      return false
    }
    const normalized = {
      ...form,
      description: form.description.trim(),
      manufacturer: form.manufacturer.trim(),
      designation: form.designation.trim(),
    }
    let savedId: number | null = null
    let createStarted = false
    let recoveryCreateStarted = false
    let uploading: 'product sheet' | 'picture' = 'product sheet'
    let reservationRequestStarted = false
    try {
      if (reservedUploads && (productSheet || picture)) {
        if (!uploadOwner)
          throw new Error(
            'A complete signed-in identity is required for reserved uploads.',
          )
        const existing = listUploadIntents(window.localStorage, uploadOwner)
        if (
          editor.mode === 'edit' &&
          existing.some((item) => item.partId === editor.id)
        )
          throw new Error(
            'Review the existing upload recovery records for this part before starting another upload.',
          )
      }
      if (editor.mode === 'create') {
        if (creationRecovery) {
          if (!uploadOwner)
            throw new Error(
              'A complete signed-in identity is required for creation recovery.',
            )
          const intent = preparePartCreation(
            window.localStorage,
            uploadOwner,
            productId,
            normalized,
          )
          recoveryCreateStarted = true
          const result = await retryPartCreation(
            window.localStorage,
            uploadOwner,
            intent,
          )
          setError(
            result.status === 'Completed'
              ? `Creation completed as part ${result.part?.id}. Review creation recovery and refresh the parts list. No attachments were uploaded; selected files remain in this form.`
              : 'This creation request was cancelled. Review creation recovery before creating another part. No attachments were uploaded.',
          )
          return false
        }
        createStarted = true
        const part: unknown = await partsApi.createForProduct(
          productId,
          normalized,
        )
        if (!isPart(part))
          throw new Error('The create response did not contain a valid part.')
        savedId = part.id
        setParts((current) => [...current, part])
      } else {
        await partsApi.update(editor.id, normalized)
        savedId = editor.id
        setParts((current) =>
          current.map((part) =>
            part.id === editor.id ? { id: editor.id, ...normalized } : part,
          ),
        )
      }
      if (productSheet) {
        if (reservedUploads) {
          if (!uploadOwner)
            throw new Error(
              'A complete signed-in identity is required for reserved uploads.',
            )
          await uploadReservedFile(
            window.localStorage,
            uploadOwner,
            savedId,
            'Document',
            productSheet,
            () => {
              reservationRequestStarted = true
            },
          )
        } else await partsApi.uploadProductSheet(savedId, productSheet)
        onProductSheetUploaded()
        reservationRequestStarted = false
      }
      if (picture) {
        uploading = 'picture'
        if (reservedUploads) {
          if (!uploadOwner)
            throw new Error(
              'A complete signed-in identity is required for reserved uploads.',
            )
          await uploadReservedFile(
            window.localStorage,
            uploadOwner,
            savedId,
            'Picture',
            picture,
            () => {
              reservationRequestStarted = true
            },
          )
        } else await partsApi.uploadPicture(savedId, picture)
        onPictureUploaded()
        reservationRequestStarted = false
      }
      return true
    } catch (reason: unknown) {
      if (savedId !== null) {
        if (reservedUploads && reservationRequestStarted) {
          if (uploading === 'product sheet') onProductSheetUploaded()
          else onPictureUploaded()
        }
        const unattemptedPicture =
          uploading === 'product sheet' && picture
            ? ' The selected picture was not attempted and remains selected.'
            : ''
        setError(
          (reservedUploads
            ? reservationRequestStarted
              ? `The part was saved, but the ${uploading} upload did not finish: ${errorMessage(reason)}. Check upload recovery and existing attachments before selecting another file; the upload may have completed.`
              : `The part was saved, but the ${uploading} upload did not start: ${errorMessage(reason)}. The file remains selected. Check upload recovery for any record before retrying.`
            : `The part was saved, but the ${uploading} upload failed: ${errorMessage(reason)}. Check existing ${uploading === 'picture' ? 'pictures' : 'documents'} before retrying; the upload may have completed.`) +
            unattemptedPicture,
        )
        return { savedId }
      }
      if (recoveryCreateStarted) {
        setError(
          `Part creation outcome is uncertain: ${errorMessage(reason)}. Review the retained creation record; no attachment uploads were started.`,
        )
      } else if (createStarted) {
        uncertainCreateRef.current = true
        setUncertainCreate(true)
        setError(
          `Part creation outcome is uncertain: ${errorMessage(reason)}. The part may have been created; no attachment uploads were started.`,
        )
      } else setError(errorMessage(reason))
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

  const acknowledgeUncertainCreate = () => {
    uncertainCreateRef.current = false
    setUncertainCreate(false)
    setError(null)
  }

  // Parts that exist but are not yet linked to this product.
  const loadAvailable = async (): Promise<AvailablePart[] | null> => {
    setSaving(true)
    setError(null)
    try {
      const all = await partsApi.listAll()
      const linked = new Set(parts.map((part) => part.id))
      const available = all.filter((part) => !linked.has(part.id))
      const result: AvailablePart[] = []
      // Bound concurrent requests when many parts are available.
      for (let index = 0; index < available.length; index += 8) {
        const batch = available.slice(index, index + 8)
        result.push(
          ...(await Promise.all(
            batch.map(async (part) => ({
              part,
              products: await partsApi.productsOf(part.id),
            })),
          )),
        )
      }
      return result
    } catch (reason: unknown) {
      setError(errorMessage(reason))
      return null
    } finally {
      setSaving(false)
    }
  }

  const linkExisting = async (part: Part): Promise<boolean> => {
    if (linkingRef.current) return false
    linkingRef.current = true
    setSaving(true)
    setError(null)
    try {
      await partsApi.link(part.id, productId)
      setParts((current) =>
        current.some((item) => item.id === part.id)
          ? current
          : [...current, part],
      )
      return true
    } catch (reason: unknown) {
      setError(errorMessage(reason))
      return false
    } finally {
      linkingRef.current = false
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
    uncertainCreate,
    acknowledgeUncertainCreate,
    remove,
    pendingRemoval,
    unlink,
    removeCompletely,
    cancelRemoval,
    loadAvailable,
    linkExisting,
  }
}
