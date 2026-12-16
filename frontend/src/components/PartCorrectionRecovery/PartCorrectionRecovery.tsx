import { Alert, Box, Button, Stack, Typography } from '@mui/material'
import { useCallback, useEffect, useRef, useState } from 'react'
import {
  acknowledgePartCorrection,
  cancelPartCorrection,
  correctionRequest,
  listPartCorrectionIntents,
  retryPartCorrection,
  subscribeToPartCorrectionRecoveryChanges,
  type CorrectionOutcome,
  type CorrectionOwner,
  type PartCorrectionIntent,
} from '../../data/partCorrectionRecovery'

export function PartCorrectionRecovery({
  owner,
}: {
  owner: CorrectionOwner | null
}) {
  const [intents, setIntents] = useState<PartCorrectionIntent[]>([])
  const [outcomes, setOutcomes] = useState<Record<string, CorrectionOutcome>>(
    {},
  )
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const active = useRef(false)
  const userId = owner?.userId
  const identityProvider = owner?.identityProvider
  const userDetails = owner?.userDetails
  const reload = useCallback(() => {
    setOutcomes({})
    try {
      if (!userId || !identityProvider || !userDetails)
        throw new Error(
          'A complete administrator identity is required for correction recovery.',
        )
      setIntents(
        listPartCorrectionIntents(window.localStorage, {
          userId,
          identityProvider,
          userDetails,
        }),
      )
      setError(null)
    } catch (reason) {
      setIntents([])
      setError(
        reason instanceof Error
          ? reason.message
          : 'Could not read correction recovery records.',
      )
    }
  }, [userId, identityProvider, userDetails])

  useEffect(() => {
    reload()
    window.addEventListener('storage', reload)
    const unsubscribe = subscribeToPartCorrectionRecoveryChanges(reload)
    return () => {
      window.removeEventListener('storage', reload)
      unsubscribe()
    }
  }, [reload])

  async function run(
    intent: PartCorrectionIntent,
    action: 'retry' | 'cancel' | 'acknowledge',
  ) {
    if (!owner || active.current) return
    const outcome = outcomes[intent.operationId]
    const operationName = intent.kind === 'copy' ? 'copy' : 'correction'
    const message =
      action === 'retry'
        ? `Retry the original ${operationName} with the same operation ID? Existing approvals do not establish that corrected details were reviewed.`
        : action === 'cancel'
          ? `Cancel this ${operationName}? If it already committed, the committed outcome will be returned instead.`
          : 'Recheck the outcome and remove this browser record? Inspect the current part and audit first. This cannot prevent other operations or requests from other devices.'
    if ((action === 'acknowledge' && !outcome) || !window.confirm(message))
      return
    active.current = true
    setBusy(true)
    setError(null)
    if (action !== 'acknowledge')
      setOutcomes((previous) => {
        const next = { ...previous }
        delete next[intent.operationId]
        return next
      })
    try {
      if (action === 'acknowledge' && outcome) {
        await acknowledgePartCorrection(
          window.localStorage,
          owner,
          intent,
          outcome,
        )
        reload()
      } else {
        const result =
          action === 'retry'
            ? await retryPartCorrection(window.localStorage, owner, intent)
            : await cancelPartCorrection(window.localStorage, owner, intent)
        setOutcomes((previous) => ({
          ...previous,
          [intent.operationId]: result,
        }))
      }
    } catch (reason) {
      setOutcomes((previous) => {
        const next = { ...previous }
        delete next[intent.operationId]
        return next
      })
      setError(
        reason instanceof Error
          ? reason.message
          : 'Part correction recovery failed. Retain the record.',
      )
    } finally {
      active.current = false
      setBusy(false)
    }
  }

  if (!error && intents.length === 0) return null
  return (
    <Box
      component="section"
      aria-label="Part correction recovery"
      sx={{ mb: 2 }}
    >
      <Typography variant="h6">Part correction recovery</Typography>
      <Typography variant="body2">
        These records belong to this browser and signed-in administrator. A
        missing audit entry or failed request does not stop a delayed operation.
        A committed result is historical; inspect the current part and audit.
        Cancellation only fences this operation ID on compatible hosts, not
        other requests, tabs or devices. Existing approvals do not establish
        that corrected details were reviewed.
      </Typography>
      {error && (
        <Alert severity="error">
          {error} Do not start another part correction operation until the
          record is reviewed.
        </Alert>
      )}
      <Button onClick={reload} disabled={busy}>
        Reload recovery records
      </Button>
      {intents.map((intent) => {
        const request = correctionRequest(intent)
        const outcome = outcomes[intent.operationId]
        const identityChanged = owner?.userDetails !== intent.owner.userDetails
        return (
          <Box key={intent.operationId} sx={{ my: 1 }}>
            <Typography>
              {intent.kind === 'copy'
                ? `Copy for product ${intent.productId} from part ${intent.partId}`
                : `Part ${intent.partId}`}{' '}
              — {request.details.name} — {intent.operationId}
            </Typography>
            <Typography variant="body2">
              Reason: {request.reason}.{' '}
              {intent.kind === 'copy'
                ? `Only product ${intent.productId} was selected to move to a corrected, unsubmitted copy. Confirmed source product IDs: ${request.expectedProductIds.join(', ') || 'none'}.`
                : `Affected product IDs: ${request.expectedProductIds.join(', ') || 'none'}.`}
            </Typography>
            <Typography variant="body2">
              Description: {request.details.description || '(empty)'}
            </Typography>
            <Typography variant="body2">
              Manufacturer: {request.details.manufacturer || '(empty)'}
            </Typography>
            <Typography variant="body2">
              Designation: {request.details.designation || '(empty)'}
            </Typography>
            <Typography variant="body2">
              Application date: {request.details.applicationDate}
            </Typography>
            <Typography variant="body2">
              Submission: {request.expectedSubmissionId ?? 'none'}
            </Typography>
            <Typography variant="body2">
              {outcome === 'committed'
                ? intent.kind === 'copy'
                  ? 'Copy committed; inspect the source part, selected product and copy audit before proceeding.'
                  : 'Committed; inspect current part and audit before proceeding.'
                : outcome === 'cancelled'
                  ? 'Cancelled; this operation ID is fenced.'
                  : 'Outcome uncertain.'}
            </Typography>
            {identityChanged && (
              <Alert severity="warning">
                Your display identity changed. The original request cannot be
                retried or cancelled under the current identity; retain this
                record and contact an administrator.
              </Alert>
            )}
            <Stack direction="row" spacing={1} sx={{ flexWrap: 'wrap' }}>
              <Button
                disabled={busy || identityChanged}
                onClick={() => void run(intent, 'retry')}
                aria-label={`Retry ${intent.kind === 'copy' ? 'copy' : 'correction'} ${intent.operationId}`}
              >
                Retry same request
              </Button>
              <Button
                disabled={busy || identityChanged}
                onClick={() => void run(intent, 'cancel')}
                aria-label={`Cancel ${intent.kind === 'copy' ? 'copy' : 'correction'} ${intent.operationId}`}
              >
                Cancel request
              </Button>
              <Button
                disabled={busy || identityChanged || !outcome}
                onClick={() => void run(intent, 'acknowledge')}
                aria-label={`Acknowledge ${intent.kind === 'copy' ? 'copy' : 'correction'} ${intent.operationId}`}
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
