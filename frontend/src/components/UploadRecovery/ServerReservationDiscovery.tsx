import { Alert, Box, Button, Stack, TextField, Typography } from '@mui/material'
import { useState } from 'react'
import {
  listServerUploadReservations,
  restoreUploadIntent,
  type UploadIntent,
  type UploadOwner,
  type UploadReservationPage,
} from '../../data/uploadRecovery'

export function ServerReservationDiscovery({
  owner,
  parts,
  intents,
  onRestored,
}: {
  owner: UploadOwner
  parts: { id: number; name: string }[]
  intents: UploadIntent[]
  onRestored: () => void
}) {
  const [partInput, setPartInput] = useState('')
  const [page, setPage] = useState<UploadReservationPage | null>(null)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const partId = Number(partInput)
  const validPart =
    /^[1-9][0-9]*$/.test(partInput) &&
    Number.isSafeInteger(partId) &&
    partId <= 2147483647

  async function load(offset: number) {
    if (!validPart || busy) return
    setBusy(true)
    setError(null)
    setPage(null)
    try {
      setPage(await listServerUploadReservations(partId, offset))
    } catch (reason) {
      setError(
        reason instanceof Error
          ? reason.message
          : 'Unable to list reservations.',
      )
    } finally {
      setBusy(false)
    }
  }

  function restore(reservation: UploadReservationPage['items'][number]) {
    try {
      setError(null)
      restoreUploadIntent(window.localStorage, owner, reservation)
      onRestored()
    } catch (reason) {
      setError(
        reason instanceof Error
          ? reason.message
          : 'Unable to restore the recovery record.',
      )
    }
  }

  return (
    <Box sx={{ my: 2 }}>
      <Typography variant="subtitle1">Find server reservations</Typography>
      <Typography variant="body2">
        Select a part or enter a saved part ID to find this user's server
        records, including previously acknowledged records. An empty list or
        pending status cannot prove a delayed request has stopped. Pages may
        miss or repeat records if reservations change. Completed does not
        guarantee the current attachment is unchanged. Discovery does not
        automatically block uploads or restore browser records.
      </Typography>
      {parts.length > 0 && (
        <Box component="label">
          Part from this product{' '}
          <select
            aria-label="Part from this product"
            disabled={busy}
            value={
              parts.some((part) => String(part.id) === partInput)
                ? partInput
                : ''
            }
            onChange={(event) => {
              setPartInput(event.target.value)
              setPage(null)
              setError(null)
            }}
          >
            <option value="">Select a part</option>
            {parts.map((part) => (
              <option key={part.id} value={part.id}>
                {part.name} (ID {part.id})
              </option>
            ))}
          </select>
        </Box>
      )}
      <Stack direction="row" spacing={1} sx={{ my: 1, alignItems: 'center' }}>
        <TextField
          label="Part ID"
          value={partInput}
          disabled={busy}
          onChange={(event) => {
            setPartInput(event.target.value)
            setPage(null)
            setError(null)
          }}
          slotProps={{ htmlInput: { inputMode: 'numeric' } }}
          size="small"
        />
        <Button disabled={!validPart || busy} onClick={() => void load(0)}>
          Find reservations
        </Button>
      </Stack>
      {error && (
        <Alert severity="error">
          {error} Do not assume the upload is safe to retry.
        </Alert>
      )}
      {page && (
        <Box>
          {page.items.length === 0 && (
            <Typography>No reservations found on this page.</Typography>
          )}
          {page.items.map((reservation) => {
            const stored = intents.some(
              (intent) =>
                intent.reservationId === reservation.reservationId &&
                intent.partId === reservation.partId &&
                intent.kind === reservation.kind,
            )
            return (
              <Box key={reservation.reservationId} sx={{ my: 1 }}>
                <Typography>
                  {reservation.kind} — {reservation.reservationId} —{' '}
                  {reservation.status}
                  {reservation.attachmentId !== null
                    ? ` (attachment ${reservation.attachmentId})`
                    : ''}
                </Typography>
                {stored ? (
                  <Typography variant="body2">
                    Already in browser recovery.
                  </Typography>
                ) : (
                  <Button
                    disabled={busy}
                    onClick={() => restore(reservation)}
                    aria-label={`Restore recovery record ${reservation.reservationId}`}
                  >
                    Restore recovery record
                  </Button>
                )}
              </Box>
            )
          })}
          {page.nextOffset !== null && (
            <Button
              disabled={busy}
              onClick={() => {
                if (page.nextOffset !== null) void load(page.nextOffset)
              }}
            >
              Next page
            </Button>
          )}
        </Box>
      )}
    </Box>
  )
}
