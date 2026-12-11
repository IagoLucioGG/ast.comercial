import { expect, test, type Page } from '@playwright/test'
import { ADMIN, ESTADO_ADMIN, ESTADO_VENDEDOR, apiComo, ok, unico } from './apoio'

async function criarClientePelaTela(page: Page, nome: string, email?: string) {
  await page.goto('/clientes?novo=1')
  const modal = page.getByRole('dialog', { name: /Novo Cliente/i })
  await expect(modal.getByLabel('Nome', { exact: true })).toBeVisible()
  await modal.getByLabel('Nome', { exact: true }).fill(nome)
  if (email) await modal.getByLabel('E-mail', { exact: true }).fill(email)
  await modal.getByRole('button', { name: 'Salvar' }).click()
  return modal
}

async function clientePorNome(nome: string) {
  const api = await apiComo(ADMIN)
  const r = await ok<{ value: { Id: number; Nome: string; Email: string | null; Telefone: string | null }[] }>(
    await api.get(`/odata/Clientes?$filter=${encodeURIComponent(`Nome eq '${nome.replace(/'/g, "''")}'`)}`))
  await api.dispose()
  return r.value
}

test.describe('Clientes', () => {
  test.use({ storageState: ESTADO_ADMIN })

  test('cria pelo formulário, acha na busca e abre o detalhe', async ({ page }) => {
    const nome = unico('Padaria Pão Quente')
    const modal = await criarClientePelaTela(page, nome, 'contato@padaria.teste')
    await expect(modal).toBeHidden()

    const busca = page.getByPlaceholder('Buscar por nome ou email...')
    await busca.fill(nome)
    await busca.press('Enter')
    const linha = page.getByRole('row').filter({ hasText: nome })
    await expect(linha).toHaveCount(1)

    await linha.getByText(nome).click()
    await expect(page).toHaveURL(/\/clientes\/\d+$/)
    await expect(page.getByRole('heading', { level: 1, name: nome })).toBeVisible()
    for (const aba of ['Dados', 'Contatos', 'Negócios', 'Propostas', 'Atividades', 'Histórico'])
      await expect(page.getByRole('tab', { name: aba })).toBeVisible()
  })

  test('nome repetido pede confirmação antes de salvar', async ({ page }) => {
    const nome = unico('Mercado Repetido')
    await expect(await criarClientePelaTela(page, nome)).toBeHidden()

    // Primeira vez: recusa a confirmação, o formulário fica aberto com o aviso.
    page.once('dialog', (d) => d.dismiss())
    const modal = await criarClientePelaTela(page, nome)
    await expect(modal.getByRole('alert')).toContainText('Já existe')
    expect(await clientePorNome(nome)).toHaveLength(1)

    // Segunda vez: confirma e grava o repetido.
    page.once('dialog', (d) => d.accept())
    await modal.getByRole('button', { name: 'Salvar' }).click()
    await expect(modal).toBeHidden()
    await expect.poll(async () => (await clientePorNome(nome)).length).toBe(2)
  })

  test('edita os dados no detalhe', async ({ page }) => {
    const nome = unico('Distribuidora')
    await expect(await criarClientePelaTela(page, nome)).toBeHidden()
    const [cliente] = await clientePorNome(nome)

    await page.goto(`/clientes/${cliente!.Id}`)
    // Escopo na aba Dados: os colaboradores, no cabeçalho, também têm um "Editar".
    const dados = page.getByRole('region', { name: 'Dados' })
    await dados.getByRole('button', { name: /Editar/ }).click()
    await dados.getByLabel('Telefone', { exact: true }).fill('(81) 3333-4444')
    await dados.getByRole('button', { name: /Salvar/ }).click()
    await expect(page.getByRole('status').filter({ hasText: 'Dados salvos.' })).toBeVisible()

    await expect.poll(async () => (await clientePorNome(nome))[0]?.Telefone).toBe('(81) 3333-4444')
  })

  test('cliente inexistente mostra aviso', async ({ page }) => {
    await page.goto('/clientes/999999')
    await expect(page.getByRole('alert')).toContainText('Cliente não encontrado')
  })
})

test.describe('Clientes como vendedora', () => {
  test.use({ storageState: ESTADO_VENDEDOR })

  test('cria cliente e fica como responsável', async ({ page }) => {
    const nome = unico('Cliente da vendedora')
    await expect(await criarClientePelaTela(page, nome)).toBeHidden()
    const api = await apiComo(ADMIN)
    const r = await ok<{ value: { ResponsavelId: number; Responsavel: { Email: string } }[] }>(
      await api.get(`/odata/Clientes?$filter=${encodeURIComponent(`Nome eq '${nome}'`)}&$expand=Responsavel($select=Email)`))
    await api.dispose()
    expect(r.value[0]?.Responsavel.Email).toBe('vendedora.e2e@teste.local')
  })
})
