import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'
import tailwindcss from '@tailwindcss/vite'

// https://vite.dev/config/
export default defineConfig({
  plugins: [react(), tailwindcss()],
  server: {
    port: 5173,
    // 将来の .NET バックエンド（REST/WebSocket）へのプロキシ
    proxy: {
      '/api': { target: 'http://localhost:5080', changeOrigin: true },
      '/hubs': { target: 'ws://localhost:5080', ws: true },
      '/ws': { target: 'ws://localhost:5080', ws: true },
    },
  },
})
