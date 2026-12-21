import { expect, test, type Page } from '@playwright/test'
import { ADMIN, ESTADO_ADMIN, ESTADO_VENDEDOR, apiComo, ok, unico } from './apoio'

const toast = (page: Page, texto: string) => page.getByRole('status').filter({ hasText: texto })

async function criarPainelPelaTela(page: Page, nome: string, compartilhar = false) {
  await page.goto('/relatorios')
  await page.getByRole('complementary', { name: 'Painéis de relatório' }).getByRole('button', { name: /^\W*Novo$/ }).click()
  const modal = page.getByRole('dialog', { name: 'Novo painel' })
  await modal.getByLabel('Nome', { exact: true }).fill(`  ${nome}  `)
  if (compartilhar) await modal.getByLabel('Compartilhar com todos da empresa').check()
  await modal.getByRole('button', { name: 'Criar painel' }).click()
  await expect(toast(page, 'Painel criado.')).toBeVisible()
  await expect(page.getByRole('heading', { level: 1, name: nome, exact: true })).toBeVisible()
  return Number(page.url().match(/\/relatorios\/(\d+)/)![1])
}

/** Quantos negócios a empresa tem (o gráfico de contagem sem período tem de bater com isso). */
async function totalNegocios() {
  const c = await apiComo(ADMIN)
  const r = await ok<{ '@odata.count': number }>(await c.get('/odata/Negocios?$count=true&$top=0'))
  await c.dispose()
  return r['@odata.count']
}

async function novoGrafico(page: Page, titulo: string, tipo: 'Número' | 'Barras' | 'Tabela', agrupar?: string) {
  await page.getByRole('button', { name: /Novo gráfico|Adicionar gráfico/ }).first().click()
  const editor = page.getByRole('dialog', { name: 'Novo gráfico' })
  await editor.getByLabel('Título', { exact: true }).fill(titulo)
  await editor.getByRole('radiogroup', { name: 'Tipo de gráfico' }).getByRole('radio', { name: new RegExp(tipo) }).check()
  await editor.getByLabel('O que medir').selectOption('Negocio')
  await editor.getByLabel('Cálculo').selectOption('Contagem')
  if (agrupar) await editor.getByLabel('Agrupar por').selectOption(agrupar) // valor da dimensão no catálogo (ex.: Etapa)
  await editor.getByLabel('Intervalo').selectOption({ label: 'Sem filtro de período' })
  await editor.getByRole('button', { name: /Criar gráfico/ }).click()
  await expect(toast(page, 'Gráfico criado.')).toBeVisible()
  await expect(editor).toBeHidden()
  return page.locator('article').filter({ has: page.getByRole('heading', { level: 3, name: titulo }) })
}

