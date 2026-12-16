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
  TableSortLabel,
  Typography,
} from '@mui/material'
import { useState } from 'react'
import type { Product, ProductEditor } from '../../types/product'
import { ApprovalStatus } from '../ApprovalStatus/ApprovalStatus'
import {
  approvalRank,
  type PartApprovalState,
} from '../ApprovalStatus/approvalUtils'

type ProductTableProps = {
  products: Product[]
  editor: ProductEditor | null
  loading: boolean
  loadFailed: boolean
  saving: boolean
  onRetry: () => void
  onEdit: (product: Product) => void
  onRemove: (product: Product) => void
  onSelect?: (product: Product) => void
  onView?: (product: Product) => void
  selectLabel?: string
  label?: string
  canEdit?: boolean
  approvals?: Record<number, PartApprovalState>
  showActions?: boolean
}

type SortKey = 'name' | 'manufacturer' | 'designation' | 'approval'

export function ProductTable({
  products,
  editor,
  loading,
  loadFailed,
  saving,
  onRetry,
  onEdit,
  onRemove,
  onSelect,
  onView,
  selectLabel = 'Select',
  label = 'Products',
  canEdit = true,
  approvals,
  showActions = true,
}: ProductTableProps) {
  const lowerLabel = label.toLowerCase()
  const [sortKey, setSortKey] = useState<SortKey>('name')
  const [direction, setDirection] = useState<'asc' | 'desc'>('asc')
  const sorted = [...products].sort((a, b) => {
    if (sortKey === 'approval') {
      const left = approvalRank(approvals?.[a.id])
      const right = approvalRank(approvals?.[b.id])
      if (left === null || right === null)
        return left === right
          ? a.name.localeCompare(b.name)
          : left === null
            ? 1
            : -1
      return (
        (left - right) * (direction === 'asc' ? 1 : -1) ||
        a.name.localeCompare(b.name)
      )
    }
    return (
      a[sortKey].localeCompare(b[sortKey], undefined, {
        sensitivity: 'base',
        numeric: true,
      }) * (direction === 'asc' ? 1 : -1) || a.id - b.id
    )
  })
  const heading = (key: SortKey, text: string) => (
    <TableCell sortDirection={sortKey === key ? direction : false}>
      <TableSortLabel
        active={sortKey === key}
        direction={sortKey === key ? direction : 'asc'}
        sx={{ '& .MuiTableSortLabel-icon': { opacity: 1 } }}
        onClick={() => {
          if (sortKey === key)
            setDirection(direction === 'asc' ? 'desc' : 'asc')
          else {
            setSortKey(key)
            setDirection('asc')
          }
        }}
      >
        {text}
      </TableSortLabel>
    </TableCell>
  )
  return (
    <Paper
      variant="outlined"
      sx={{
        flex: { xs: '1 0 12rem', md: 1 },
        minWidth: 0,
        minHeight: 0,
        width: '100%',
        maxHeight: '100%',
        alignSelf: { md: 'stretch' },
        display: 'flex',
        flexDirection: 'column',
      }}
    >
      {loading ? (
        <Box sx={{ p: 3 }}>
          <CircularProgress aria-label={`Loading ${lowerLabel}`} />
        </Box>
      ) : loadFailed ? (
        <Box sx={{ p: 3 }}>
          <Typography>{label} could not be loaded.</Typography>
          <Button onClick={onRetry}>Retry</Button>
        </Box>
      ) : (
        <TableContainer
          role="region"
          aria-label={`${label} table`}
          tabIndex={0}
          sx={{ flex: 1, minHeight: 0, overflow: 'auto' }}
        >
          <Table aria-label={label} stickyHeader>
            <TableHead>
              <TableRow>
                {heading('name', 'Name')}
                {heading('manufacturer', 'Manufacturer')}
                {heading('designation', 'Designation')}
                {approvals && heading('approval', 'Approval status')}
                {showActions && <TableCell align="right">Actions</TableCell>}
              </TableRow>
            </TableHead>
            <TableBody>
              {products.length === 0 ? (
                <TableRow>
                  <TableCell
                    colSpan={3 + (approvals ? 1 : 0) + (showActions ? 1 : 0)}
                  >
                    No {lowerLabel} found.
                  </TableCell>
                </TableRow>
              ) : (
                sorted.map((product) => (
                  <TableRow
                    key={product.id}
                    selected={
                      editor?.mode === 'edit' && editor.id === product.id
                    }
                  >
                    <TableCell>{product.name}</TableCell>
                    <TableCell>{product.manufacturer}</TableCell>
                    <TableCell>{product.designation}</TableCell>
                    {approvals && (
                      <TableCell>
                        <ApprovalStatus state={approvals[product.id]} />
                      </TableCell>
                    )}
                    {showActions && (
                      <TableCell align="right">
                        <Stack
                          direction="row"
                          spacing={1}
                          sx={{ justifyContent: 'flex-end' }}
                        >
                          {onSelect && (
                            <Button
                              size="small"
                              onClick={() => onSelect(product)}
                              disabled={saving}
                              aria-label={`${selectLabel} ${product.name}`}
                            >
                              {selectLabel}
                            </Button>
                          )}
                          {onView && (
                            <Button
                              size="small"
                              onClick={() => onView(product)}
                              disabled={saving}
                              aria-label={`View ${product.name}`}
                            >
                              View
                            </Button>
                          )}
                          {canEdit && (
                            <>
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
                            </>
                          )}
                        </Stack>
                      </TableCell>
                    )}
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
