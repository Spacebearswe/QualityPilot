import {
  Alert,
  Box,
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  DialogContentText,
  DialogTitle,
  Stack,
  Typography,
} from '@mui/material'
import { useCallback, useEffect, useState } from 'react'
import {
  acknowledgeReservedUpload,
  cancelReservedUpload,
  getUploadReservation,
  listUploadIntents,
  type UploadIntent,
  type UploadOwner,
  type UploadReservation,
} from '../../data/uploadRecovery'
import { ServerReservationDiscovery } from './ServerReservationDiscovery'

function readRecords(owner: UploadOwner): {
  intents: UploadIntent[]
  error: string | null
} {
  try {
    return {
      intents: listUploadIntents(window.localStorage, owner),
      error: null,
    }
  } catch (reason) {
    return {
      intents: [],
      error:
        reason instanceof Error
          ? reason.message
          : 'Unable to read upload recovery records.',
    }
  }
}

export function UploadRecovery({
  owner,
  reservedUploads = false,
  parts = [],
  onAcknowledged,
}: {
  owner: UploadOwner | null
  reservedUploads?: boolean
  parts?: { id: number; name: string }[]
  onAcknowledged?: (intent: UploadIntent) => void
}) {
  if (!owner) {
    return (
      <Alert severity="warning" sx={{ mb: 2 }}>
        Upload recovery is unavailable because this session has no complete user
        identity.{' '}
        {reservedUploads
          ? 'Reserved file uploads are disabled.'
          : 'Existing Save uploads are not protected by recovery.'}
      </Alert>
    )
  }
  return (
    <OwnerUploadRecovery
      key={JSON.stringify([owner.identityProvider, owner.userId])}
      owner={owner}
      reservedUploads={reservedUploads}
      parts={parts}
      onAcknowledged={onAcknowledged}
    />
  )
}

