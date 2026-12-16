import {
  AppBar,
  Box,
  Button,
  Container,
  Toolbar,
  Typography,
} from '@mui/material'
import type { ReactNode } from 'react'

type LayoutProps = { children: ReactNode; userDetails: string }

export function Layout({ children, userDetails }: LayoutProps) {
  return (
    <Box sx={{ height: '100dvh', display: 'flex', flexDirection: 'column' }}>
      <AppBar position="static" sx={{ flexShrink: 0 }}>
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
      <Container
        component="main"
        maxWidth="xl"
        sx={{
          py: 4,
          flex: 1,
          minHeight: 0,
          overflow: 'auto',
          display: 'flex',
          flexDirection: 'column',
        }}
      >
        {children}
      </Container>
    </Box>
  )
}
