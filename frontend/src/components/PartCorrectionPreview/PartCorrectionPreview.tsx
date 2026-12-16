import {
  Alert,
  Box,
  Button,
  Checkbox,
  CircularProgress,
  FormControlLabel,
  Radio,
  RadioGroup,
  Stack,
  TextField,
  Typography,
} from '@mui/material'
import { useEffect, useState } from 'react'
import {
  getPartCorrectionPreparation,
  type PartCorrectionPreparation,
} from '../../data/partCorrectionPreparation'
import type { CorrectionDetails } from '../../data/partCorrectionAudit'
import {
  partCorrectionRecoveryAvailable,
  preparePartCorrection,
  preparePartCorrectionCopy,
  retryPartCorrection,
  type CorrectionOwner,
  type CorrectionOutcome,
  type CorrectionRequest,
} from '../../data/partCorrectionRecovery'
import { ApprovalSettingsButton } from '../ApprovalDecision/ApprovalSettingsButton'

export function PartCorrectionPreview({
  partId,
  owner = null,
  onOperationCompleted,
}: {
  partId: number
  owner?: CorrectionOwner | null
  onOperationCompleted?: () => void
}) {
  const [open, setOpen] = useState(false)
  const [dirty, setDirty] = useState(false)
  function toggle() {
    if (
      open &&
      dirty &&
      !window.confirm(
        'Discard this unsaved preview? Any saved operation remains in recovery.',
      )
    )
      return
    setOpen(!open)
    setDirty(false)
  }
  return (
    <Box
      component="section"
      aria-label="Administrator part correction preview"
      sx={{ my: 2 }}
    >
      <Box sx={{ display: 'flex', alignItems: 'center', gap: 1 }}>
        <Typography component="h3" variant="subtitle1">
          Administrator correction preview
        </Typography>
        <ApprovalSettingsButton
          label={open ? 'Close correction preview' : 'Open correction preview'}
          expanded={open}
          onClick={toggle}
        />
      </Box>
      {open && (
        <PreviewEditor
          key={partId}
          partId={partId}
          owner={owner}
          onDirty={setDirty}
          onOperationCompleted={onOperationCompleted}
        />
      )}
    </Box>
  )
}

type LoadState =
  | { kind: 'loading' }
  | { kind: 'error'; message: string }
  | { kind: 'ready'; baseline: PartCorrectionPreparation }