function OwnerUploadRecovery({
  owner,
  reservedUploads,
  parts,
  onAcknowledged,
}: {
  owner: UploadOwner
  reservedUploads: boolean
  parts: { id: number; name: string }[]
  onAcknowledged?: (intent: UploadIntent) => void
}) {
  const [initial] = useState(() => readRecords(owner))
  const [intents, setIntents] = useState<UploadIntent[]>(initial.intents)
  const [results, setResults] = useState<Record<string, UploadReservation>>({})
  const [error, setError] = useState<string | null>(initial.error)
  const [busy, setBusy] = useState(false)
  const [cancelIntent, setCancelIntent] = useState<UploadIntent | null>(null)
  const [ackIntent, setAckIntent] = useState<UploadIntent | null>(null)
  const { userId, identityProvider } = owner

  const reload = useCallback(() => {
    setResults({})
    if (!userId || !identityProvider) return
    try {
      setIntents(
        listUploadIntents(window.localStorage, { userId, identityProvider }),
      )
      setError(null)
    } catch (reason) {
      setIntents([])
      setError(
        reason instanceof Error
          ? reason.message
          : 'Unable to read upload recovery records.',
      )
    }
  }, [userId, identityProvider])

  useEffect(() => {
    window.addEventListener('storage', reload)
    return () => window.removeEventListener('storage', reload)
  }, [reload])

  async function run(intent: UploadIntent, cancel: boolean) {
    if (!owner || busy) return
    setBusy(true)
    setError(null)
    setResults((previous) => {
      const next = { ...previous }
      delete next[intent.reservationId]
      return next
    })
    try {
      const result = cancel
        ? await cancelReservedUpload(window.localStorage, owner, intent)
        : await getUploadReservation(window.localStorage, owner, intent)
      setResults((previous) => ({
        ...previous,
        [intent.reservationId]: result,
      }))
    } catch (reason) {
      setError(
        reason instanceof Error
          ? reason.message
          : 'Unable to check upload status; the outcome is uncertain.',
      )
    } finally {
      setBusy(false)
      setCancelIntent(null)
    }
  }

  async function acknowledge(intent: UploadIntent) {
    if (busy) return
    setBusy(true)
    setError(null)
    try {
      await acknowledgeReservedUpload(window.localStorage, owner, intent)
      onAcknowledged?.(intent)
      reload()
    } catch (reason) {
      setError(
        reason instanceof Error
          ? reason.message
          : 'Unable to acknowledge the upload.',
      )
    } finally {
      setBusy(false)
      setAckIntent(null)
    }
  }

  if (!intents.length && !error && !reservedUploads) return null

  return (
    <Box component="section" aria-label="Upload recovery" sx={{ mb: 2 }}>
      <Typography variant="h6">Upload recovery</Typography>
      {reservedUploads && (
        <ServerReservationDiscovery
          owner={owner}
          parts={parts}
          intents={intents}
          onRestored={reload}
        />
      )}
      <Typography variant="body2">
        These records belong to this browser and signed-in user, and may refer
        to other products. Pending or missing status does not mean an earlier
        request has stopped.{' '}
        {reservedUploads
          ? 'Review and acknowledge terminal records before uploading another file for the same part.'
          : 'Existing Save uploads do not use this recovery system.'}
      </Typography>
      {error && (
        <Alert severity="error">
          {error} Do not assume the upload is safe to retry.
        </Alert>
      )}
      <Button onClick={reload} disabled={busy}>
        Reload recovery records
      </Button>
      {intents.map((intent) => {
        const result = results[intent.reservationId]
        return (
          <Box key={intent.reservationId} sx={{ my: 1 }}>
            <Typography>
              Part {intent.partId} — {intent.kind} — {intent.reservationId}
            </Typography>
            <Typography variant="body2">
              {result?.status === 'Completed'
                ? `Completed as attachment ${result.attachmentId}. Its current contents may have changed.`
                : result?.status === 'Cancelled'
                  ? 'Cancelled. This reservation cannot complete.'
                  : result?.status === 'Pending'
                    ? 'Pending. A delayed request may still complete.'
                    : 'Status not checked or uncertain.'}
            </Typography>
            <Stack direction="row" spacing={1}>
              <Button
                disabled={busy}
                onClick={() => void run(intent, false)}
                aria-label={`Check status ${intent.reservationId}`}
              >
                Check status
              </Button>
              <Button
                disabled={
                  busy ||
                  result?.status === 'Cancelled' ||
                  result?.status === 'Completed'
                }
                onClick={() => setCancelIntent(intent)}
                aria-label={`Cancel upload ${intent.reservationId}`}
              >
                Cancel upload
              </Button>
              {(result?.status === 'Cancelled' ||
                result?.status === 'Completed') && (
                <Button
                  disabled={busy}
                  onClick={() => setAckIntent(intent)}
                  aria-label={`Acknowledge upload ${intent.reservationId}`}
                >
                  Acknowledge
                </Button>
              )}
            </Stack>
          </Box>
        )
      })}
      <Dialog
        open={ackIntent !== null}
        onClose={() => !busy && setAckIntent(null)}
      >
        <DialogTitle>Acknowledge upload outcome?</DialogTitle>
        <DialogContent>
          <DialogContentText>
            If completed, check the existing attachment before choosing another
            file; uploading it again creates a duplicate. This removes only the
            browser recovery record, not the attachment or server reservation.
          </DialogContentText>
        </DialogContent>
        <DialogActions>
          <Button disabled={busy} onClick={() => setAckIntent(null)}>
            Keep record
          </Button>
          <Button
            disabled={busy || !ackIntent}
            onClick={() => {
              if (ackIntent) void acknowledge(ackIntent)
            }}
          >
            Confirm acknowledgement
          </Button>
        </DialogActions>
      </Dialog>
      <Dialog
        open={cancelIntent !== null}
        onClose={() => !busy && setCancelIntent(null)}
      >
        <DialogTitle>Cancel reserved upload?</DialogTitle>
        <DialogContent>
          <DialogContentText>
            This prevents this reservation from completing if cancellation wins,
            including when its reserve request has not yet arrived. Only a
            successful cancellation confirms this reservation is fenced. If the
            upload already completed, cancellation will fail; check its status.
            This does not cancel other reservations or legacy uploads.
          </DialogContentText>
        </DialogContent>
        <DialogActions>
          <Button disabled={busy} onClick={() => setCancelIntent(null)}>
            Keep upload
          </Button>
          <Button
            disabled={busy || !cancelIntent}
            onClick={() => {
              if (cancelIntent) void run(cancelIntent, true)
            }}
          >
            Confirm cancellation
          </Button>
        </DialogActions>
      </Dialog>
    </Box>
  )
}
