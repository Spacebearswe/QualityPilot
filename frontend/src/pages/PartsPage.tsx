import {
  Alert,
  Box,
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  DialogContentText,
  DialogTitle,
  List,
  ListItemButton,
  ListItemText,
  Stack,
  Typography,
} from '@mui/material'
import { useState } from 'react'
import { ProductForm } from '../components/ProductForm/ProductForm'
import { ProductTable } from '../components/ProductTable/ProductTable'
import { useParts } from '../hooks/useParts'
import { useProductEditor } from '../hooks/useProductEditor'
import type { Part } from '../types/part'

type PartsPageProps = {
  productId: number
  onBack: () => void
  canEdit?: boolean
}

export function PartsPage({
  productId,
  onBack,
  canEdit = true,
}: PartsPageProps) {
  const {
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
  } = useParts(productId)
  const [available, setAvailable] = useState<Part[] | null>(null)
  const {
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
  } = useProductEditor(save, saving, setError)

  // Offer existing parts from other products first; otherwise go straight to the form.
  const startCreate = async () => {
    const others = await loadAvailable()
    if (others === null) return
    if (others.length > 0) setAvailable(others)
    else openCreate()
  }

  const chooseExisting = async (part: Part) => {
    if (await linkExisting(part)) setAvailable(null)
  }

  const removePart = async (part: Part) => {
    if (await remove(part)) closeIfEditing(part.id)
  }

  const finishRemoval = async (action: (part: Part) => Promise<boolean>) => {
    if (!pendingRemoval) return
    const { part } = pendingRemoval
    if (await action(part)) closeIfEditing(part.id)
  }

  return (
    <>
      <Button onClick={onBack} sx={{ mb: 1 }}>
        Back to products
      </Button>
      <Stack
        direction="row"
        spacing={2}
        sx={{ mb: 3, justifyContent: 'space-between', alignItems: 'center' }}
      >
        <Box>
          <Typography variant="h4" component="h1">
            Parts
          </Typography>
          {productName && (
            <Typography color="text.secondary">
              Product: {productName}
            </Typography>
          )}
        </Box>
        {canEdit && (
          <Button
            variant="contained"
            onClick={startCreate}
            disabled={loading || loadFailed || saving}
          >
            Create part
          </Button>
        )}
      </Stack>
      {error && (
        <Alert severity="error" sx={{ mb: 2 }} onClose={() => setError(null)}>
          {error}
        </Alert>
      )}
      <Box
        sx={{
          display: 'flex',
          flexDirection: { xs: 'column', md: 'row' },
          gap: 3,
          alignItems: 'flex-start',
        }}
      >
        <ProductTable
          label="Parts"
          products={parts}
          editor={editor}
          canEdit={canEdit}
          loading={loading}
          loadFailed={loadFailed}
          saving={saving}
          onRetry={retry}
          onEdit={openEdit}
          onRemove={removePart}
        />
        {canEdit && editor && (
          <ProductForm
            entityName="part"
            editor={editor}
            form={form}
            setForm={setForm}
            dateInput={dateInput}
            setDateInput={setDateInput}
            saving={saving}
            onSubmit={submit}
            onCancel={closeEditor}
          />
        )}
      </Box>
      <Dialog
        open={available !== null}
        onClose={() => setAvailable(null)}
        fullWidth
        maxWidth="sm"
      >
        <DialogTitle>Add part</DialogTitle>
        <DialogContent>
          <DialogContentText>
            Select an existing part from another product, or create a new one.
          </DialogContentText>
          <List>
            {available?.map((part) => (
              <ListItemButton
                key={part.id}
                onClick={() => chooseExisting(part)}
                disabled={saving}
                aria-label={`Use ${part.name}`}
              >
                <ListItemText
                  primary={part.name}
                  secondary={[part.manufacturer, part.designation]
                    .filter(Boolean)
                    .join(', ')}
                />
              </ListItemButton>
            ))}
          </List>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setAvailable(null)} disabled={saving}>
            Cancel
          </Button>
          <Button
            variant="contained"
            onClick={() => {
              setAvailable(null)
              openCreate()
            }}
            disabled={saving}
          >
            Create new part
          </Button>
        </DialogActions>
      </Dialog>
      <Dialog open={pendingRemoval !== null} onClose={cancelRemoval}>
        <DialogTitle>Part used by other products</DialogTitle>
        <DialogContent>
          <DialogContentText>
            {pendingRemoval?.part.name} is also used by:{' '}
            {pendingRemoval?.otherProducts.map((p) => p.name).join(', ')}.
            Remove it only from this product, or delete it completely?
          </DialogContentText>
        </DialogContent>
        <DialogActions>
          <Button onClick={cancelRemoval} disabled={saving}>
            Cancel
          </Button>
          <Button onClick={() => finishRemoval(unlink)} disabled={saving}>
            Unlink from this product
          </Button>
          <Button
            color="error"
            onClick={() => finishRemoval(removeCompletely)}
            disabled={saving}
          >
            Delete completely
          </Button>
        </DialogActions>
      </Dialog>
    </>
  )
}
