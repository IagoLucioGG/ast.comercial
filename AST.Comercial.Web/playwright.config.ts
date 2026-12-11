import { defineConfig } from '@playwright/test'

// Testes de ponta a ponta: sobem uma API própria (porta 5090, banco ast_comercial_e2e recriado a cada execução)
// e um Vite próprio (porta 5174) apontando para ela. A API e o front de desenvolvimento (5080/5173) não são tocados.
const PORTA_API = 5090
const PORTA_WEB = 5174

export default defineConfig({
  testDir: './e2e',
  outputDir: './e2e/.resultados',
  timeout: 60_000,
  expect: { timeout: 20_000 },
  // Um banco para a execução inteira: sequencial evita um teste mexer nos dados do outro.
  fullyParallel: false,
  workers: 1,
  retries: 0,
  reporter: [['list'], ['html', { outputFolder: 'e2e/.relatorio', open: 'never' }]],
  use: {
    baseURL: `http://localhost:${PORTA_WEB}`,
    // Edge já vem no Windows: não precisa baixar navegador do Playwright.
    channel: process.env.AST_E2E_NAVEGADOR ?? 'msedge',
    locale: 'pt-BR',
    timezoneId: 'America/Sao_Paulo',
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
  },
  projects: [
    { name: 'preparar', testMatch: /preparar\.setup\.ts/ },
    { name: 'telas', dependencies: ['preparar'], testMatch: /.*\.e2e\.ts/ },
  ],
  webServer: [
    {
      command: 'node e2e/servidor-api.mjs',
      url: `http://localhost:${PORTA_API}/openapi/v1.json`,
      timeout: 300_000,
      reuseExistingServer: false,
      stdout: 'ignore',
      stderr: 'pipe',
    },
    {
      // Build de produção servido pelo vite preview (o proxy de /api e /odata é o mesmo do dev).
      // Com o Vite de desenvolvimento, cada teste (navegador sem cache) pedia centenas de módulos e o proxy
      // chegava a 5-9 s por requisição; além disso, assim o teste cobre o pacote que vai para o ar.
      command: `npx vite build --outDir dist/e2e --emptyOutDir && npx vite preview --outDir dist/e2e --port ${PORTA_WEB} --strictPort`,
      url: `http://localhost:${PORTA_WEB}`,
      timeout: 300_000,
      reuseExistingServer: false,
      env: { AST_API_URL: `http://localhost:${PORTA_API}`, AST_E2E: '1' },
    },
  ],
})
