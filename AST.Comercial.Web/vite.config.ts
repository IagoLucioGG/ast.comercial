import { fileURLToPath, URL } from 'node:url'

import { defineConfig } from 'vite'
import vue from '@vitejs/plugin-vue'
import vueDevTools from 'vite-plugin-vue-devtools'

// API de destino do proxy. Os testes de ponta a ponta sobem uma API própria (outra porta e outro banco).
const api = process.env.AST_API_URL ?? 'http://localhost:5080'

// https://vite.dev/config/
export default defineConfig({
  plugins: [
    vue(),
    // DevTools fora dos testes de ponta a ponta: pesa no primeiro carregamento e grava estado no localStorage.
    ...(process.env.AST_E2E ? [] : [vueDevTools()]),
  ],
  resolve: {
    alias: {
      '@': fileURLToPath(new URL('./src', import.meta.url)),
    },
  },
  // O vite preview (testes de ponta a ponta) usa o mesmo proxy.
  preview: {
    proxy: {
      '/api': { target: api, changeOrigin: true },
      '/odata': { target: api, changeOrigin: true },
    },
  },
  server: {
    // Saídas de build e de testes ficam dentro do projeto; vigiá-las só consumia CPU (os testes de
    // ponta a ponta gravam ali o build, os traces e os prints a cada execução).
    watch: { ignored: ['**/dist/**', '**/e2e/.resultados/**', '**/e2e/.relatorio/**', '**/e2e/.auth/**', '**/coverage/**'] },
    proxy: {
      '/api': {
        target: api,
        changeOrigin: true,
      },
      '/odata': {
        target: api,
        changeOrigin: true,
      },
    },
  },
})
