import { Box, Stack, Tooltip, Typography } from '@mui/material'
import { Fragment } from 'react'
import { steps, stepStatus, type PartApprovalState } from './approvalUtils'

export function ApprovalStatus({
  state,
  detailed = false,
}: {
  state: PartApprovalState | undefined
  detailed?: boolean
}) {
  const submission = state?.kind === 'loaded' ? state.submission : null
  const firstIncomplete = submission?.isCurrent
    ? submission.steps.find((step) => step.status !== 'Ok')
    : undefined
  const currentKey =
    firstIncomplete?.status === 'Pending' || firstIncomplete?.status === 'Stop'
      ? firstIncomplete.key
      : undefined

  return (
    <Stack
      direction="row"
      spacing={1}
      aria-label="Approval status"
      sx={{
        alignItems: 'center',
        ...(detailed && { flexWrap: 'wrap', rowGap: 1, my: 1 }),
      }}
    >
      {steps.map(({ key, label }, index) => {
        const status = stepStatus(state, key)
        const current = key === currentKey
        const notYetActive = status === 'Pending' && !!currentKey && !current
        const color =
          status === 'Ok'
            ? 'success.main'
            : status === 'Stop'
              ? 'error.main'
              : status === 'Pending' && current
                ? '#edc12c'
                : 'grey.700'
        const position = current
          ? 'Current approval'
          : notYetActive
            ? 'Not yet active'
            : undefined
        return (
          <Fragment key={key}>
            {detailed && index > 0 && (
              <Box
                component="span"
                aria-hidden="true"
                sx={{ fontSize: 28, fontWeight: 'bold' }}
              >
                {'\u2192'}
              </Box>
            )}
            <Tooltip
              title={`${label}: ${status}${position ? ` (${position})` : ''}`}
            >
              <Box
                role="img"
                aria-label={`${label}: ${status}`}
                aria-description={position}
                sx={{
                  width: detailed ? 88 : 18,
                  height: detailed ? 88 : 18,
                  flexShrink: 0,
                  borderRadius: '50%',
                  bgcolor: color,
                  border: current ? '3px solid black' : 'none',
                  display: 'flex',
                  alignItems: 'center',
                  justifyContent: 'center',
                  textAlign: 'center',
                  color:
                    status === 'Pending' && current
                      ? 'common.black'
                      : 'common.white',
                  fontWeight: 'bold',
                  fontSize: 12,
                  overflowWrap: 'anywhere',
                  p: detailed ? 0.5 : 0,
                }}
              >
                {detailed && (
                  <span>
                    {label}
                    <br />
                    {notYetActive ? 'Not yet active' : status}
                    {current && (
                      <>
                        <br />
                        Current
                      </>
                    )}
                  </span>
                )}
              </Box>
            </Tooltip>
          </Fragment>
        )
      })}
      {state?.kind === 'error' && (
        <Typography variant="caption" color="error">
          Unavailable
        </Typography>
      )}
    </Stack>
  )
}
