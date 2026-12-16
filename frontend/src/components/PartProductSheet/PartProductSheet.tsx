import {
  Alert,
  Box,
  Button,
  CircularProgress,
  Stack,
  SvgIcon,
  Typography,
} from '@mui/material'
import { useEffect, useRef, useState } from 'react'
import { partsApi, type PartDocument } from '../../data/partsApi'

type State =
  | { kind: 'loading' }
  | { kind: 'empty' }
  | { kind: 'error' }
  | { kind: 'loaded'; document: PartDocument; thumbnail: string | null }

export function PartProductSheet({
  partId,
  revision = 0,
}: {
  partId: number
  revision?: number
}) {
  return <SheetContent key={`${partId}:${revision}`} partId={partId} />
}

function SheetContent({ partId }: { partId: number }) {
  const [state, setState] = useState<State>({ kind: 'loading' })
  const [downloadError, setDownloadError] = useState(false)
  const [downloading, setDownloading] = useState(false)
  const downloadRef = useRef<AbortController | null>(null)

  useEffect(() => {
    let active = true
    let thumbnailUrl: string | null = null
    const controller = new AbortController()
    async function load() {
      let document: PartDocument | undefined
      try {
        const documents = await partsApi.documents(partId)
        document = documents
          .filter((item) => item.replacedByDocumentId === 0)
          .sort(
            (a, b) => b.createdAt.localeCompare(a.createdAt) || b.id - a.id,
          )[0]
      } catch {
        if (active) setState({ kind: 'error' })
        return
      }
      if (!document) {
        if (active) setState({ kind: 'empty' })
        return
      }
      try {
        const response = await fetch(
          partsApi.documentThumbnailUrl(document.id),
          {
            signal: controller.signal,
          },
        )
        if (!response.ok) throw new Error('Thumbnail request failed')
        const blob = await response.blob()
        if (!active) return
        thumbnailUrl = URL.createObjectURL(blob)
      } catch {
        if (!active) return
      }
      if (active)
        setState({ kind: 'loaded', document, thumbnail: thumbnailUrl })
    }
    void load()
    return () => {
      active = false
      controller.abort()
      downloadRef.current?.abort()
      downloadRef.current = null
      if (thumbnailUrl) URL.revokeObjectURL(thumbnailUrl)
    }
  }, [partId])

  const download = async (document: PartDocument) => {
    if (downloadRef.current) return
    const controller = new AbortController()
    downloadRef.current = controller
    setDownloading(true)
    setDownloadError(false)
    try {
      const response = await fetch(partsApi.documentContentUrl(document.id), {
        signal: controller.signal,
      })
      if (!response.ok) throw new Error('Download request failed')
      const blob = await response.blob()
      if (controller.signal.aborted) return
      const url = URL.createObjectURL(blob)
      try {
        const link = window.document.createElement('a')
        link.href = url
        link.download = document.name
        window.document.body.appendChild(link)
        link.click()
        link.remove()
      } finally {
        window.setTimeout(() => URL.revokeObjectURL(url), 1000)
      }
    } catch {
      if (!controller.signal.aborted) setDownloadError(true)
    } finally {
      if (downloadRef.current === controller) {
        downloadRef.current = null
        setDownloading(false)
      }
    }
  }

  return (
    <Box sx={{ mb: 2 }}>
      <Typography component="h3" variant="subtitle1">
        Saved product sheet
      </Typography>
      {state.kind === 'loading' && (
        <CircularProgress size={20} aria-label="Loading product sheet" />
      )}
      {state.kind === 'empty' && (
        <Typography variant="body2">No product sheet uploaded.</Typography>
      )}
      {state.kind === 'error' && (
        <Alert severity="error">Could not load the product sheet.</Alert>
      )}
      {state.kind === 'loaded' && (
        <Stack spacing={1} sx={{ alignItems: 'flex-start' }}>
          {state.thumbnail ? (
            <Box
              component="img"
              src={state.thumbnail}
              alt={`Preview of ${state.document.name}`}
              onError={() => setState({ ...state, thumbnail: null })}
              sx={{ maxWidth: '100%', maxHeight: 220, objectFit: 'contain' }}
            />
          ) : (
            <Alert severity="warning">
              Product sheet thumbnail unavailable.
            </Alert>
          )}
          <Typography variant="body2" sx={{ overflowWrap: 'anywhere' }}>
            {state.document.name}
          </Typography>
          <Button
            variant="outlined"
            disabled={downloading}
            onClick={() => void download(state.document)}
            startIcon={
              <SvgIcon aria-hidden="true">
                <path d="M5 20h14v-2H5v2zm7-3 5-5h-3V4h-4v8H7l5 5z" />
              </SvgIcon>
            }
          >
            Download product sheet
          </Button>
          {downloadError && (
            <Alert severity="error">
              Could not download the product sheet.
            </Alert>
          )}
        </Stack>
      )}
    </Box>
  )
}
