// Apoio dos testes de ponta a ponta: chamadas diretas à API de teste (preparar dados e conferir o resultado)
// e login na tela. Os dados criados na preparação ficam em e2e/.auth/dados.json.
import { expect, request, type APIRequestContext, type Page } from '@playwright/test'
import { readFileSync } from 'node:fs'
import path from 'node:path'
import { fileURLToPath } from 'node:url'

export const API = `http://localhost:${process.env.AST_E2E_PORTA_API ?? 5090}`
export const PASTA_AUTH = path.join(path.dirname(fileURLToPath(import.meta.url)), '.auth')
export const ESTADO_ADMIN = path.join(PASTA_AUTH, 'admin.json')
export const ESTADO_VENDEDOR = path.join(PASTA_AUTH, 'vendedor.json')
export const ARQUIVO_DADOS = path.join(PASTA_AUTH, 'dados.json')

export const ADMIN = { email: 'admin@astcomercial.com', senha: 'admin123' }
export const VENDEDOR = { email: 'vendedora.e2e@teste.local', senha: 'Vendedora@2026', nome: 'Vendedora E2E' }

export interface DadosE2E {
  clienteId: number
  clienteNome: string
  campoComissaoId: number
  campoComissaoNome: string
  vendedorId: number
  negocioDoAdminTitulo: string
}

export function lerDados(): DadosE2E {
  return JSON.parse(readFileSync(ARQUIVO_DADOS, 'utf8')) as DadosE2E
}

/** Cliente HTTP autenticado direto na API de teste (sem passar pela tela). */
export async function apiComo(usuario: { email: string; senha: string }): Promise<APIRequestContext> {
  const anonimo = await request.newContext({ baseURL: API })
  const resp = await anonimo.post('/api/autenticacao/login', { data: { email: usuario.email, senha: usuario.senha } })
  expect(resp.ok(), `login de ${usuario.email}: ${resp.status()} ${await resp.text()}`).toBeTruthy()
  const { token } = (await resp.json()) as { token: string }
  await anonimo.dispose()
  return request.newContext({ baseURL: API, extraHTTPHeaders: { Authorization: `Bearer ${token}` } })
}

/** Corpo JSON de uma resposta que deve ter dado certo (falha mostra status e corpo). */
export async function ok<T = any>(resp: Awaited<ReturnType<APIRequestContext['get']>>): Promise<T> {
  const texto = await resp.text()
  expect(resp.ok(), `${resp.url()}: ${resp.status()} ${texto}`).toBeTruthy()
  return (texto ? JSON.parse(texto) : null) as T
}

/**
 * Abre a URL e espera a tela ficar pronta, recarregando se o carregamento morrer no meio
 * (queda de rede aborta até requisições a localhost: net::ERR_NETWORK_CHANGED).
 */
export async function abrir(page: Page, url: string, pronto: (p: Page) => Promise<unknown>, tentativas = 4) {
  for (let i = 1; ; i++) {
    await page.goto(url).catch(() => undefined)
    try {
      await pronto(page)
      return
    } catch (e) {
      if (i >= tentativas) throw e
    }
  }
}

/** Login pela tela (repete do início se a rede da máquina cair no meio do carregamento). */
export async function entrar(page: Page, usuario: { email: string; senha: string }, tentativas = 3) {
  for (let i = 1; ; i++) {
    try {
      await abrir(page, '/login', (p) => expect(p.getByLabel('Email')).toBeVisible({ timeout: 45_000 }))
      await page.getByLabel('Email').fill(usuario.email)
      await page.getByLabel('Senha', { exact: true }).fill(usuario.senha)
      await page.getByRole('button', { name: 'Entrar' }).click()
      // A primeira abertura da tela inicial com o Vite a frio transforma muitos módulos: prazo maior só aqui.
      await expect(page.getByRole('complementary', { name: 'Menu principal' })).toBeVisible({ timeout: 60_000 })
      return
    } catch (e) {
      if (i >= tentativas) throw e
      await page.evaluate(() => localStorage.clear()).catch(() => undefined)
    }
  }
}

/** Lista de uma resposta: rotas OData padrão devolvem `{ value: [...] }`; as personalizadas (`@Todos`, `/api/...`), o array direto ou `{ itens }`. */
export function lista<T>(corpo: unknown): T[] {
  if (Array.isArray(corpo)) return corpo as T[]
  const o = (corpo ?? {}) as { value?: unknown; itens?: unknown; Itens?: unknown }
  return (Array.isArray(o.value) ? o.value : Array.isArray(o.itens) ? o.itens : Array.isArray(o.Itens) ? o.Itens : []) as T[]
}

export const unico = (prefixo: string) => `${prefixo} ${Date.now().toString(36)}${Math.floor(Math.random() * 1000)}`

/** Desenha uma assinatura na área de assinatura do aceite (mouse com alguns traços). */
export async function assinar(page: Page) {
  const area = page.getByRole('img', { name: 'Área de assinatura' })
  await area.scrollIntoViewIfNeeded()
  const caixa = (await area.boundingBox())!
  await page.mouse.move(caixa.x + 20, caixa.y + caixa.height * 0.6)
  await page.mouse.down()
  await page.mouse.move(caixa.x + caixa.width * 0.35, caixa.y + caixa.height * 0.3, { steps: 8 })
  await page.mouse.move(caixa.x + caixa.width * 0.6, caixa.y + caixa.height * 0.7, { steps: 8 })
  await page.mouse.up()
  await expect(page.getByText('Assinatura desenhada.')).toBeVisible()
}

/** Item do menu "Mais ações" da proposta (abre o menu e devolve o item, para clicar ou conferir). */
export async function itemMais(page: Page, nome: string) {
  const botao = page.getByRole('button', { name: 'Mais ações' })
  if ((await botao.getAttribute('aria-expanded')) !== 'true') await botao.click()
  return page.getByRole('menu', { name: 'Mais ações' }).getByRole('menuitem', { name: nome })
}
