import { fileURLToPath } from 'node:url'
import vue from '@vitejs/plugin-vue'
import { defineConfig } from 'vitest/config'

// The forum client (spec/06 §1, D-25). `npm run build` writes it into the gateway's web root, so the
// gateway serves it at / on the API's own address. `npm run dev` serves it on 5173 and forwards
// the API paths to the gateway, so the same code runs in both.
const gateway = process.env.FORUM_GATEWAY_URL ?? 'http://localhost:5100'
const apiPaths = ['/users', '/auth', '/posts', '/replies', '/reports', '/reported-users', '/rules', '/assessments', '/health']

export default defineConfig({
  plugins: [vue()],
  build: {
    outDir: fileURLToPath(new URL('../../Gateways/ApiGateway/wwwroot', import.meta.url)),
    emptyOutDir: true,
  },
  server: {
    port: 5173,
    strictPort: true,
    proxy: Object.fromEntries(apiPaths.map((path) => [path, { target: gateway, changeOrigin: true }])),
  },
  test: {
    environment: 'node',
    include: ['src/**/*.test.ts'],
  },
})
