import {
  Alert,
  Box,
  CircularProgress,
  Table,
  TableBody,
  TableCell,
  TableContainer,
  TableHead,
  TableRow,
  Typography,
} from '@mui/material'
import { useEffect, useState } from 'react'
import { partsApi, type WorkflowAuditEntry } from '../../data/partsApi'

type AuditState =
  | { kind: 'loading' }
  | { kind: 'error'; message: string }
  | { kind: 'loaded'; entries: WorkflowAuditEntry[] }

export function WorkflowAudit({ partId }: { partId: number }) {
  const [state, setState] = useState<AuditState>({ kind: 'loading' })

  useEffect(() => {
    let active = true
    partsApi.workflowAudit(partId).then(
      (entries) => {
        if (active) setState({ kind: 'loaded', entries })
      },
      (error: unknown) => {
        if (active)
          setState({
            kind: 'error',
            message:
              error instanceof Error
                ? error.message
                : 'Could not load workflow audit.',
          })
      },
    )
    return () => {
      active = false
    }
  }, [partId])

  return (
    <Box sx={{ mt: 1 }}>
      {state.kind === 'loading' && (
        <CircularProgress size={20} aria-label="Loading workflow audit" />
      )}
      {state.kind === 'error' && (
        <Alert severity="error">{state.message}</Alert>
      )}
      {state.kind === 'loaded' && state.entries.length === 0 && (
        <Typography>No workflow audit entries yet.</Typography>
      )}
      {state.kind === 'loaded' && state.entries.length > 0 && (
        <TableContainer sx={{ maxHeight: 240 }}>
          <Table size="small" stickyHeader aria-label="Workflow audit">
            <TableHead>
              <TableRow>
                <TableCell>Time (UTC)</TableCell>
                <TableCell>Event</TableCell>
                <TableCell>Step</TableCell>
                <TableCell>Change</TableCell>
                <TableCell>User</TableCell>
                <TableCell>Reason</TableCell>
                <TableCell>Submission</TableCell>
              </TableRow>
            </TableHead>
            <TableBody>
              {state.entries.map((entry) => (
                <TableRow
                  key={`${entry.eventType}:${entry.eventId}:${entry.stepKey ?? ''}`}
                >
                  <TableCell>{entry.occurredAt}</TableCell>
                  <TableCell>{entry.eventType}</TableCell>
                  <TableCell>{entry.stepKey ?? ''}</TableCell>
                  <TableCell>
                    {entry.previousStatus !== null && entry.newStatus !== null
                      ? `${entry.previousStatus} → ${entry.newStatus}`
                      : ''}
                  </TableCell>
                  <TableCell>{entry.userDetails}</TableCell>
                  <TableCell>{entry.reason ?? ''}</TableCell>
                  <TableCell>{entry.submissionId}</TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </TableContainer>
      )}
    </Box>
  )
}
