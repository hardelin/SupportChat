import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// https://vite.dev/config/
export default defineConfig({
  plugins: [react()],
  // Все запросы к API, хабу обновлений и health-check идут на бэкенд.
  // Фронтенд использует относительные пути, поэтому CORS не нужен.
  server: {
    proxy: {
      '/v1': { target: 'http://localhost:5000', changeOrigin: true },
      '/hubs': { target: 'http://localhost:5000', changeOrigin: true, ws: true },
      '/health': { target: 'http://localhost:5000', changeOrigin: true },
    },
  },
})
