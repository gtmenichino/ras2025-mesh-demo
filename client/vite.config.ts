import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'

export default defineConfig({
  base: process.env.VITE_BASE_PATH || '/',
  plugins: [react()],
  server: {
    proxy: {
      '/api': 'http://localhost:5000',
      '/hubs': { target: 'http://localhost:5000', ws: true },
    },
  },
  optimizeDeps: {
    // Don't pre-bundle the .NET WASM runtime
    exclude: ['dotnet'],
  },
  worker: {
    format: 'es',
    rollupOptions: {
      // The dotnet.js import is resolved at runtime from public/wasm/
      external: (id: string) => id.includes('/wasm/_framework/'),
    },
  },
  build: {
    rollupOptions: {
      // The dotnet.js import in the worker is resolved at runtime
      external: (id: string) => id.includes('/wasm/_framework/'),
    },
  },
})
