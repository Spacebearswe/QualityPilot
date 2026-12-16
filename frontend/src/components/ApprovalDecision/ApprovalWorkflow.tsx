import { Box, Button, IconButton, SvgIcon, Typography } from '@mui/material'
import { useState } from 'react'
import type { PartApprovalState } from '../ApprovalStatus/approvalUtils'
import { ApprovalStatus } from '../ApprovalStatus/ApprovalStatus'
import { ApprovalDecision } from './ApprovalDecision'
import { ApprovalSettingsButton } from './ApprovalSettingsButton'

type Props = {
  partId: number
  roles: string[]
  state: PartApprovalState | undefined
  onBusyChange: (busy: boolean) => void
  onRefresh: () => void
}

export function ApprovalWorkflow({
  partId,
  roles,
  state,
  onBusyChange,
  onRefresh,
}: Props) {
  const [advanced, setAdvanced] = useState(false)
  const [busy, setBusy] = useState(false)
  const admin = roles.some((role) => role.toLowerCase() === 'admin')
  const settings = admin && (
    <ApprovalSettingsButton
      label="Approval settings"
      disabled={busy}
      onClick={() => setAdvanced(true)}
    />
  )
  return (
    <Box>
      {(!advanced || !admin) && (
        <>
          <Typography variant="subtitle1">Approval status</Typography>
          <ApprovalStatus state={state} detailed />
        </>
      )}
      <ApprovalDecision
        key={advanced && admin ? 'advanced' : 'standard'}
        partId={partId}
        roles={roles}
        state={state}
        advanced={advanced && admin}
        onBusyChange={(value) => {
          setBusy(value)
          onBusyChange(value)
        }}
        onRefresh={onRefresh}
        settings={settings}
        backControl={
          <IconButton
            aria-label="Close approval settings"
            disabled={busy}
            onClick={() => setAdvanced(false)}
            sx={{
              bgcolor: 'common.white',
              border: 1,
              borderColor: 'divider',
              borderRadius: 1,
            }}
          >
            <SvgIcon>
              <path d="M20 11H7.83l5.59-5.59L12 4l-8 8 8 8 1.41-1.41L7.83 13H20v-2z" />
            </SvgIcon>
          </IconButton>
        }
      />
      <Button size="small" disabled={busy} onClick={onRefresh}>
        Refresh review status
      </Button>
    </Box>
  )
}
