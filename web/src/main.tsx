import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { CssBaseline, ThemeProvider } from '@mui/material'
import App from './App.tsx'
import { registerServiceWorker } from './serviceWorker'
import { workspaceTheme } from './theme'

void registerServiceWorker()

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <ThemeProvider theme={workspaceTheme}>
      <CssBaseline />
      <App />
    </ThemeProvider>
  </StrictMode>,
)
