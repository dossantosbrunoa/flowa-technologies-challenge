/// <reference types="vitest/config" />
import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// https://vite.dev/config/
export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    strictPort: true,
    // Development only: forwards API calls to the OrderGenerator backend (no CORS needed).
    // API_PROXY_TARGET is read by the dev server only (not exposed to the browser); Docker Compose sets it.
    proxy: {
      '/api': process.env.API_PROXY_TARGET ?? 'http://localhost:5077',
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
