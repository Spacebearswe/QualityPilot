import { Alert, Box, Button, CircularProgress, Typography } from '@mui/material'
import { useEffect, useState, type ReactNode } from 'react'
import type { UploadOwner } from '../../data/uploadRecovery'

export type Principal = {
  userDetails: string
  userRoles: string[]
  uploadOwner: UploadOwner | null
}
type AuthState =
  | { status: 'loading' }
  | { status: 'anonymous' }
  | { status: 'forbidden'; principal: Principal }
  | { status: 'ready'; principal: Principal }
  | { status: 'error' }

const roles = ['reader', 'editor', 'approver', 'admin']

export function AuthGate({
  children,
}: {
  children: (principal: Principal) => ReactNode
}) {
  const [state, setState] = useState<AuthState>({ status: 'loading' })

  useEffect(() => {
    if (import.meta.env.PROD && import.meta.env.VITE_API_ORIGIN) return
    const controller = new AbortController()
    async function load() {
      try {
        const response = await fetch('/.auth/me', { signal: controller.signal })
        if (!response.ok) throw new Error('Unable to load the user session')
        const payload: unknown = await response.json()
        if (
          typeof payload !== 'object' ||
          payload === null ||
          !('clientPrincipal' in payload)
        ) {
          throw new Error('Invalid user session')
        }
        const principal: unknown = payload.clientPrincipal
        if (principal === null) {
          setState({ status: 'anonymous' })
        } else if (
          typeof principal === 'object' &&
          'userDetails' in principal &&
          typeof principal.userDetails === 'string' &&
          'userRoles' in principal &&
          Array.isArray(principal.userRoles) &&
          principal.userRoles.every(
            (role: unknown): role is string => typeof role === 'string',
          )
        ) {
          const user = {
            userDetails: principal.userDetails,
            userRoles: principal.userRoles,
            uploadOwner:
              'userId' in principal &&
              typeof principal.userId === 'string' &&
              principal.userId.trim().length > 0 &&
              'identityProvider' in principal &&
              typeof principal.identityProvider === 'string' &&
              principal.identityProvider.trim().length > 0
                ? {
                    userId: principal.userId,
                    identityProvider: principal.identityProvider,
                  }
                : null,
          }
          setState({
            status: roles.some((role) => user.userRoles.includes(role))
              ? 'ready'
              : 'forbidden',
            principal: user,
          })
        } else {
          throw new Error('Invalid user session')
        }
      } catch (error) {
        if (!controller.signal.aborted) {
          console.error('Unable to load the user session', error)
          setState({ status: 'error' })
        }
      }
    }
    void load()
    return () => controller.abort()
  }, [])

  if (import.meta.env.PROD && import.meta.env.VITE_API_ORIGIN)
    return (
      <Alert severity="error">
        The API is still configured to use the legacy external endpoint.
        Complete the managed API deployment and cutover before using this
        application.
      </Alert>
    )
  if (state.status === 'loading')
    return <CircularProgress aria-label="Loading session" />
  if (state.status === 'error')
    return (
      <Alert severity="error">
        Could not load your session. Refresh the page or contact an
        administrator.
      </Alert>
    )
  if (state.status === 'anonymous') {
    return (
      <Box sx={{ p: 4 }}>
        <Typography>Sign in to QualityPilot.</Typography>
        <Button href="/.auth/login/aad">Sign in with Microsoft</Button>
      </Box>
    )
  }
  if (state.status === 'forbidden') {
    return (
      <Box sx={{ p: 4 }}>
        <Alert severity="warning">
          Your account has no QualityPilot role. Ask an administrator for an
          invitation.
        </Alert>
        <Button href="/.auth/logout">Sign out </Button>
      </Box>
    )
  }
  return <>{children(state.principal)}</>
}
