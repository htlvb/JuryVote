import { defineConfig } from 'vite'
import vue from '@vitejs/plugin-vue'

// In development the API runs on :5080; everything it serves is proxied so cookies stay same-origin.
// changeOrigin: false keeps the browser's Host (e.g. 192.168.0.125:5173), so the API builds the Keycloak redirect URI
// for the address the browser uses; otherwise the callback lands on localhost:5080 without the correlation cookie.
const api = { target: 'http://localhost:5080', changeOrigin: false }

export default defineConfig({
  plugins: [vue()],
  server: {
    port: 5173,
    host: true, // listen on all addresses, so phones on the LAN can connect
    proxy: {
      '/api': api,
      '/auth': api,
      '/signin-oidc': api,
      '/signout-callback-oidc': api,
    },
  },
  build: {
    outDir: '../src/JuryVote.Api/wwwroot',
    emptyOutDir: true,
  },
})
