import { defineConfig } from 'vite'
import vue from '@vitejs/plugin-vue'

// In development the API runs on :5080; everything it serves is proxied so cookies stay same-origin.
const api = 'http://localhost:5080'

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
