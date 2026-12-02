import { AppBar, Container, Toolbar, Typography } from '@mui/material'
import type { ReactNode } from 'react'

type LayoutProps = { children: ReactNode }

export function Layout({ children }: LayoutProps) {
  return (
    <>
      <AppBar position="static">
        <Toolbar>
          <Typography variant="h6">QualityPilot</Typography>
        </Toolbar>
      </AppBar>
      <Container component="main" maxWidth="xl" sx={{ py: 4 }}>
        {children}
      </Container>
    </>
  )
}
