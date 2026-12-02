import { useState, type FormEvent } from 'react'
import type { Product, ProductDetails, ProductEditor } from '../types/product'
import { localDateTime } from '../utils/dateTime'

type SaveProduct = (
  editor: ProductEditor,
  details: ProductDetails,
) => Promise<boolean>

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
    if (!editor || saving) return
    if (
      ![form.name, form.description, form.manufacturer, form.designation].every(
        (value) => value.trim(),
      )
    ) {
      setError('Name, description, manufacturer, and designation are required.')
      return
    }
    if (!dateInput || Number.isNaN(new Date(dateInput).getTime())) {
      setError('Please enter a valid application date.')
      return
    }
    if (await save(editor, form)) setEditor(null)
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
