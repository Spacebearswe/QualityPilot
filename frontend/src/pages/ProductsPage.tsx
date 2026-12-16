import { Alert, Box, Button, Stack, Typography } from '@mui/material'
import { ProductForm } from '../components/ProductForm/ProductForm'
import { ProductTable } from '../components/ProductTable/ProductTable'
import { useProductEditor } from '../hooks/useProductEditor'
import { useProducts } from '../hooks/useProducts'
import type { Product } from '../types/product'

type ProductsPageProps = {
  onSelectProduct?: (product: Product) => void
  canEdit?: boolean
}

export function ProductsPage({
  onSelectProduct,
  canEdit = true,
}: ProductsPageProps = {}) {
  const {
    products,
    error,
    setError,
    loading,
    loadFailed,
    saving,
    retry,
    save,
    remove,
  } = useProducts()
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

  const removeProduct = async (product: Product) => {
    if (await remove(product)) closeIfEditing(product.id)
  }

  return (
    <>
      <Stack
        direction="row"
        spacing={2}
        sx={{ mb: 3, justifyContent: 'space-between', alignItems: 'center' }}
      >
        <Typography variant="h4" component="h1">
          Products
        </Typography>
        <Stack direction="row" spacing={1}>
          <Button variant="outlined" disabled>
            Bill of materials
          </Button>
          {canEdit && (
            <Button
              variant="contained"
              onClick={openCreate}
              disabled={loading || loadFailed || saving}
            >
              Create product
            </Button>
          )}
        </Stack>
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
          flex: '1 0 12rem',
          minHeight: 0,
          gap: 3,
          alignItems: { xs: 'stretch', md: 'flex-start' },
        }}
      >
        <ProductTable
          products={products}
          editor={editor}
          loading={loading}
          loadFailed={loadFailed}
          saving={saving}
          onRetry={retry}
          onEdit={openEdit}
          onRemove={removeProduct}
          onSelect={onSelectProduct}
          canEdit={canEdit}
        />
        {canEdit && editor && (
          <ProductForm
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
    </>
  )
}
