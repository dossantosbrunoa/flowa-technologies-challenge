/// <reference types="vitest/config" />
import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// https://vite.dev/config/
export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    strictPort: true,
    // Development only: forwards API calls to each backend (no CORS needed), removing the service segment:
    // /api/generator/orders reaches /api/orders on the OrderGenerator. The targets are read by the dev server
    // only (not exposed to the browser); Docker Compose sets them.
    proxy: {
      '/api/generator': {
        target: process.env.GENERATOR_PROXY_TARGET ?? 'http://localhost:5077',
        rewrite: (path) => path.replace(/^\/api\/generator/, '/api'),
      },
      '/api/accumulator': {
        target: process.env.ACCUMULATOR_PROXY_TARGET ?? 'http://localhost:5078',
        rewrite: (path) => path.replace(/^\/api\/accumulator/, '/api'),
      },
    },
  },
  test: {
    environment: 'jsdom',
    include: ['tests/**/*.test.{ts,tsx}'],
    setupFiles: ['./tests/setup.ts'],
    restoreMocks: true,
    unstubGlobals: true,
  },
})
