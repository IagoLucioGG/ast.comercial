import { expect, test, type Page } from '@playwright/test'
import { ADMIN, ESTADO_ADMIN, ESTADO_VENDEDOR, VENDEDOR, apiComo, lerDados, ok, unico } from './apoio'

const toast = (page: Page, texto: string) => page.getByRole('status').filter({ hasText: texto })

async function novoNegocio(titulo: string, usuario = ADMIN) {
  const api = await apiComo(usuario)
  const d = lerDados()
  const funis = await ok<{ value: { Id: number }[] }>(await api.get('/odata/Funis?$orderby=Ordem&$top=1'))
  const etapas = await ok<{ value: { Id: number }[] }>(await api.get(`/odata/Funis(${funis.value[0]!.Id})/Etapas?$orderby=Ordem`))
  const n = await ok<{ Id: number }>(await api.post('/odata/Negocios', {
    data: { Titulo: titulo, ClienteId: d.clienteId, FunilId: funis.value[0]!.Id, EtapaId: etapas.value[0]!.Id },
  }))
  await api.dispose()
  return n.Id
}

async function valores(negocio: number) {
  const api = await apiComo(ADMIN)
  const r = await ok<Record<string, unknown>>(await api.get(`/api/valores-campo/Negocio/${negocio}`))
  await api.dispose()
  return r
}

async function campoPorNome(nome: string) {
  const api = await apiComo(ADMIN)
  const r = await ok<{ value: { Id: number; Opcoes: { Id: number; Rotulo: string }[] }[] }>(
    await api.get(`/odata/Campos?$filter=${encodeURIComponent(`Nome eq '${nome}'`)}&$expand=Opcoes`))
  await api.dispose()
  return r.value[0]!
}

/** Cria o campo pela tela de Configurações > Campos e formulários > Negócios. */
async function criarCampoPelaTela(page: Page, nome: string, tipo: string, extra: (modal: ReturnType<Page['getByRole']>) => Promise<void>) {
  await page.goto('/admin/campos-formularios')
  await page.getByRole('button', { name: /Negócios/ }).click()
  await page.locator('button.btn-novo').click()
  const modal = page.getByRole('dialog', { name: 'Novo campo' })
  await modal.getByRole('button', { name: tipo }).click()
  await modal.getByLabel('Título do campo').fill(nome)
  await extra(modal)
  await modal.getByRole('button', { name: 'Salvar', exact: true }).click()
  await expect(toast(page, 'Campo salvo.')).toBeVisible()
}

test.describe('Campos: lista de múltipla escolha e referência', () => {
  test.use({ storageState: ESTADO_ADMIN })

  test('admin cria os campos e preenche no negócio', async ({ page }) => {
    const dados = lerDados()
    const canais = unico('Canais')
    const indicado = unico('Indicado por')
    await criarCampoPelaTela(page, canais, 'Lista de múltipla escolha', async (modal) => {
      const nova = modal.getByPlaceholder('Nova opção (Enter para adicionar)')
      for (const o of ['Site', 'Feira', 'Indicação']) { await nova.fill(o); await nova.press('Enter') }
    })
    await criarCampoPelaTela(page, indicado, 'Referência a cadastro', async (modal) => {
      await modal.getByLabel('Cadastro de referência').selectOption({ label: 'Cliente' })
    })

    const negocio = await novoNegocio(unico('Negócio com campos novos'))
    await page.goto(`/negocios/${negocio}`)
    await page.locator('.dd-barra').getByRole('button', { name: 'Editar' }).click()

    const grupo = page.getByRole('group', { name: canais })
    await grupo.getByLabel('Site').check()
    await grupo.getByLabel('Indicação').check()
    await page.getByRole('combobox', { name: indicado }).fill(dados.clienteNome.slice(0, 8))
    await page.getByRole('option', { name: dados.clienteNome }).click()
    await page.locator('.dd-barra').getByRole('button', { name: /Salvar/ }).click()
    await expect(toast(page, 'Dados salvos.')).toBeVisible()

    await expect(page.locator('.dd-campo').filter({ hasText: canais }).locator('.dd-valor')).toHaveText('Site, Indicação')
    await expect(page.locator('.dd-campo').filter({ hasText: indicado }).locator('.dd-valor')).toHaveText(dados.clienteNome)

    const campo = await campoPorNome(canais)
    const ids = (await valores(negocio))[String(campo.Id)] as number[]
    expect(ids.map((id) => campo.Opcoes.find((o) => o.Id === id)?.Rotulo)).toEqual(['Site', 'Indicação'])
    const ref = (await valores(negocio))[String((await campoPorNome(indicado)).Id)] as { id: number; nome: string }
    expect(ref).toEqual({ id: dados.clienteId, nome: dados.clienteNome })
  })
})

test.describe('Campos como vendedora', () => {
  test.use({ storageState: ESTADO_VENDEDOR })

  test('preenche e limpa a lista de múltipla escolha', async ({ page }) => {
    const nome = unico('Interesses')
    const api = await apiComo(ADMIN)
    const campo = await ok<{ Id: number }>(await api.post('/odata/Campos', { data: { Nome: nome, Tipo: 'MultiLista', EntidadeAlvo: 'Negocio', Visivel: true } }))
    for (const [i, r] of ['Preço', 'Prazo'].entries())
      await ok(await api.post('/odata/Campos@Opcoes', { data: { CampoId: campo.Id, Rotulo: r, Valor: r, Ordem: i } }))
    await api.dispose()
    const negocio = await novoNegocio(unico('Da vendedora com lista'), VENDEDOR)

    await page.goto(`/negocios/${negocio}`)
    const barra = page.locator('.dd-barra')
    await barra.getByRole('button', { name: 'Editar' }).click()
    await page.getByRole('group', { name: nome }).getByLabel('Prazo').check()
    await barra.getByRole('button', { name: /Salvar/ }).click()
    await expect(toast(page, 'Dados salvos.')).toBeVisible()
    await expect(page.locator('.dd-campo').filter({ hasText: nome }).locator('.dd-valor')).toHaveText('Prazo')

    await barra.getByRole('button', { name: 'Editar' }).click()
    await page.getByRole('group', { name: nome }).getByLabel('Prazo').uncheck()
    await barra.getByRole('button', { name: /Salvar/ }).click()
    await expect(toast(page, 'Dados salvos.')).toBeVisible()
    await expect(page.locator('.dd-campo').filter({ hasText: nome }).locator('.dd-valor')).toHaveText('-')
    expect((await valores(negocio))[String(campo.Id)] ?? null).toBeNull()
  })
})
