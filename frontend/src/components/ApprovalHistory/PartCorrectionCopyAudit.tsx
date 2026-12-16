import {
  Alert,
  Box,
  Button,
  CircularProgress,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  Typography,
} from '@mui/material'
import { useEffect, useRef, useState } from 'react'
import {
  getPartCorrectionCopyAudit,
  type PartCorrectionCopyAuditEntry,
} from '../../data/partCorrectionCopyAudit'
import type { CorrectionDetails } from '../../data/partCorrectionAudit'

type AuditState = {
  entries: PartCorrectionCopyAuditEntry[]
  nextBefore: number | null
  loading: boolean
  initialLoaded: boolean
  error: string | null
}

const initialState: AuditState = {
  entries: [],
  nextBefore: null,
  loading: true,
  initialLoaded: false,
  error: null,
}

const fields: { label: string; key: keyof CorrectionDetails }[] = [
  { label: 'Name', key: 'name' },
  { label: 'Description', key: 'description' },
  { label: 'Manufacturer', key: 'manufacturer' },
  { label: 'Designation', key: 'designation' },
  { label: 'Application date (as recorded)', key: 'applicationDate' },
]

export function PartCorrectionCopyAudit({
  sourcePartId,
}: {
  sourcePartId: number
}) {
  return (
    <PartCorrectionCopyAuditList
      key={sourcePartId}
      sourcePartId={sourcePartId}
    />
  )
}

function PartCorrectionCopyAuditList({
  sourcePartId,
}: {
  sourcePartId: number
}) {
  const [state, setState] = useState<AuditState>(initialState)
  const [revision, setRevision] = useState(0)
  const controller = useRef<AbortController | null>(null)
  const busy = useRef(false)

  useEffect(() => {
    const current = new AbortController()
    controller.current = current
    busy.current = true
    getPartCorrectionCopyAudit(sourcePartId, null, current.signal).then(
      (page) => {
        if (current.signal.aborted) return
        busy.current = false
        setState(pageToState(page.items, page.nextBefore))
      },
      (error: unknown) => {
        if (current.signal.aborted) return
        busy.current = false
        setState({
          ...initialState,
          loading: false,
          error: errorMessage(error),
        })
      },
    )
    return () => current.abort()
  }, [sourcePartId, revision])

  async function loadMore() {
    const current = controller.current
    const before = state.nextBefore
    if (!current || current.signal.aborted || before === null || busy.current)
      return
    busy.current = true
    setState((previous) => ({ ...previous, loading: true, error: null }))
    try {
      const page = await getPartCorrectionCopyAudit(
        sourcePartId,
        before,
        current.signal,
      )
      if (current.signal.aborted) return
      setState((previous) => {
        const existing = new Set(previous.entries.map((entry) => entry.id))
        if (page.items.some((entry) => existing.has(entry.id)))
          return {
            ...previous,
            loading: false,
            error:
              'The copy audit contains duplicate entries. Refresh the list.',
          }
        return {
          entries: [...previous.entries, ...page.items],
          nextBefore: page.nextBefore,
          loading: false,
          initialLoaded: true,
          error: null,
        }
      })
    } catch (error: unknown) {
      if (!current.signal.aborted)
        setState((previous) => ({
          ...previous,
          loading: false,
          error: errorMessage(error),
        }))
    } finally {
      if (!current.signal.aborted) busy.current = false
    }
  }

  return (
    <Box sx={{ my: 2 }}>
      <Typography component="h3" variant="subtitle1">
        Shared-part copy corrections
      </Typography>
      {state.error && <Alert severity="error">{state.error}</Alert>}
      {state.loading && (
        <CircularProgress size={20} aria-label="Loading copy corrections" />
      )}
      {!state.loading && (
        <Button
          onClick={() => {
            setState(initialState)
            setRevision((value) => value + 1)
          }}
        >
          {state.initialLoaded
            ? 'Refresh copy corrections'
            : 'Retry copy corrections'}
        </Button>
      )}
      {state.initialLoaded && state.entries.length === 0 && (
        <Typography>No shared-part copy corrections yet.</Typography>
      )}
      {state.entries.map((entry) => (
        <Box
          key={entry.id}
          component="section"
          aria-label={`Copy correction ${entry.id}`}
          sx={{ my: 2 }}
        >
          <Typography>Time (UTC): {entry.occurredAt}</Typography>
          <Typography>
            Administrator: {entry.userDetails} ({entry.identityProvider}:{' '}
            {entry.userId})
          </Typography>
          <Typography>Reason: {entry.reason}</Typography>
          <Typography>Source part ID: {entry.sourcePartId}</Typography>
          <Typography>Product moved: {entry.productId}</Typography>
          <Typography>New unsubmitted part ID: {entry.copyPartId}</Typography>
          <Typography>
            Source product IDs before copy: {entry.sourceProductIds.join(', ')}
          </Typography>
          <Typography>Existing approvals were not copied.</Typography>
          <Table
            size="small"
            aria-label={`Metadata changes for copy correction ${entry.id}`}
          >
            <TableHead>
              <TableRow>
                <TableCell>Field</TableCell>
                <TableCell>Before</TableCell>
                <TableCell>Copied value</TableCell>
              </TableRow>
            </TableHead>
            <TableBody>
              {fields.map(({ label, key }) => (
                <TableRow key={key}>
                  <TableCell>{label}</TableCell>
                  <TableCell
                    sx={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}
                  >
                    {displayValue(entry.before[key])}
                  </TableCell>
                  <TableCell
                    sx={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}
                  >
                    {displayValue(entry.after[key])}
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </Box>
      ))}
      {state.initialLoaded && state.nextBefore !== null && (
        <Button onClick={loadMore} disabled={state.loading}>
          Load older copy corrections
        </Button>
      )}
    </Box>
  )
}

function pageToState(
  entries: PartCorrectionCopyAuditEntry[],
  nextBefore: number | null,
): AuditState {
  return {
    entries,
    nextBefore,
    initialLoaded: true,
    loading: false,
    error: null,
  }
}

function displayValue(value: string | null): string {
  return value === null ? '(not provided)' : value === '' ? '(empty)' : value
}

function errorMessage(error: unknown): string {
  return error instanceof Error
    ? error.message
    : 'Could not load copy correction audit.'
}
