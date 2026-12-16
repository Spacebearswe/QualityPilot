import { Alert, Box, Button, Stack, Typography } from '@mui/material'
import { useCallback, useEffect, useRef, useState } from 'react'
import {
  acknowledgePartCreation,
  cancelPartCreation,
  getPartCreationStatus,
  listPartCreationIntents,
  retryPartCreation,
  type PartCreationIntent,
  type PartCreationResult,
} from '../../data/partCreationRecovery'
import type { UploadOwner } from '../../data/uploadRecovery'

function readRecords(owner: UploadOwner | null): {
  intents: PartCreationIntent[]
  error: string | null
} {
  if (!owner)
    return {
      intents: [],
      error:
        'A complete signed-in identity is required for creation recovery. Creation is disabled.',
    }
  try {
    return {
      intents: listPartCreationIntents(window.localStorage, owner),
      error: null,
    }
  } catch (reason) {
    return {
      intents: [],
      error:
        reason instanceof Error
          ? reason.message
          : 'Unable to read creation recovery records.',
    }
  }
}

export function PartCreationRecovery({
  owner,
  busy,
  onBusyChange,
  onRefreshParts,
  onAcknowledged,
}: {
  owner: UploadOwner | null
  busy: boolean
  onBusyChange: (busy: boolean) => void
  onRefreshParts: () => void
  onAcknowledged: (intent: PartCreationIntent) => void
}) {
  const [initial] = useState(() => readRecords(owner))
  const [intents, setIntents] = useState<PartCreationIntent[]>(initial.intents)
  const [results, setResults] = useState<Record<string, PartCreationResult>>({})
  const [error, setError] = useState<string | null>(initial.error)
  const active = useRef(false)
  const mounted = useRef(false)
  const userId = owner?.userId
  const identityProvider = owner?.identityProvider

  const reload = useCallback(() => {
    setResults({})
    const records = readRecords(
      userId && identityProvider ? { userId, identityProvider } : null,
    )
    setIntents(records.intents)
    setError(records.error)
  }, [userId, identityProvider])

  useEffect(() => {
    mounted.current = true
    window.addEventListener('storage', reload)
    return () => {
      mounted.current = false
      window.removeEventListener('storage', reload)
    }
  }, [reload])

  async function run(
    intent: PartCreationIntent,
    operation: 'status' | 'retry' | 'cancel' | 'acknowledge',
  ) {
    if (!owner || active.current || busy) return
    if (
      operation === 'retry' &&
      !window.confirm(
        'Retry the original creation with the same request ID and details? No attachments will be uploaded.',
      )
    )
      return
    if (
      operation === 'cancel' &&
      !window.confirm(
        'Cancel this creation request? If it already completed, cancellation will return the completed result instead.',
      )
    )
      return
    const result = results[intent.requestId]
    if (
      operation === 'acknowledge' &&
      (!result ||
        !window.confirm(
          'Remove this browser recovery record after rechecking the server? Inspect the current part first if completed. Any open create form for this product and its selected files will be closed. This does not prevent other requests or new IDs from creating duplicates.',
        ))
    )
      return
    active.current = true
    onBusyChange(true)
    setError(null)
    if (operation !== 'acknowledge')
      setResults((previous) => {
        const next = { ...previous }
        delete next[intent.requestId]
        return next
      })
    try {
      if (operation === 'acknowledge' && result) {
        await acknowledgePartCreation(
          window.localStorage,
          owner,
          intent,
          result,
        )
        if (mounted.current) {
          onAcknowledged(intent)
          reload()
        }
      } else {
        const current =
          operation === 'status'
            ? await getPartCreationStatus(window.localStorage, owner, intent)
            : operation === 'retry'
              ? await retryPartCreation(window.localStorage, owner, intent)
              : await cancelPartCreation(window.localStorage, owner, intent)
        setResults((previous) => ({ ...previous, [intent.requestId]: current }))
      }
    } catch (reason) {
      setError(
        reason instanceof Error
          ? reason.message
          : 'Creation recovery failed; the outcome is uncertain.',
      )
    } finally {
      active.current = false
      onBusyChange(false)
    }
  }

  return (
    <Box component="section" aria-label="Part creation recovery" sx={{ mb: 2 }}>
      <Typography variant="h6">Part creation recovery</Typography>
      <Typography variant="body2">
        Records belong to this browser and signed-in user and may refer to other
        products. A missing status does not stop a delayed request. A completed
        result is a historical snapshot, not proof of the current part or
        product link. Refresh and inspect current parts before editing or
        uploading attachments. This does not coordinate other tabs, devices,
        hosts or new request IDs.
      </Typography>
      {error && (
        <Alert severity="error">
          {error} Do not start another create until the record is reviewed.
        </Alert>
      )}
      <Button onClick={reload} disabled={busy}>
        Reload creation records
      </Button>
      <Button onClick={onRefreshParts} disabled={busy}>
        Refresh parts
      </Button>
      {intents.map((intent) => {
        const result = results[intent.requestId]
        return (
          <Box key={intent.requestId} sx={{ my: 1 }}>
            <Typography>
              Product {intent.productId} — {intent.details.name} —{' '}
              {intent.requestId}
            </Typography>
            <Typography variant="body2">
              {result?.status === 'Completed'
                ? `Completed as part ${result.part?.id}; inspect current state before proceeding.`
                : result?.status === 'Cancelled'
                  ? 'Cancelled; this request ID is fenced.'
                  : 'Status not checked or uncertain.'}
            </Typography>
            <Stack direction="row" spacing={1} sx={{ flexWrap: 'wrap' }}>
              <Button
                disabled={busy}
                onClick={() => void run(intent, 'status')}
                aria-label={`Check creation ${intent.requestId}`}
              >
                Check status
              </Button>
              <Button
                disabled={busy}
                onClick={() => void run(intent, 'retry')}
                aria-label={`Retry creation ${intent.requestId}`}
              >
                Retry same request
              </Button>
              <Button
                disabled={busy}
                onClick={() => void run(intent, 'cancel')}
                aria-label={`Cancel creation ${intent.requestId}`}
              >
                Cancel request
              </Button>
              <Button
                disabled={busy || !result}
                onClick={() => void run(intent, 'acknowledge')}
                aria-label={`Acknowledge creation ${intent.requestId}`}
              >
                Acknowledge
              </Button>
            </Stack>
          </Box>
        )
      })}
    </Box>
  )
}
