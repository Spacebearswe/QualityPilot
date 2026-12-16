import { Alert, Box, Button } from '@mui/material'
import { useEffect, useRef, useState } from 'react'

const apiOrigin = import.meta.env.VITE_API_ORIGIN ?? ''

export function BillOfMaterialsDownload({ productId }: { productId: number }) {
  return <ProductDownload key={productId} productId={productId} />
}

function ProductDownload({ productId }: { productId: number }) {
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const pending = useRef<AbortController | null>(null)

  useEffect(
    () => () => {
      pending.current?.abort()
      pending.current = null
    },
    [productId],
  )

  const download = async () => {
    if (pending.current) return
    const controller = new AbortController()
    pending.current = controller
    setBusy(true)
    setError(null)
    try {
      const response = await fetch(
        `${apiOrigin}/api/products/${productId}/bill-of-materials.pdf`,
        {
          signal: controller.signal,
          cache: 'no-store',
        },
      )
      if (!response.ok) throw new Error(`Request failed (${response.status}).`)
      if (
        !response.headers
          .get('content-type')
          ?.toLowerCase()
          .startsWith('application/pdf')
      )
        throw new Error('The server did not return a PDF.')
      const blob = await response.blob()
      if (controller.signal.aborted) return
      const url = URL.createObjectURL(blob)
      try {
        const link = document.createElement('a')
        link.href = url
        link.download = `bill-of-materials-${productId}.pdf`
        document.body.appendChild(link)
        link.click()
        link.remove()
      } finally {
        window.setTimeout(() => URL.revokeObjectURL(url), 1000)
      }
    } catch (reason: unknown) {
      if (!controller.signal.aborted)
        setError(reason instanceof Error ? reason.message : 'Unexpected error.')
    } finally {
      if (pending.current === controller) {
        pending.current = null
        setBusy(false)
      }
    }
  }

  return (
    <Box>
      <Button onClick={() => void download()} disabled={busy}>
        {busy ? 'Preparing PDF...' : 'Download BOM PDF'}
      </Button>
      {error && (
        <Alert severity="error">
          Could not download the bill of materials: {error}
        </Alert>
      )}
    </Box>
  )
}
