import { expect, test, type Page } from '@playwright/test'
import { ADMIN, ESTADO_ADMIN, ESTADO_VENDEDOR, apiComo, lerDados, ok, unico } from './apoio'

async function abrirAutomacoesDeNegocio(page: Page) {
  await page.goto('/admin/automacoes')
  await page.getByRole('listbox', { name: 'Entidades com automação' }).getByRole('option', { name: 'Negócio' }).click()
  await expect(page.getByRole('button', { name: 'Nova automação' })).toBeEnabled()
}

/** Automação de negócio "Criado" que cria uma tarefa quando o título contém a marca. */
async function criarPelaTela(page: Page, nome: string, marca: string, tituloTarefa: string) {
  await abrirAutomacoesDeNegocio(page)
  await page.getByRole('button', { name: 'Nova automação' }).click()
  const editor = page.getByRole('dialog', { name: 'Regras da automação (nova)' })

  await editor.getByLabel('Nome *').fill(nome)
  await editor.getByLabel('Quando executar *').selectOption({ value: 'Criado' })

  await editor.getByRole('button', { name: 'Adicionar condição' }).first().click()
  await editor.getByLabel('Campo da condição 1').selectOption({ value: 'Titulo' })
  await editor.getByLabel('Operador da condição 1').selectOption({ label: 'Contém' })
  await editor.getByLabel('Valor da condição 1').fill(marca)

  await editor.getByLabel('Tipo de ação a adicionar').selectOption({ label: 'Criar tarefa' })
  await editor.getByRole('button', { name: 'Adicionar ação' }).click()
  await editor.getByLabel(/Título da tarefa/).fill(tituloTarefa)
  await editor.getByLabel(/Prazo em dias/).fill('2')

  await editor.getByRole('button', { name: /^\W*Salvar\W*$/ }).click()
  await expect(page.getByRole('status').filter({ hasText: 'Automação salva.' })).toBeVisible()
  await expect(editor).toBeHidden()
}

async function automacaoPorNome(nome: string) {
  const api = await apiComo(ADMIN)
  const r = await ok<{ itens: { id: number; ativo: boolean; acoes: { tipo: string; configuracao: Record<string, unknown> }[]; filtros: { campoReferencia: string; valor: string }[] }[] }>(
    await api.get(`/api/automacoes?entidadeAlvo=Negocio&busca=${encodeURIComponent(nome)}&top=10`))
  await api.dispose()
  return r.itens[0]
}

test.describe('Automações', () => {
  test.use({ storageState: ESTADO_ADMIN })

  test('cria pela tela com filtro e ação, e a regra vale no servidor', async ({ page }) => {
    const marca = `m${Date.now().toString(36)}`
    const nome = unico('Follow-up grande')
    const tituloTarefa = `Ligar ${marca}`
    await criarPelaTela(page, nome, marca, tituloTarefa)
    await expect(page.getByRole('button', { name: nome, exact: true })).toBeVisible()

    const a = await automacaoPorNome(nome)
    expect(a?.ativo).toBe(true)
    expect(a?.filtros[0]).toMatchObject({ campoReferencia: 'Titulo', valor: marca })
    expect(a?.acoes[0]).toMatchObject({ tipo: 'CriarTarefa', configuracao: { titulo: tituloTarefa, prazo: 2 } })

    // O negócio criado entra na fila da automação (a execução em si está coberta nos testes da API).
    const dados = lerDados()
    const api = await apiComo(ADMIN)
    const funis = await ok<{ value: { Id: number }[] }>(await api.get('/odata/Funis?$orderby=Ordem&$top=1'))
    const etapas = await ok<{ value: { Id: number }[] }>(await api.get(`/odata/Funis(${funis.value[0]!.Id})/Etapas?$orderby=Ordem`))
    await ok(await api.post('/odata/Negocios', { data: { Titulo: `Negócio ${marca}`, ClienteId: dados.clienteId, FunilId: funis.value[0]!.Id, EtapaId: etapas.value[0]!.Id } }))
    await api.dispose()
  })

  test('validação lista o que falta sem enviar', async ({ page }) => {
    await abrirAutomacoesDeNegocio(page)
    await page.getByRole('button', { name: 'Nova automação' }).click()
    const editor = page.getByRole('dialog', { name: 'Regras da automação (nova)' })
    await editor.getByRole('button', { name: /^\W*Salvar\W*$/ }).click()

    const alerta = editor.getByRole('alert')
    await expect(alerta).toContainText('Informe o nome da automação.')
    await expect(alerta).toContainText('Adicione ao menos uma ação.')
  })

  test('desativa e reativa pelo interruptor', async ({ page }) => {
    const marca = `d${Date.now().toString(36)}`
    const nome = unico('Liga e desliga')
    await criarPelaTela(page, nome, marca, `Tarefa ${marca}`)

    await page.getByRole('switch', { name: `Desativar ${nome}` }).click()
    await expect(page.getByRole('status').filter({ hasText: 'Automação desativada.' })).toBeVisible()
    await expect(page.getByRole('switch', { name: `Ativar ${nome}` })).toHaveAttribute('aria-checked', 'false')
    expect((await automacaoPorNome(nome))?.ativo).toBe(false)

    await page.getByRole('switch', { name: `Ativar ${nome}` }).click()
    await expect(page.getByRole('status').filter({ hasText: 'Automação ativada.' })).toBeVisible()
    expect((await automacaoPorNome(nome))?.ativo).toBe(true)
  })

  test('descartar edição pede confirmação', async ({ page }) => {
    await abrirAutomacoesDeNegocio(page)
    await page.getByRole('button', { name: 'Nova automação' }).click()
    const editor = page.getByRole('dialog', { name: 'Regras da automação (nova)' })
    await editor.getByLabel('Nome *').fill('Rascunho')
    await editor.getByRole('button', { name: 'Cancelar' }).click()

    const aviso = page.getByRole('alertdialog', { name: 'Descartar alterações' })
    await aviso.getByRole('button', { name: 'Continuar editando' }).click()
    await expect(editor.getByLabel('Nome *')).toHaveValue('Rascunho')
    await editor.getByRole('button', { name: 'Cancelar' }).click()
    await page.getByRole('alertdialog', { name: 'Descartar alterações' }).getByRole('button', { name: 'Descartar' }).click()
    await expect(editor).toBeHidden()
  })
})

test.describe('Automações como vendedora', () => {
  test.use({ storageState: ESTADO_VENDEDOR })

  test('não entra na tela', async ({ page }) => {
    await page.goto('/admin/automacoes')
    await expect(page).not.toHaveURL(/\/admin/)
  })
})
