import {
  Alert,
  Box,
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  DialogContentText,
  DialogTitle,
  Typography,
} from '@mui/material'
import { useRef, useState } from 'react'
import { partsApi } from '../../data/partsApi'
import type { PartApprovalState } from '../ApprovalStatus/approvalUtils'

type Props = {
  partId: number
  partName: string
  status: PartApprovalState | undefined
  dirty: boolean
  disabled: boolean
  onBusyChange: (busy: boolean) => void
  onRefresh: () => void
}

export function ApprovalSubmission({
  partId,
  partName,
  status,
  dirty,
  disabled,
  onBusyChange,
  onRefresh,
}: Props) {
  const [confirming, setConfirming] = useState(false)
  const [busy, setBusy] = useState(false)
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(
    null,
  )
  const inFlight = useRef(false)
  const canSubmit =
    status?.kind === 'loaded' && status.submission === null && !message?.ok

  const submit = async () => {
    if (inFlight.current || disabled || dirty || !canSubmit) return
    inFlight.current = true
    setBusy(true)
    onBusyChange(true)
    setMessage(null)
    try {
      const result = await partsApi.submitForApproval(partId)
      if (
        !result ||
        result.partId !== partId ||
        !result.submissionId ||
        !Array.isArray(result.steps)
      ) {
        throw new Error('The server returned an invalid submission response.')
      }
      setMessage({ ok: true, text: 'Part submitted for approval.' })
    } catch (error) {
      const detail = error instanceof Error ? error.message : 'Unknown error'
      setMessage({
        ok: false,
        text: `Submission could not be confirmed: ${detail}. It may still have succeeded or be delayed. Refresh status and inspect the workflow audit before trying again.`,
      })
    } finally {
      setConfirming(false)
      setBusy(false)
      onBusyChange(false)
      inFlight.current = false
      onRefresh()
    }
  }

  return (
    <Box sx={{ textAlign: 'center' }}>
      <Typography color="text.secondary" variant="body2" sx={{ mb: 1 }}>
        Saving does not submit this part for approval.
      </Typography>
      {dirty && (
        <Typography variant="body2">
          Save or discard changes and selected files before submitting.
        </Typography>
      )}
      {status?.kind === 'error' && (
        <Typography variant="body2">
          Approval status is unavailable. Refresh status before submitting.
        </Typography>
      )}
      {status?.kind === 'loaded' && status.submission && (
        <Typography variant="body2">
          This part has already been submitted. Resubmission is not available.
        </Typography>
      )}
      {message && (
        <Alert severity={message.ok ? 'success' : 'error'} sx={{ my: 1 }}>
          {message.text}
        </Alert>
      )}
      <Button
        type="button"
        variant="outlined"
        onClick={() => setConfirming(true)}
        disabled={disabled || busy || dirty || !canSubmit}
      >
        Submit for approval
      </Button>
      <Dialog
        open={confirming}
        onClose={() => {
          if (!busy) setConfirming(false)
        }}
      >
        <DialogTitle>Submit {partName} for approval?</DialogTitle>
        <DialogContent>
          <DialogContentText>
            This submits the saved part and its saved attachments, not unsaved
            form changes. Only the first submission is supported; it cannot be
            undone here. Other users or delayed uploads may change saved
            content, and this action does not verify it against what you viewed.
            Inspect the part and resolve outstanding uploads before submitting.
          </DialogContentText>
        </DialogContent>
        <DialogActions>
          <Button
            type="button"
            onClick={() => setConfirming(false)}
            disabled={busy}
          >
            Cancel
          </Button>
          <Button
            type="button"
            onClick={submit}
            disabled={busy || disabled || dirty || !canSubmit}
            variant="contained"
          >
            {busy ? 'Submitting...' : 'Confirm submission'}
          </Button>
        </DialogActions>
      </Dialog>
    </Box>
  )
}
