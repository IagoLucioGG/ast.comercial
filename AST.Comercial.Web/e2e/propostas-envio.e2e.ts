import { expect, test, type Page } from '@playwright/test'
import { readdirSync, readFileSync, existsSync } from 'node:fs'
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import { ADMIN, ESTADO_ADMIN, apiComo, lerDados, ok, unico } from './apoio'

// Propostas P5a: enviar por e-mail, WhatsApp e link, com histórico de envios e aberturas.

const PASTA_EMAILS = path.join(path.dirname(fileURLToPath(import.meta.url)), '.emails')
const toast = (page: Page, texto: string) => page.getByRole('status').filter({ hasText: texto })

async function propostaComContato() {
  const dados = lerDados()
  const email = `${unico('contato').replace(/\s+/g, '.').toLowerCase()}@cliente.teste`
  const api = await apiComo(ADMIN)
  const contato = await ok<{ Id: number }>(await api.post('/odata/PessoasContato', {
    data: { Nome: unico('Maria Compradora'), ClienteId: dados.clienteId, Email: email, Telefone: '(11) 98765-4321' },
  }))
  const titulo = unico('Proposta para envio')
  const p = await ok<{ Id: number }>(await api.post('/odata/Propostas', { data: { Titulo: titulo, ClienteId: dados.clienteId, PessoaContatoId: contato.Id } }))
  await api.dispose()
  return { id: p.Id, email, titulo }
}

test.describe('Propostas: envio', () => {
  test.use({ storageState: ESTADO_ADMIN })

  test('envia por e-mail e o envio aparece no histórico', async ({ page }) => {
    const { id, email, titulo } = await propostaComContato()
    await page.goto(`/propostas/${id}`)
    await page.getByRole('button', { name: /^\W*Enviar$/ }).click()
    const modal = page.getByRole('dialog', { name: 'Enviar proposta' })
    // Destinatários em etiquetas: o contato já vem; e-mail inválido é marcado e barra o envio.
    await expect(modal.getByRole('list', { name: 'E-mails em Para' })).toContainText(email)
    const copia = modal.getByLabel('Cópia', { exact: true })
    await copia.fill('nao-e-email')
    await copia.press('Enter')
    await expect(modal.getByRole('alert')).toContainText('E-mail inválido: nao-e-email')
    await modal.getByRole('button', { name: 'Remover nao-e-email' }).click()
    await modal.getByRole('button', { name: /Ver como o cliente recebe/ }).click()
    await expect(modal.getByRole('region', { name: 'Como o cliente recebe' })).toContainText('Ver a proposta')
    await expect(modal.getByLabel('Assunto *')).toHaveValue(new RegExp(titulo))
    await modal.getByLabel('Anexar o PDF da proposta').uncheck()
    await modal.getByRole('button', { name: 'Enviar e-mail' }).click()
    await expect(toast(page, `E-mail enviado para ${email}.`)).toBeVisible()

    await page.getByRole('tab', { name: /Envios/ }).click()
    const tabela = page.getByRole('table', { name: 'Envios da proposta' })
    await expect(tabela).toContainText(email)
    await expect(tabela).toContainText('Enviado')
    await expect(page.getByRole('status').filter({ hasText: 'ainda não abriu' })).toBeVisible()

    // O e-mail foi gravado (.eml) com o assunto e o link da proposta.
    await expect.poll(() => existsSync(PASTA_EMAILS) && readdirSync(PASTA_EMAILS).some((f) => readFileSync(path.join(PASTA_EMAILS, f), 'utf8').includes(email))).toBe(true)
  })

  test('WhatsApp abre o wa.me com o celular do contato e o link copiado conta a abertura', async ({ page, browser, context }) => {
    const { id } = await propostaComContato()
    await page.goto(`/propostas/${id}`)
    await page.getByRole('button', { name: /^\W*Enviar$/ }).click()
    const modal = page.getByRole('dialog', { name: 'Enviar proposta' })
    await modal.getByRole('tab', { name: /WhatsApp/ }).click()
    await expect(modal.getByLabel('Celular *')).toHaveValue('(11) 98765-4321')
    // O wa.me abre em outra aba: bloqueado aqui para o teste não depender da internet.
    await context.route('https://wa.me/**', (r) => r.fulfill({ status: 200, body: 'ok' }))
    const popup = page.waitForEvent('popup')
    await modal.getByRole('button', { name: 'Abrir WhatsApp' }).click()
    const aba = await popup
    await aba.waitForURL(/wa\.me/)
    expect(aba.url()).toMatch(/^https:\/\/wa\.me\/5511987654321\?text=/)
    expect(decodeURIComponent(aba.url())).toContain('/p/')
    await aba.close()

    await page.getByRole('button', { name: /^\W*Enviar$/ }).click()
    await modal.getByRole('tab', { name: /Link/ }).click()
    await modal.getByRole('button', { name: 'Gerar e copiar link' }).click()
    const link = await modal.getByLabel('Link da proposta').inputValue()
    expect(link).toMatch(/\/p\/[\w-]+\?e=[\w-]+$/)
    await modal.getByRole('button', { name: 'Fechar', exact: true }).last().click()

    const anonimo = await browser.newContext()
    const publica = await anonimo.newPage()
    await publica.goto(new URL(link).pathname + new URL(link).search)
    await expect(publica.getByRole('heading', { level: 1 })).toBeVisible()
    await anonimo.close()

    await page.getByRole('tab', { name: /Envios/ }).click()
    await expect(page.getByRole('status').filter({ hasText: 'abriu a proposta 1 vez' })).toBeVisible()
    const tabela = page.getByRole('table', { name: 'Envios da proposta' })
    await expect(tabela).toContainText('WhatsApp')
    await expect(tabela).toContainText('+55 (11) 98765-4321')
    await expect(tabela).toContainText('Aberto no WhatsApp')
  })
})
