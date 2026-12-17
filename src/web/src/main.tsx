import { QueryClientProvider } from '@tanstack/react-query'
import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { BrowserRouter } from 'react-router'
import { registerSW } from 'virtual:pwa-register'
import { App } from './app/App'
import { createQueryClient } from './app/queryClient'
import { forgetExpired } from './features/parent/kept'
import { initI18n } from './i18n'
import './styles/index.css'

initI18n()
registerSW({ immediate: true })
// Nothing of a family's page stays on the phone once its link has expired (T-179).
void forgetExpired()

const root = document.getElementById('root')
if (!root) {
  throw new Error('Root element #root not found')
}

createRoot(root).render(
  <StrictMode>
    <QueryClientProvider client={createQueryClient()}>
      <BrowserRouter>
        <App />
      </BrowserRouter>
    </QueryClientProvider>
  </StrictMode>,
)
