import react from '@vitejs/plugin-react'
import { defineConfig, loadEnv } from 'vite'

// https://vite.dev/config/
export default defineConfig(({ mode }) => ({
  plugins: [react()],
  server: {
    proxy: loadEnv(mode, process.cwd(), '').API_PROXY_TARGET
      ? { '/api': { target: loadEnv(mode, process.cwd(), '').API_PROXY_TARGET, changeOrigin: true } }
      : undefined,
  },
}))
