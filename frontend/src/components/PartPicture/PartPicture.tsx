import { Alert, Box, CircularProgress, Typography } from '@mui/material'
import { useEffect, useState } from 'react'
import { partsApi, type PartPicture as Picture } from '../../data/partsApi'

type State =
  | { kind: 'loading' }
  | { kind: 'empty' }
  | { kind: 'error' }
  | { kind: 'loaded'; picture: Picture; url: string }

export function PartPicture({ partId }: { partId: number }) {
  const [state, setState] = useState<State>({ kind: 'loading' })
  useEffect(() => {
    let active = true
    let url: string | null = null
    const controller = new AbortController()
    async function load() {
      try {
        const pictures = await partsApi.pictures(partId)
        const picture = pictures
          .filter((item) => item.replacedByPictureId === 0)
          .sort(
            (a, b) => b.createdAt.localeCompare(a.createdAt) || b.id - a.id,
          )[0]
        if (!picture) {
          if (active) setState({ kind: 'empty' })
          return
        }
        const response = await fetch(partsApi.pictureUrl(picture.id), {
          signal: controller.signal,
        })
        if (!response.ok) throw new Error('Picture request failed')
        const blob = await response.blob()
        if (!active) return
        url = URL.createObjectURL(blob)
        setState({ kind: 'loaded', picture, url })
      } catch {
        if (active) setState({ kind: 'error' })
      }
    }
    void load()
    return () => {
      active = false
      controller.abort()
      if (url) URL.revokeObjectURL(url)
    }
  }, [partId])
  return (
    <Box sx={{ mb: 2 }}>
      <Typography component="h3" variant="subtitle1">
        Part picture
      </Typography>
      {state.kind === 'loading' && (
        <CircularProgress size={20} aria-label="Loading part picture" />
      )}
      {state.kind === 'empty' && (
        <Typography variant="body2">No picture uploaded.</Typography>
      )}
      {state.kind === 'error' && (
        <Alert severity="error">Could not load the part picture.</Alert>
      )}
      {state.kind === 'loaded' && (
        <Box
          component="img"
          src={state.url}
          alt={state.picture.name}
          onError={() => setState({ kind: 'error' })}
          sx={{ maxWidth: '100%', maxHeight: 220, objectFit: 'contain' }}
        />
      )}
    </Box>
  )
}
