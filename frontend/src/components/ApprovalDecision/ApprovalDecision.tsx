import { Alert, Box, Button, Stack, TextField, Typography } from '@mui/material'
import { useEffect, useRef, useState, type ReactNode } from 'react'
import { partsApi } from '../../data/partsApi'
import { steps, type PartApprovalState } from '../ApprovalStatus/approvalUtils'

type Decision = 'Ok' | 'Stop' | 'Pending'
type Choice = {
  stepKey: string
  stepName: string
  status: Decision
  submissionId: string
  rowVersion: string
  locks: boolean
}
type Props = {
  partId: number
  roles: string[]
  state: PartApprovalState | undefined
  onBusyChange: (busy: boolean) => void
  onRefresh: () => void
  advanced?: boolean
  settings?: ReactNode
  backControl?: ReactNode
}

export function ApprovalDecision({
  partId,
  roles,
  state,
  onBusyChange,
  onRefresh,
  advanced = false,
  settings,
  backControl,
}: Props) {
  const [choice, setChoice] = useState<Choice | null>(null)
  const [reason, setReason] = useState('')
  const [busy, setBusy] = useState(false)
  const [refreshing, setRefreshing] = useState(false)
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(
    null,
  )
  const inFlight = useRef(false)
  const latestState = useRef(state)
  const stateBeforeRefresh = useRef(state)
  const submission = state?.kind === 'loaded' ? state.submission : null
  const statusesValid =
    !!submission &&
    submission.steps.every((step) =>
      ['Pending', 'Stop', 'Ok'].includes(step.status),
    )
  const firstIncomplete =
    submission?.steps.findIndex((step) => step.status !== 'Ok') ?? -1
  const current =
    firstIncomplete >= 0 ? submission?.steps[firstIncomplete] : undefined
  const previous =
    submission?.steps[
      firstIncomplete >= 0 ? firstIncomplete - 1 : submission.steps.length - 1
    ]
  const allowed = (step: typeof current) =>
    !!step &&
    Array.isArray(step.reviewerRoles) &&
    step.reviewerRoles.some((required) =>
      roles.some((role) => role.toLowerCase() === required.toLowerCase()),
    )
  const ready =
    !!submission?.isCurrent &&
    !!submission.submissionId &&
    !!submission.rowVersion &&
    statusesValid &&
    !busy &&
    !refreshing &&
    !choice
  const choose = (step: NonNullable<typeof current>, status: Decision) => {
    if (!submission) return
    setChoice({
      stepKey: step.key,
      stepName: steps.find(({ key }) => key === step.key)?.label ?? step.name,
      status,
      submissionId: submission.submissionId,
      rowVersion: submission.rowVersion,
      locks: step.locksPartWhenApproved,
    })
    setMessage(null)
  }

  useEffect(() => {
    latestState.current = state
    if (refreshing && state && state !== stateBeforeRefresh.current) {
      setRefreshing(false)
    }
  }, [refreshing, state])

  const submit = async () => {
    if (
      inFlight.current ||
      !choice ||
      !submission ||
      !statusesValid ||
      refreshing ||
      submission.submissionId !== choice.submissionId ||
      submission.rowVersion !== choice.rowVersion
    )
      return
    inFlight.current = true
    setBusy(true)
    onBusyChange(true)
    setMessage(null)
    try {
      const result = await partsApi.decideApproval(
        choice.submissionId,
        choice.rowVersion,
        choice.stepKey,
        choice.status,
        reason.trim() || null,
      )
      if (
        typeof result?.changed !== 'boolean' ||
        result.submission?.submissionId !== choice.submissionId ||
        result.submission.partId !== partId ||
        !Array.isArray(result.submission.steps)
      ) {
        throw new Error('The server returned an invalid decision response.')
      }
      setMessage({
        ok: true,
        text: result.changed
          ? `${choice.stepName} decision recorded: ${choice.status}.`
          : 'No status change was recorded.',
      })
    } catch (error) {
      const detail = error instanceof Error ? error.message : 'Unknown error'
      setMessage({
        ok: false,
        text: `Decision could not be confirmed: ${detail}. The request may have succeeded or be delayed. Inspect the refreshed status and workflow audit before trying again.`,
      })
    } finally {
      setChoice(null)
      setReason('')
      stateBeforeRefresh.current = latestState.current
      setRefreshing(true)
      onRefresh()
      setBusy(false)
      onBusyChange(false)
      inFlight.current = false
    }
  }

  return (
    <Box sx={{ my: 2 }}>
      {advanced && (
        <Box sx={{ display: 'flex', alignItems: 'center', gap: 1 }}>
          <Typography component="h3" variant="subtitle1">
            Review approval
          </Typography>
          {backControl}
        </Box>
      )}
      {advanced && (
        <Typography variant="body2" sx={{ mb: 1 }}>
          Review steps in order. Withdrawing an earlier Ok resets later steps to
          Pending. Statuses refer to a submitted snapshot, not necessarily the
          current part shown here.
        </Typography>
      )}
      {message && (
        <Alert severity={message.ok ? 'success' : 'error'} sx={{ my: 1 }}>
          {message.text}
        </Alert>
      )}
      {!state && <Typography>Loading approval status...</Typography>}
      {state?.kind === 'error' && (
        <Alert severity="error">
          Approval status is unavailable. Use Refresh review status before
          reviewing.
        </Alert>
      )}
      {state?.kind === 'loaded' && !state.submission && (
        <Typography>This part has not been submitted.</Typography>
      )}
      {submission && !submission.isCurrent && (
        <Alert severity="warning">
          This submission is no longer current. Refresh status before reviewing.
        </Alert>
      )}
      {submission && !statusesValid && (
        <Alert severity="error">
          An approval step has an unknown status. Refresh review status before
          reviewing.
        </Alert>
      )}
      {!advanced && (
        <Stack direction="row" spacing={1} sx={{ overflowX: 'auto', pb: 1 }}>
          <Button
            variant="outlined"
            disabled={!ready || !allowed(previous) || previous?.status !== 'Ok'}
            onClick={() => previous && choose(previous, 'Pending')}
          >
            Return
          </Button>
          <Button
            variant="contained"
            color="warning"
            disabled={
              !ready || !allowed(current) || current?.status === 'Pending'
            }
            onClick={() => current && choose(current, 'Pending')}
          >
            Pending
          </Button>
          <Button
            variant="contained"
            color="error"
            disabled={!ready || !allowed(current) || current?.status === 'Stop'}
            onClick={() => current && choose(current, 'Stop')}
          >
            Stop
          </Button>
          <Button
            variant="contained"
            color="success"
            disabled={
              !ready ||
              !allowed(current) ||
              !['Pending', 'Stop'].includes(current?.status ?? '')
            }
            onClick={() => current && choose(current, 'Ok')}
          >
            Forward
          </Button>
          {settings}
        </Stack>
      )}
      {advanced &&
        submission?.steps.map((step, index) => {
          const allowed =
            Array.isArray(step.reviewerRoles) &&
            step.reviewerRoles.some((required) =>
              roles.some(
                (role) => role.toLowerCase() === required.toLowerCase(),
              ),
            )
          const priorOk = submission.steps
            .slice(0, index)
            .every((previous) => previous.status === 'Ok')
          const enabled =
            submission.isCurrent &&
            !!submission.submissionId &&
            !!submission.rowVersion &&
            statusesValid &&
            allowed &&
            priorOk &&
            !busy &&
            !refreshing &&
            !choice
          const label =
            steps.find(({ key }) => key === step.key)?.label ?? step.name
          return (
            <Box key={step.key} sx={{ mb: 1 }}>
              <Typography variant="body2">
                {label}: {step.status}
                {!priorOk
                  ? ' (earlier steps must be Ok)'
                  : !allowed
                    ? ' (review role required)'
                    : ''}
              </Typography>
              <Stack
                direction="row"
                spacing={1}
                sx={{ flexWrap: 'wrap', rowGap: 1 }}
              >
                {(['Pending', 'Stop', 'Ok'] as const).map((next) => (
                  <Button
                    key={next}
                    size="small"
                    variant="contained"
                    color={
                      next === 'Ok'
                        ? 'success'
                        : next === 'Stop'
                          ? 'error'
                          : 'warning'
                    }
                    disabled={!enabled || step.status === next}
                    aria-label={`${label}: set ${next}`}
                    onClick={() => {
                      setChoice({
                        stepKey: step.key,
                        stepName: label,
                        status: next,
                        submissionId: submission.submissionId,
                        rowVersion: submission.rowVersion,
                        locks: step.locksPartWhenApproved,
                      })
                      setMessage(null)
                    }}
                  >
                    {next === 'Ok' ? 'Approve' : next}
                  </Button>
                ))}
              </Stack>
            </Box>
          )
        })}
      {choice && (
        <Box role="group" aria-label="Confirm approval decision" sx={{ mt: 2 }}>
          <Typography>
            Set {choice.stepName} to {choice.status}?
          </Typography>
          {choice.status === 'Ok' && choice.locks && (
            <Alert severity="warning">
              Approving this step permanently locks the part in this workflow;
              changing the status later does not unlock it.
            </Alert>
          )}
          {choice.status !== 'Ok' && (
            <Alert severity="warning">
              This resets all later steps to Pending. A part already locked by
              approval remains locked.
            </Alert>
          )}
          <TextField
            label="Decision reason (optional)"
            multiline
            fullWidth
            value={reason}
            onChange={(event) => setReason(event.target.value)}
            disabled={busy}
            slotProps={{ htmlInput: { maxLength: 2000 } }}
            sx={{ my: 1 }}
          />
          {(submission?.submissionId !== choice.submissionId ||
            submission?.rowVersion !== choice.rowVersion) && (
            <Alert severity="warning">
              The submission changed. Cancel and review the refreshed status.
            </Alert>
          )}
          <Stack direction="row" spacing={1}>
            <Button
              disabled={busy}
              onClick={() => {
                setChoice(null)
                setReason('')
              }}
            >
              Cancel decision
            </Button>
            <Button
              variant="contained"
              disabled={
                busy ||
                refreshing ||
                !statusesValid ||
                submission?.submissionId !== choice.submissionId ||
                submission?.rowVersion !== choice.rowVersion
              }
              onClick={submit}
            >
              {busy ? 'Recording...' : 'Confirm decision'}
            </Button>
          </Stack>
        </Box>
      )}
    </Box>
  )
}
