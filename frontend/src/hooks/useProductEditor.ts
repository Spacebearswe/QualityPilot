import { useRef, useState, type FormEvent } from 'react'
import type { Product, ProductDetails, ProductEditor } from '../types/product'
import { localDateTime } from '../utils/dateTime'

type SaveProduct = (
  editor: ProductEditor,
  details: ProductDetails,
) => Promise<boolean | { savedId: number }>

function newProduct(): ProductDetails {
  return {
    name: '',
    description: '',
    manufacturer: '',
    designation: '',
    applicationDate: new Date().toISOString(),
  }
}

export function useProductEditor(
  save: SaveProduct,
  saving: boolean,
  setError: (message: string | null) => void,
) {
  const [editor, setEditor] = useState<ProductEditor | null>(null)
  const [form, setForm] = useState<ProductDetails>(newProduct)
  const [dateInput, setDateInput] = useState('')
  const submitting = useRef(false)

  const openCreate = () => {
    const details = newProduct()
    setForm(details)
    setDateInput(localDateTime(details.applicationDate))
    setEditor({ mode: 'create' })
    setError(null)
  }

  const openEdit = (product: Product) => {
    const { id, ...details } = product
    setForm(details)
    setDateInput(localDateTime(details.applicationDate))
    setEditor({ mode: 'edit', id })
    setError(null)
  }

  const submit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    if (!editor || saving || submitting.current) return
    if (!form.name.trim()) {
      setError('Name is required.')
      return
    }
    if (!dateInput || Number.isNaN(new Date(dateInput).getTime())) {
      setError('Please enter a valid application date.')
      return
    }
    submitting.current = true
    try {
      const result = await save(editor, form)
      if (result === true) setEditor(null)
      else if (typeof result === 'object')
        setEditor({ mode: 'edit', id: result.savedId })
    } finally {
      submitting.current = false
    }
  }

  const closeEditor = () => setEditor(null)
  const closeIfEditing = (id: number) => {
    if (editor?.mode === 'edit' && editor.id === id) closeEditor()
  }

  return {
    editor,
    form,
    setForm,
    dateInput,
    setDateInput,
    openCreate,
    openEdit,
    submit,
    closeEditor,
    closeIfEditing,
  }
}
