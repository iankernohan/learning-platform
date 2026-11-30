import react from '@vitejs/plugin-react'
import { defineConfig, loadEnv } from 'vite'
import { resolveBasePath } from './src/basePath.ts'

// https://vite.dev/config/
export default defineConfig(({ mode }) => {
  const env = loadEnv(mode, process.cwd(), '')

  return {
    base: resolveBasePath(env.VITE_BASE_PATH),
    plugins: [react()],
    server: {
      proxy: env.API_PROXY_TARGET
        ? { '/api': { target: env.API_PROXY_TARGET, changeOrigin: true } }
        : undefined,
    },
  }
})
