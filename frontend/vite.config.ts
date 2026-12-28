import { defineConfig } from 'vite'
import vue from '@vitejs/plugin-vue'

// In development the API runs on :5080; everything it serves is proxied so the app stays same-origin.
// changeOrigin: false keeps the browser's Host (e.g. 192.168.0.125:5173), so the API answers for the
// address the browser used. Admin sign-in goes straight to Keycloak (:8080), not through the API.
const api = { target: 'http://localhost:5080', changeOrigin: false }

export default defineConfig({
  plugins: [vue()],
  server: {
    port: 5173,
    host: true, // listen on all addresses, so phones on the LAN can connect
    proxy: {
      '/api': api,
    },
  },
  build: {
    outDir: '../src/JuryVote.Api/wwwroot',
    emptyOutDir: true,
  },
})