test.describe('Relatórios', () => {
  test.use({ storageState: ESTADO_ADMIN })

  test('painel com gráfico de número bate com o total de negócios', async ({ page }) => {
    await criarPainelPelaTela(page, unico('Painel comercial'))
    const card = await novoGrafico(page, 'Total de negócios', 'Número')

    const total = await totalNegocios()
    await expect(card.locator('.gr-numero-valor')).toHaveText(total.toLocaleString('pt-BR'))
  })

  test('gráfico de barras e tabela agrupados por etapa', async ({ page }) => {
    await criarPainelPelaTela(page, unico('Painel por etapa'))
    const barras = await novoGrafico(page, 'Negócios por etapa', 'Barras', 'Etapa')
    await expect(barras.getByRole('img').first()).toHaveAttribute('aria-label', /^Barras: /)

    const tabela = await novoGrafico(page, 'Tabela por etapa', 'Tabela', 'Etapa')
    const linhas = tabela.locator('table tbody tr')
    await expect(linhas.first()).toBeVisible()
    // Soma das linhas = total de negócios
    const valores = await linhas.evaluateAll((trs) => trs.map((tr) => Number((tr.querySelectorAll('td')[1]?.textContent ?? '0').replace(/\./g, ''))))
    expect(valores.reduce((a, b) => a + b, 0)).toBe(await totalNegocios())
  })

  test('editor não deixa salvar incompleto', async ({ page }) => {
    await criarPainelPelaTela(page, unico('Painel incompleto'))
    await page.getByRole('button', { name: /Novo gráfico|Adicionar gráfico/ }).first().click()
    const editor = page.getByRole('dialog', { name: 'Novo gráfico' })
    await editor.getByLabel('Título', { exact: true }).fill('')
    await expect(editor.getByRole('button', { name: /Criar gráfico/ })).toBeDisabled()
    await expect(editor.getByText('Informe um título.')).toBeVisible()
  })

  test('renomeia, exclui gráfico e exclui painel', async ({ page }) => {
    const nome = unico('Painel temporário')
    await criarPainelPelaTela(page, nome)
    const card = await novoGrafico(page, 'Gráfico temporário', 'Número')

    await card.getByRole('button', { name: 'Ações do gráfico Gráfico temporário' }).click()
    await page.getByRole('menuitem', { name: /Excluir/ }).click()
    await page.getByRole('dialog', { name: 'Confirmar exclusão' }).getByRole('button', { name: 'Excluir', exact: true }).click()
    await expect(toast(page, 'Gráfico excluído.')).toBeVisible()
    await expect(page.getByText('Este painel ainda não tem gráficos.')).toBeVisible()

    const lateral = page.getByRole('complementary', { name: 'Painéis de relatório' })
    await lateral.getByRole('button', { name: `Renomear ${nome}` }).click()
    const modal = page.getByRole('dialog', { name: 'Renomear painel' })
    await modal.getByLabel('Nome', { exact: true }).fill(`${nome} (novo)`)
    await modal.getByRole('button', { name: 'Salvar', exact: true }).click()
    await expect(toast(page, 'Painel atualizado.')).toBeVisible()
    await expect(page.getByRole('heading', { level: 1, name: `${nome} (novo)` })).toBeVisible()

    await lateral.getByRole('button', { name: `Excluir ${nome} (novo)` }).click()
    await page.getByRole('dialog', { name: 'Confirmar exclusão' }).getByRole('button', { name: 'Excluir', exact: true }).click()
    await expect(toast(page, 'Painel excluído.')).toBeVisible()
    await expect(lateral.getByRole('button', { name: new RegExp(nome) })).toHaveCount(0)
  })
})

test.describe('Relatórios como vendedora', () => {
  test('vê o painel compartilhado só para consulta e não vê o privado', async ({ browser }) => {
    test.slow() // admin monta os painéis e a vendedora confere, em dois navegadores
    const compartilhado = unico('Painel da empresa')
    const privado = unico('Painel privado')
    const admin = await browser.newContext({ storageState: ESTADO_ADMIN })
    const pa = await admin.newPage()
    await criarPainelPelaTela(pa, compartilhado, true)
    await novoGrafico(pa, 'Negócios da empresa', 'Número')
    await criarPainelPelaTela(pa, privado)
    await admin.close()

    const vend = await browser.newContext({ storageState: ESTADO_VENDEDOR })
    const page = await vend.newPage()
    await page.goto('/relatorios')
    const lateral = page.getByRole('complementary', { name: 'Painéis de relatório' })
    await expect(lateral.getByRole('button', { name: /^\W*Novo$/ })).toHaveCount(0)
    await expect(lateral.getByRole('button', { name: new RegExp(privado) })).toHaveCount(0)

    await lateral.getByRole('button', { name: new RegExp(compartilhado) }).click()
    await expect(page.getByRole('heading', { level: 3, name: 'Negócios da empresa' })).toBeVisible()
    await expect(page.getByRole('button', { name: /Novo gráfico/ })).toHaveCount(0)
    await expect(page.getByRole('button', { name: /^Ações do gráfico/ })).toHaveCount(0)
    await expect(lateral.getByRole('button', { name: `Excluir ${compartilhado}` })).toHaveCount(0)
    await vend.close()
  })
})
