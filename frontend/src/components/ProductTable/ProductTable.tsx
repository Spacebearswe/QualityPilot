import {
  Box,
  Button,
  CircularProgress,
  Paper,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableContainer,
  TableHead,
  TableRow,
  Typography,
} from '@mui/material'
import type { Product, ProductEditor } from '../../types/product'

type ProductTableProps = {
  products: Product[]
  editor: ProductEditor | null
  loading: boolean
  loadFailed: boolean
  saving: boolean
  onRetry: () => void
  onEdit: (product: Product) => void
  onRemove: (product: Product) => void
}

export function ProductTable({
  products,
  editor,
  loading,
  loadFailed,
  saving,
  onRetry,
  onEdit,
  onRemove,
}: ProductTableProps) {
  return (
    <Paper variant="outlined" sx={{ flex: 1, minWidth: 0, width: '100%' }}>
      {loading ? (
        <Box sx={{ p: 3 }}>
          <CircularProgress aria-label="Loading products" />
        </Box>
      ) : loadFailed ? (
        <Box sx={{ p: 3 }}>
          <Typography>Products could not be loaded.</Typography>
          <Button onClick={onRetry}>Retry</Button>
        </Box>
      ) : (
        <TableContainer>
          <Table aria-label="Products">
            <TableHead>
              <TableRow>
                <TableCell>Name</TableCell>
                <TableCell>Manufacturer</TableCell>
                <TableCell>Designation</TableCell>
                <TableCell align="right">Actions</TableCell>
              </TableRow>
            </TableHead>
            <TableBody>
              {products.length === 0 ? (
                <TableRow>
                  <TableCell colSpan={4}>No products found.</TableCell>
                </TableRow>
              ) : (
                products.map((product) => (
                  <TableRow
                    key={product.id}
                    selected={
                      editor?.mode === 'edit' && editor.id === product.id
                    }
                  >
                    <TableCell>{product.name}</TableCell>
                    <TableCell>{product.manufacturer}</TableCell>
                    <TableCell>{product.designation}</TableCell>
                    <TableCell align="right">
                      <Stack
                        direction="row"
                        spacing={1}
                        sx={{ justifyContent: 'flex-end' }}
                      >
                        <Button
                          size="small"
                          onClick={() => onEdit(product)}
                          disabled={saving}
                          aria-label={`Edit ${product.name}`}
                        >
                          Edit
                        </Button>
                        <Button
                          size="small"
                          color="error"
                          onClick={() => onRemove(product)}
                          disabled={saving}
                          aria-label={`Delete ${product.name}`}
                        >
                          Delete
                        </Button>
                      </Stack>
                    </TableCell>
                  </TableRow>
                ))
              )}
            </TableBody>
          </Table>
        </TableContainer>
      )}
    </Paper>
  )
}
