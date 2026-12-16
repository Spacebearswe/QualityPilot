import type { Dispatch, FormEvent, ReactNode, SetStateAction } from 'react'
import { Box, Button, Paper, Stack, TextField, Typography } from '@mui/material'
import type { ProductDetails, ProductEditor } from '../../types/product'

type TextFieldKey = 'name' | 'description' | 'manufacturer' | 'designation'

type ProductFormProps = {
  editor: ProductEditor
  form: ProductDetails
  setForm: Dispatch<SetStateAction<ProductDetails>>
  dateInput: string
  setDateInput: Dispatch<SetStateAction<string>>
  saving: boolean
  onSubmit: (event: FormEvent<HTMLFormElement>) => void
  onCancel: () => void
  entityName?: string
  editTitle?: string
  submitLabel?: string
  submittingLabel?: string
  headingContent?: ReactNode
  extraFields?: ReactNode
  beforeActions?: ReactNode
  contentReadOnly?: boolean
}

export function ProductForm({
  editor,
  form,
  setForm,
  dateInput,
  setDateInput,
  saving,
  onSubmit,
  onCancel,
  entityName = 'product',
  editTitle,
  submitLabel = 'Save',
  submittingLabel = 'Saving...',
  headingContent,
  extraFields,
  beforeActions,
  contentReadOnly = false,
}: ProductFormProps) {
  const field = (key: TextFieldKey, label: string) => (
    <TextField
      label={label}
      value={form[key]}
      onChange={(event) => setForm({ ...form, [key]: event.target.value })}
      required={key === 'name'}
      fullWidth
      disabled={saving || contentReadOnly}
      multiline={key === 'description'}
      minRows={key === 'description' ? 3 : undefined}
      slotProps={key === 'name' ? { htmlInput: { maxLength: 200 } } : undefined}
    />
  )

  return (
    <Paper
      component="section"
      variant="outlined"
      sx={{ p: 3, width: { xs: '100%', md: 400 }, flexShrink: 0 }}
    >
      <Typography component="h2" variant="h6" sx={{ mb: 2 }}>
        {editor.mode === 'create'
          ? `Create ${entityName}`
          : (editTitle ?? `Edit ${entityName}`)}
      </Typography>
      {headingContent}
      <Box component="form" onSubmit={onSubmit}>
        <Stack spacing={2}>
          {field('name', 'Name')}
          {field('description', 'Description')}
          {field('manufacturer', 'Manufacturer')}
          {field('designation', 'Designation')}
          <TextField
            label="Application date and time"
            type="datetime-local"
            value={dateInput}
            onChange={(event) => {
              const value = event.target.value
              setDateInput(value)
              const date = new Date(value)
              if (value && !Number.isNaN(date.getTime()))
                setForm({ ...form, applicationDate: date.toISOString() })
            }}
            required
            disabled={saving || contentReadOnly}
            slotProps={{ inputLabel: { shrink: true }, htmlInput: { step: 1 } }}
          />
          {extraFields}
          {beforeActions}
          <Stack
            direction="row"
            spacing={1}
            sx={{ justifyContent: 'flex-end' }}
          >
            <Button onClick={onCancel} disabled={saving}>
              Cancel
            </Button>
            <Button
              type="submit"
              variant="contained"
              disabled={saving || contentReadOnly}
            >
              {saving ? submittingLabel : submitLabel}
            </Button>
          </Stack>
        </Stack>
      </Box>
    </Paper>
  )
}
