import { render, screen } from '@testing-library/react'
import { expect, it, vi } from 'vitest'
import { AuthGate } from './AuthGate'

it('shows sign in to anonymous users', async () => {
  vi.stubGlobal(
    'fetch',
    vi.fn().mockResolvedValue({
      ok: true,
      json: async () => ({ clientPrincipal: null }),
    }),
  )
  render(<AuthGate>{() => <p>Protected content</p>}</AuthGate>)
  expect(
    await screen.findByRole('link', { name: 'Sign in with Microsoft' }),
  ).toHaveAttribute('href', '/.auth/login/aad')
  expect(screen.queryByText('Protected content')).not.toBeInTheDocument()
})

it('rejects signed in users without an assigned role', async () => {
  vi.stubGlobal(
    'fetch',
    vi.fn().mockResolvedValue({
      ok: true,
      json: async () => ({
        clientPrincipal: {
          userDetails: 'user',
          userRoles: ['anonymous', 'authenticated'],
        },
      }),
    }),
  )
  render(<AuthGate>{() => <p>Protected content</p>}</AuthGate>)
  expect(await screen.findByText(/no QualityPilot role/)).toBeInTheDocument()
  expect(screen.queryByText('Protected content')).not.toBeInTheDocument()
  expect(screen.getByRole('link', { name: 'Sign out' })).toHaveAttribute(
    'href',
    '/.auth/logout',
  )
})

it.each(['reader', 'editor', 'approver', 'admin'])(
  'shows content to the %s role',
  async (role) => {
    vi.stubGlobal(
      'fetch',
      vi.fn().mockResolvedValue({
        ok: true,
        json: async () => ({
          clientPrincipal: {
            userDetails: 'user',
            userRoles: ['authenticated', role],
          },
        }),
      }),
    )
    render(
      <AuthGate>
        {(principal) => <p>Protected content for {principal.userDetails}</p>}
      </AuthGate>,
    )
    expect(
      await screen.findByText('Protected content for user'),
    ).toBeInTheDocument()
  },
)

it('passes the signed-in user ID and identity provider for upload recovery', async () => {
  vi.stubGlobal(
    'fetch',
    vi.fn().mockResolvedValue({
      ok: true,
      json: async () => ({
        clientPrincipal: {
          userId: 'owner',
          identityProvider: 'aad',
          userDetails: 'user',
          userRoles: ['editor'],
        },
      }),
    }),
  )
  render(
    <AuthGate>
      {(principal) => <p>{JSON.stringify(principal.uploadOwner)}</p>}
    </AuthGate>,
  )
  expect(
    await screen.findByText('{"userId":"owner","identityProvider":"aad"}'),
  ).toBeInTheDocument()
})

it('disables recovery identity when the session identity is incomplete', async () => {
  vi.stubGlobal(
    'fetch',
    vi.fn().mockResolvedValue({
      ok: true,
      json: async () => ({
        clientPrincipal: {
          userId: 'owner',
          identityProvider: ' ',
          userDetails: 'user',
          userRoles: ['editor'],
        },
      }),
    }),
  )
  render(
    <AuthGate>
      {(principal) => (
        <p>
          {principal.uploadOwner === null
            ? 'Recovery unavailable'
            : 'Recovery available'}
        </p>
      )}
    </AuthGate>,
  )
  expect(await screen.findByText('Recovery unavailable')).toBeInTheDocument()
})

it('shows an error when the session endpoint fails', async () => {
  vi.spyOn(console, 'error').mockImplementation(() => {})
  vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ ok: false }))
  render(<AuthGate>{() => <p>Protected content</p>}</AuthGate>)
  expect(await screen.findByRole('alert')).toHaveTextContent(
    'Could not load your session',
  )
  expect(screen.queryByText('Protected content')).not.toBeInTheDocument()
})

it('rejects malformed session data', async () => {
  vi.spyOn(console, 'error').mockImplementation(() => {})
  vi.stubGlobal(
    'fetch',
    vi.fn().mockResolvedValue({
      ok: true,
      json: async () => ({
        clientPrincipal: { userDetails: 'user', userRoles: ['reader', 42] },
      }),
    }),
  )
  render(<AuthGate>{() => <p>Protected content</p>}</AuthGate>)
  expect(await screen.findByRole('alert')).toHaveTextContent(
    'Could not load your session',
  )
  expect(screen.queryByText('Protected content')).not.toBeInTheDocument()
})

it('blocks a production build configured for the legacy external API', () => {
  vi.stubEnv('PROD', true)
  vi.stubEnv('VITE_API_ORIGIN', 'https://legacy.example.test')
  const fetch = vi.fn()
  vi.stubGlobal('fetch', fetch)
  try {
    render(<AuthGate>{() => <p>Protected content</p>}</AuthGate>)
    expect(screen.getByRole('alert')).toHaveTextContent(
      'legacy external endpoint',
    )
    expect(screen.queryByText('Protected content')).not.toBeInTheDocument()
    expect(fetch).not.toHaveBeenCalled()
  } finally {
    vi.unstubAllEnvs()
  }
})
