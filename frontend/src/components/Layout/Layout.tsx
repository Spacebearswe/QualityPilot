import { AppBar, Button, Container, Toolbar, Typography } from '@mui/material'
import type { ReactNode } from 'react'

type LayoutProps = { children: ReactNode; userDetails: string }

export function Layout({ children, userDetails }: LayoutProps) {
  return (
    <>
      <AppBar position="static">
        <Toolbar>
          <Typography variant="h6" sx={{ flexGrow: 1 }}>
            QualityPilot
          </Typography>
          <Typography>{userDetails}</Typography>
          <Button color="inherit" href="/.auth/logout">
            Sign out
          </Button>
        </Toolbar>
      </AppBar>
      <Container component="main" maxWidth="xl" sx={{ py: 4 }}>
        {children}
      </Container>
    </>
  )
}