function PreviewEditor({
  partId,
  owner,
  onDirty,
  onOperationCompleted,
}: {
  partId: number
  owner: CorrectionOwner | null
  onDirty: (dirty: boolean) => void
  onOperationCompleted?: () => void
}) {
  const [state, setState] = useState<LoadState>({ kind: 'loading' })
  const [revision, setRevision] = useState(0)
  const [details, setDetails] = useState<CorrectionDetails | null>(null)
  const [reason, setReason] = useState('')
  const [scope, setScope] = useState<'shared' | 'copy'>('shared')
  const [selectedProductId, setSelectedProductId] = useState<number | null>(
    null,
  )
  const [acknowledged, setAcknowledged] = useState(false)
  const [saving, setSaving] = useState(false)
  const [operationError, setOperationError] = useState<string | null>(null)
  const [outcome, setOutcome] = useState<CorrectionOutcome | null>(null)
  const writesEnabled = import.meta.env.VITE_PART_CORRECTION_WRITES === 'true'
  const recoveryEnabled =
    import.meta.env.VITE_PART_CORRECTION_RECOVERY === 'true'
  const recoveryAvailable = partCorrectionRecoveryAvailable(owner)
  const canSave = writesEnabled && recoveryEnabled && recoveryAvailable

  function updateDirty(
    nextDetails: CorrectionDetails | null = details,
    nextReason = reason,
    nextScope: 'shared' | 'copy' = scope,
    nextAcknowledged = acknowledged,
  ) {
    if (state.kind !== 'ready') return
    onDirty(
      Boolean(nextReason) ||
        JSON.stringify(nextDetails) !==
          JSON.stringify(state.baseline.details) ||
        nextScope !== 'shared' ||
        nextAcknowledged,
    )
  }

  useEffect(() => {
    const controller = new AbortController()
    getPartCorrectionPreparation(partId, controller.signal).then(
      (baseline) => {
        if (controller.signal.aborted) return
        setDetails({ ...baseline.details })
        setReason('')
        setScope('shared')
        setSelectedProductId(baseline.products[0]?.id ?? null)
        setAcknowledged(false)
        setSaving(false)
        setOperationError(null)
        setOutcome(null)
        onDirty(false)
        setState({ kind: 'ready', baseline })
      },
      (error: unknown) => {
        if (!controller.signal.aborted)
          setState({
            kind: 'error',
            message:
              error instanceof Error
                ? error.message
                : 'Could not load correction preparation.',
          })
      },
    )
    return () => controller.abort()
  }, [partId, revision, onDirty])

  function reload() {
    if (
      (reason ||
        (state.kind === 'ready' &&
          details &&
          JSON.stringify(details) !==
            JSON.stringify(state.baseline.details))) &&
      !window.confirm(
        'Discard this unsaved correction preview and reload the saved part?',
      )
    )
      return
    setState({ kind: 'loading' })
    setRevision((value) => value + 1)
  }

  function change(key: keyof CorrectionDetails, value: string) {
    if (!details || state.kind !== 'ready') return
    const next = { ...details, [key]: value }
    setDetails(next)
    updateDirty(next)
  }

  async function saveCorrection() {
    if (
      state.kind !== 'ready' ||
      !details ||
      !owner ||
      !canSave ||
      saving ||
      !reason.trim() ||
      !acknowledged ||
      (scope === 'copy' && selectedProductId === null)
    )
      return
    const affectedProducts =
      scope === 'copy'
        ? state.baseline.products.filter(
            (product) => product.id === selectedProductId,
          )
        : state.baseline.products
    const scopeDescription = affectedProducts.length
      ? affectedProducts
          .map((product) => `${product.name} (ID ${product.id})`)
          .join(', ')
      : 'no linked products'
    if (
      !window.confirm(
        scope === 'copy'
          ? `Create a corrected, unsubmitted copy for ${scopeDescription} only? Existing approvals do not establish that the corrected details were reviewed.`
          : `Correct the shared part for all currently linked products: ${scopeDescription}? Existing approvals do not establish that the corrected details were reviewed.`,
      )
    )
      return

    const request: CorrectionRequest = {
      details: { ...details },
      expectedContentToken: state.baseline.contentToken,
      expectedSubmissionId: state.baseline.submissionId,
      expectedRowVersion: state.baseline.rowVersion,
      expectedProductIds: state.baseline.products.map((product) => product.id),
      reason: reason.trim(),
      acknowledgeUnreviewedDetails: true,
    }
    setSaving(true)
    setOperationError(null)
    setOutcome(null)
    try {
      const intent =
        scope === 'copy'
          ? await preparePartCorrectionCopy(
              window.localStorage,
              owner,
              partId,
              selectedProductId!,
              request,
            )
          : await preparePartCorrection(
              window.localStorage,
              owner,
              partId,
              request,
            )
      const result = await retryPartCorrection(
        window.localStorage,
        owner,
        intent,
      )
      setOutcome(result)
      if (result === 'committed') {
        onDirty(false)
        onOperationCompleted?.()
      }
    } catch (error) {
      setOperationError(
        error instanceof Error
          ? error.message
          : 'Correction operation failed. Retain any saved recovery record.',
      )
    } finally {
      setSaving(false)
    }
  }

  return (
    <Box sx={{ my: 1 }}>
      <Alert severity="warning">
        Preview changes are unsaved until you explicitly choose a scope and
        save. Existing approvals do not establish that corrected details were
        reviewed. An operation saved to recovery remains there until you inspect
        its outcome and acknowledge it.
      </Alert>
      {state.kind === 'loading' && (
        <CircularProgress
          size={20}
          aria-label="Loading correction preparation"
        />
      )}
      {state.kind === 'error' && (
        <>
          <Alert severity="error">{state.message}</Alert>
          <Button onClick={reload}>Retry preparation</Button>
        </>
      )}
      {state.kind === 'ready' && details && (
        <Stack spacing={2} sx={{ mt: 2 }}>
          <Typography variant="body2">
            The saved baseline is a point-in-time read, not a reservation. The
            part, attachments, submission or linked products can change.
          </Typography>
          <Typography variant="body2">
            {state.baseline.submissionId
              ? `Current submission: ${state.baseline.submissionId}`
              : 'This part has no current submission.'}
          </Typography>
          <Typography variant="body2">
            Linked products affected by a shared-part correction:
          </Typography>
          {state.baseline.products.length ? (
            <Box component="ul" sx={{ mt: 0 }}>
              {state.baseline.products.map((product) => (
                <li key={product.id}>
                  {product.name} (ID {product.id})
                </li>
              ))}
            </Box>
          ) : (
            <Typography variant="body2">No linked products.</Typography>
          )}
          {state.baseline.products.length > 1 && (
            <Alert severity="warning">
              This part is shared. Review the complete product scope below
              before saving. A shared correction changes metadata for every
              listed product; a copy moves only the selected product to a
              corrected, unsubmitted part.
            </Alert>
          )}
          <Typography component="h4" variant="subtitle2">
            Operation scope
          </Typography>
          <RadioGroup
            aria-label="Correction operation scope"
            value={scope}
            onChange={(event) => {
              const nextScope = event.target.value as 'shared' | 'copy'
              setScope(nextScope)
              updateDirty(details, reason, nextScope)
            }}
          >
            <FormControlLabel
              value="shared"
              control={<Radio disabled={saving} />}
              label={`Correct shared part for all listed products (${state.baseline.products.map((product) => `${product.name} · ID ${product.id}`).join(', ') || 'no linked products'})`}
            />
            {state.baseline.products.length > 1 && (
              <FormControlLabel
                value="copy"
                control={<Radio disabled={saving} />}
                label="Create a corrected, unsubmitted copy for one product"
              />
            )}
          </RadioGroup>
          {scope === 'copy' && state.baseline.products.length > 1 && (
            <RadioGroup
              aria-label="Product to move to corrected copy"
              value={selectedProductId ?? ''}
              onChange={(event) => {
                const nextProductId = Number(event.target.value)
                if (!Number.isSafeInteger(nextProductId)) return
                setSelectedProductId(nextProductId)
                updateDirty(details, reason, scope)
              }}
            >
              {state.baseline.products.map((product) => (
                <FormControlLabel
                  key={product.id}
                  value={product.id}
                  control={<Radio disabled={saving} />}
                  label={`${product.name} (ID ${product.id})`}
                />
              ))}
            </RadioGroup>
          )}
          {(
            ['name', 'description', 'manufacturer', 'designation'] as const
          ).map((field) => (
            <TextField
              key={field}
              label={`Preview ${field}`}
              value={details[field] ?? ''}
              onChange={(event) => change(field, event.target.value)}
              disabled={saving}
              multiline={field === 'description'}
              fullWidth
            />
          ))}
          <TextField
            label="Preview application date (as recorded)"
            value={details.applicationDate}
            onChange={(event) => change('applicationDate', event.target.value)}
            disabled={saving}
            fullWidth
            helperText="The original timestamp is shown without converting its time zone or precision."
          />
          <TextField
            label="Preview correction reason"
            value={reason}
            onChange={(event) => {
              setReason(event.target.value)
              updateDirty(details, event.target.value)
            }}
            disabled={saving}
            multiline
            fullWidth
          />
          {writesEnabled && (
            <FormControlLabel
              control={
                <Checkbox
                  checked={acknowledged}
                  disabled={saving}
                  onChange={(event) => {
                    setAcknowledged(event.target.checked)
                    updateDirty(details, reason, scope, event.target.checked)
                  }}
                />
              }
              label="I acknowledge that existing approvals do not establish that these corrected details were reviewed."
            />
          )}
          {!writesEnabled && (
            <Alert severity="info">
              Saving is disabled. The experimental VITE_PART_CORRECTION_WRITES
              flag is off.
            </Alert>
          )}
          {writesEnabled && !recoveryEnabled && (
            <Alert severity="warning">
              Saving requires VITE_PART_CORRECTION_RECOVERY=true so every
              operation has browser recovery.
            </Alert>
          )}
          {writesEnabled && recoveryEnabled && !recoveryAvailable && (
            <Alert severity="warning">
              Saving is unavailable until a complete administrator identity,
              shared local storage and browser Web Locks are available.
            </Alert>
          )}
          {operationError && <Alert severity="error">{operationError}</Alert>}
          {outcome === 'committed' && (
            <Alert severity="success">
              {scope === 'copy'
                ? 'Copy operation committed. Inspect the selected product, new part and audit. Its recovery record is retained.'
                : 'Shared correction committed. Inspect the current part and audit. Its recovery record is retained.'}
            </Alert>
          )}
          {outcome === 'cancelled' && (
            <Alert severity="warning">
              This operation ID was already fenced; no new correction was made.
              The recovery record is retained.
            </Alert>
          )}
          <Stack direction="row" spacing={1}>
            <Button
              onClick={saveCorrection}
              disabled={
                !canSave ||
                saving ||
                !reason.trim() ||
                !acknowledged ||
                (scope === 'copy' && selectedProductId === null) ||
                outcome !== null ||
                operationError !== null
              }
            >
              {saving ? 'Saving correction operation…' : 'Save correction'}
            </Button>
            <Button onClick={reload} disabled={saving}>
              Reload saved baseline
            </Button>
          </Stack>
        </Stack>
      )}
    </Box>
  )
}
