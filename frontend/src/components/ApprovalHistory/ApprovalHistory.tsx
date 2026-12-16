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
import { partsApi, type ApprovalHistoryEntry } from '../../data/partsApi'
import { ApprovalSettingsButton } from '../ApprovalDecision/ApprovalSettingsButton'
import { PartCorrectionAudit } from './PartCorrectionAudit'
import { PartCorrectionCopyAudit } from './PartCorrectionCopyAudit'
import { WorkflowAudit } from './WorkflowAudit'

type HistoryState =
  | { kind: 'loading' }
  | { kind: 'error'; message: string }
  | { kind: 'loaded'; entries: ApprovalHistoryEntry[] }

export function ApprovalHistory({
  partId,
  isAdmin,
  revision,
}: {
  partId: number
  isAdmin: boolean
  revision: number
}) {
  const [showHistory, setShowHistory] = useState(false)
  return (
    <Box sx={{ mb: 2 }}>
      <Box sx={{ display: 'flex', alignItems: 'center', gap: 1, mt: 2 }}>
        <Typography component="h3" variant="subtitle1">
          Workflow audit
        </Typography>
        {isAdmin && (
          <ApprovalSettingsButton
            label={showHistory ? 'Hide approval lists' : 'Show approval lists'}
            expanded={showHistory}
            onClick={() => setShowHistory((visible) => !visible)}
          />
        )}
      </Box>
      {isAdmin && showHistory && (
        <>
          <WorkflowAudit key={`audit:${revision}`} partId={partId} />
          <HistoryList key={`history:${revision}`} partId={partId} />
          {import.meta.env.VITE_PART_CORRECTION_AUDIT === 'true' && (
            <>
              <PartCorrectionAudit
                key={`corrections:${partId}:${revision}`}
                partId={partId}
              />
              <PartCorrectionCopyAudit
                key={`copy-corrections:${partId}:${revision}`}
                sourcePartId={partId}
              />
            </>
          )}
        </>
      )}
    </Box>
  )
}

function HistoryList({ partId }: { partId: number }) {
  const [state, setState] = useState<HistoryState>({ kind: 'loading' })

  useEffect(() => {
    let active = true
    partsApi.approvalHistory(partId).then(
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
                : 'Could not load approval history.',
          })
      },
    )
    return () => {
      active = false
    }
  }, [partId])

  return (
    <Box sx={{ mb: 2 }}>
      <Typography component="h3" variant="subtitle1">
        Approval history
      </Typography>
      {state.kind === 'loading' && (
        <CircularProgress size={20} aria-label="Loading approval history" />
      )}
      {state.kind === 'error' && (
        <Alert severity="error">{state.message}</Alert>
      )}
      {state.kind === 'loaded' && state.entries.length === 0 && (
        <Typography>No approval history yet.</Typography>
      )}
      {state.kind === 'loaded' && state.entries.length > 0 && (
        <TableContainer sx={{ maxHeight: 240 }}>
          <Table size="small" stickyHeader aria-label="Approval history">
            <TableHead>
              <TableRow>
                <TableCell>Time (UTC)</TableCell>
                <TableCell>Approval type ID</TableCell>
                <TableCell>Change</TableCell>
                <TableCell>User</TableCell>
                <TableCell>Reason</TableCell>
              </TableRow>
            </TableHead>
            <TableBody>
              {state.entries.map((entry) => (
                <TableRow key={entry.id}>
                  <TableCell>{entry.occurredAt}</TableCell>
                  <TableCell>{entry.approvalTypeId}</TableCell>
                  <TableCell>
                    {entry.previousStatus
                      ? `${entry.previousStatus} → ${entry.newStatus}`
                      : `Created: ${entry.newStatus}`}
                  </TableCell>
                  <TableCell>{entry.userDetails}</TableCell>
                  <TableCell>{entry.reason ?? ''}</TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </TableContainer>
      )}
    </Box>
  )
}
