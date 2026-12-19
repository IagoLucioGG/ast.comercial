import { expect, test, type Page } from '@playwright/test'
import { ADMIN, ESTADO_ADMIN, ESTADO_VENDEDOR, VENDEDOR, apiComo, lerDados, ok, unico } from './apoio'

async function criarNegocioPelaTela(page: Page, titulo: string, valor: string) {
  const dados = lerDados()
  await page.goto('/negocios?novo=1')
  const modal = page.getByRole('dialog', { name: 'Novo negócio' })
  await expect(modal).toBeVisible()

  await modal.getByLabel('Título *').fill(titulo)
  await modal.getByLabel('Cliente *').fill(dados.clienteNome.slice(0, 8))
  await modal.getByRole('option', { name: dados.clienteNome }).click()
  await modal.getByLabel('Valor').fill(valor)
  await modal.getByRole('button', { name: 'Criar', exact: true }).click()
  await expect(modal).toBeHidden()
}

/** Título do card no funil (o card inteiro também é clicável, por isso o seletor vai no botão do título). */
const cardDe = (page: Page, titulo: string) => page.locator('button.nc-titulo', { hasText: titulo })

async function buscarNegocio(titulo: string, usuario = ADMIN) {
  const api = await apiComo(usuario)
  const r = await ok<{ value: { Id: number; StatusId: number; Valor: number; FechadoEm: string | null }[] }>(
    await api.get(`/odata/Negocios?$filter=${encodeURIComponent(`Titulo eq '${titulo.replace(/'/g, "''")}'`)}`))
  await api.dispose()
  return r.value[0]
}

test.describe('Negócios como administrador', () => {
  test.use({ storageState: ESTADO_ADMIN })

  test('cria pelo formulário e o card aparece no funil', async ({ page }) => {
    const titulo = unico('Implantação')
    await criarNegocioPelaTela(page, titulo, '12.500,00')

    await expect(cardDe(page, titulo)).toBeVisible()
    const negocio = await buscarNegocio(titulo)
    expect(negocio?.Valor).toBe(12500)
  })

  test('formulário recusa salvar sem título e sem cliente', async ({ page }) => {
    await page.goto('/negocios?novo=1')
    const modal = page.getByRole('dialog', { name: 'Novo negócio' })
    await modal.getByRole('button', { name: 'Criar', exact: true }).click()

    await expect(modal.getByText('Informe o título.')).toBeVisible()
    await expect(modal.getByText('Selecione um cliente da lista.')).toBeVisible()
    await expect(modal).toBeVisible()
  })

  test('ganha pelo painel lateral do card', async ({ page }) => {
    const titulo = unico('Renovação')
    await criarNegocioPelaTela(page, titulo, '3.000,00')

    await cardDe(page, titulo).click()
    await page.getByRole('button', { name: 'Ganhar', exact: true }).click()
    const modal = page.getByRole('dialog', { name: 'Ganhar negócio' })
    await modal.getByRole('button', { name: 'Marcar como ganho' }).click()
    await expect(modal).toBeHidden()

    await expect.poll(async () => (await buscarNegocio(titulo))?.FechadoEm).not.toBeNull()
  })

  test('campo calculado aparece no detalhe do negócio', async ({ page }) => {
    const dados = lerDados()
    const titulo = unico('Com comissão')
    await criarNegocioPelaTela(page, titulo, '2.000,00')
    const negocio = await buscarNegocio(titulo)

    await page.goto(`/negocios/${negocio!.Id}`)
    const campo = page.locator('.dd-campo').filter({ hasText: dados.campoComissaoNome })
    await expect(campo).toBeVisible()
    await expect(campo.locator('.dd-valor')).toContainText('200')
  })
})

test.describe('Negócios como vendedora', () => {
  test.use({ storageState: ESTADO_VENDEDOR })

  test('vê o que criou e não vê o negócio do admin', async ({ page }) => {
    const dados = lerDados()
    const titulo = unico('Da vendedora')
    await criarNegocioPelaTela(page, titulo, '800,00')

    await expect(cardDe(page, titulo)).toBeVisible()
    await expect(cardDe(page, dados.negocioDoAdminTitulo)).toHaveCount(0)
    const negocio = await buscarNegocio(titulo, VENDEDOR)
    expect(negocio).toBeTruthy()
  })
})
