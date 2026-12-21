import { expect, test, type Page } from '@playwright/test'
import { ADMIN, ESTADO_ADMIN, apiComo, lerDados, ok, unico } from './apoio'

const toast = (page: Page, texto: string) => page.getByRole('status').filter({ hasText: texto })

type Api = Awaited<ReturnType<typeof apiComo>>

async function formulario(api: Api, nome: string) {
  return (await ok<{ Id: number }>(await api.post('/odata/Formularios', { data: { Nome: nome, EntidadeAlvo: 'Negocio' } }))).Id
}
async function secao(api: Api, formularioId: number, nome: string) {
  return (await ok<{ Id: number }>(await api.post('/odata/SecoesFormulario', { data: { FormularioId: formularioId, Nome: nome, Ordem: 1, Colunas: 2 } }))).Id
}
async function campoNoForm(api: Api, dados: Record<string, unknown>) {
  await ok(await api.post('/odata/CamposFormulario', { data: { Visivel: true, ...dados } }))
}

/** Funil novo com duas etapas, um formulário rápido e um formulário completo (com seção e campo personalizado). */
async function prepararFunil() {
  const api = await apiComo(ADMIN)
  const nomeFunil = unico('Funil com formulários')
  const funil = (await ok<{ Id: number }>(await api.post('/odata/Funis', { data: { Nome: nomeFunil, Ordem: 70 } }))).Id
  await ok(await api.post(`/odata/Funis(${funil})/Etapas`, { data: { Nome: 'Entrada', Ordem: 1 } }))
  await ok(await api.post(`/odata/Funis(${funil})/Etapas`, { data: { Nome: 'Fechamento', Ordem: 2 } }))

  const nomeCampo = unico('Origem do lead')
  const campo = (await ok<{ Id: number }>(await api.post('/odata/Campos', { data: { Nome: nomeCampo, Tipo: 'Texto', EntidadeAlvo: 'Negocio', Visivel: true } }))).Id

  const rapido = await formulario(api, unico('Rápido'))
  await campoNoForm(api, { FormularioId: rapido, NomeCampoFixo: 'PrevisaoFechamento', Rotulo: 'Previsão de fechamento', Obrigatorio: true, Ordem: 1 })
  await campoNoForm(api, { FormularioId: rapido, CampoId: campo, Rotulo: 'Origem', Ordem: 2 })

  const completo = await formulario(api, unico('Completo'))
  const comercial = await secao(api, completo, 'Dados comerciais')
  await campoNoForm(api, { FormularioId: completo, NomeCampoFixo: 'Titulo', Rotulo: 'Título', Ordem: 0 })
  await campoNoForm(api, { FormularioId: completo, NomeCampoFixo: 'PrevisaoFechamento', Visivel: false, Ordem: 1 })
  await campoNoForm(api, { FormularioId: completo, CampoId: campo, Rotulo: 'Origem do lead (seção)', SecaoFormularioId: comercial, Ordem: 2 })

  await ok(await api.patch(`/odata/Funis(${funil})`, { data: { FormularioId: completo, FormularioRapidoId: rapido } }))
  await api.dispose()
  return { funil, nomeFunil, campo, nomeCampo, rapido, completo }
}

test.describe('Formulários por funil', () => {
  test.use({ storageState: ESTADO_ADMIN })

  test('editor do funil escolhe os formulários de negócio', async ({ page }) => {
    const api = await apiComo(ADMIN)
    const nomeFunil = unico('Funil escolhe formulário')
    const funil = (await ok<{ Id: number }>(await api.post('/odata/Funis', { data: { Nome: nomeFunil, Ordem: 71 } }))).Id
    const nomeForm = unico('Formulário de vendas')
    const form = await formulario(api, nomeForm)
    await api.dispose()

    await page.goto('/admin/funis')
    await page.getByRole('button', { name: new RegExp(nomeFunil) }).first().click()
    await page.getByLabel('Formulário rápido (novo negócio)').selectOption({ label: nomeForm })
    await page.getByLabel('Formulário do negócio').selectOption({ label: nomeForm })
    await page.getByRole('button', { name: /Salvar/ }).first().click()
    await expect(toast(page, 'Funil salvo.')).toBeVisible()

    const api2 = await apiComo(ADMIN)
    const salvo = await ok<{ FormularioId: number; FormularioRapidoId: number }>(await api2.get(`/odata/Funis(${funil})`))
    await api2.dispose()
    expect([salvo.FormularioId, salvo.FormularioRapidoId]).toEqual([form, form])
  })

  test('novo negócio pede os campos do formulário rápido e a aba Dados segue o formulário do funil', async ({ page }) => {
    const dados = lerDados()
    const f = await prepararFunil()

    await page.goto('/negocios')
    await page.getByRole('combobox', { name: 'Funil', exact: true }).selectOption({ label: f.nomeFunil })
    await page.goto('/negocios?novo=1')
    const modal = page.getByRole('dialog', { name: 'Novo negócio' })
    const titulo = unico('Negócio com formulário rápido')
    await modal.getByLabel('Título *').fill(titulo)
    await modal.getByLabel('Cliente *').fill(dados.clienteNome.slice(0, 8))
    await modal.getByRole('option', { name: dados.clienteNome }).click()
    await modal.getByRole('button', { name: 'Criar', exact: true }).click()
    await expect(modal.getByText('Preencha Previsão de fechamento.')).toBeVisible()

    await modal.getByLabel('Previsão de fechamento').fill('2027-03-15')
    await modal.getByLabel('Origem').fill('Feira de março')
    await modal.getByRole('button', { name: 'Criar', exact: true }).click()
    await expect(toast(page, 'Negócio criado.')).toBeVisible()

    const api = await apiComo(ADMIN)
    const r = await ok<{ value: { Id: number; PrevisaoFechamento: string; FunilId: number }[] }>(
      await api.get(`/odata/Negocios?$filter=${encodeURIComponent(`Titulo eq '${titulo}'`)}`))
    const negocio = r.value[0]!
    const valores = await ok<Record<string, unknown>>(await api.get(`/api/valores-campo/Negocio/${negocio.Id}`))
    await api.dispose()
    expect(negocio.FunilId).toBe(f.funil)
    expect(negocio.PrevisaoFechamento.slice(0, 10)).toBe('2027-03-15')
    expect(valores[String(f.campo)]).toBe('Feira de março')

    // Aba Dados: o campo personalizado fica na seção do formulário e a previsão (oculta no formulário) some.
    await page.goto(`/negocios/${negocio.Id}`)
    await expect(page.getByRole('button', { name: /Dados comerciais/ })).toBeVisible()
    const noForm = page.locator('.dd-campo').filter({ hasText: 'Origem do lead (seção)' })
    await expect(noForm.locator('.dd-valor')).toHaveText('Feira de março')
    await expect(page.locator('.dd-campo').filter({ hasText: 'Previsão de fechamento' })).toHaveCount(0)
    // Posicionado pelo formulário, o campo não se repete na seção "Campos personalizados" (onde apareceria pelo nome).
    await expect(page.locator('.dd-campo').filter({ hasText: f.nomeCampo })).toHaveCount(0)
  })
})
