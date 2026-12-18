import { expect, test, type Page } from '@playwright/test'
import { ADMIN, ESTADO_ADMIN, apiComo, lerDados, ok, unico } from './apoio'

// Regras de campo (pelo valor de outro campo) criadas na tela e checklist com item ligado a campo.
// Cada teste cria o próprio funil e os próprios campos (banco compartilhado).

const toast = (page: Page, texto: string) => page.getByRole('status').filter({ hasText: texto })
type Api = Awaited<ReturnType<typeof apiComo>>

async function novoCampo(api: Api, nome: string) {
  return (await ok<{ Id: number }>(await api.post('/odata/Campos', { data: { Nome: nome, Tipo: 'Texto', EntidadeAlvo: 'Negocio', Visivel: true } }))).Id
}

/** Funil novo com duas etapas e um negócio na primeira. */
async function funilComNegocio(api: Api) {
  const dados = lerDados()
  const nomeFunil = unico('Funil checklist')
  const funil = (await ok<{ Id: number }>(await api.post('/odata/Funis', { data: { Nome: nomeFunil, Ordem: 72 } }))).Id
  const e1 = (await ok<{ Id: number }>(await api.post(`/odata/Funis(${funil})/Etapas`, { data: { Nome: 'Qualificação', Ordem: 1 } }))).Id
  const e2 = (await ok<{ Id: number }>(await api.post(`/odata/Funis(${funil})/Etapas`, { data: { Nome: 'Proposta', Ordem: 2 } }))).Id
  const negocio = (await ok<{ Id: number }>(await api.post('/odata/Negocios', {
    data: { Titulo: unico('Negócio com checklist'), ClienteId: dados.clienteId, FunilId: funil, EtapaId: e1 },
  }))).Id
  return { funil, nomeFunil, e1, e2, negocio }
}

test.describe('Regras de campo e checklist com campos', () => {
  test.use({ storageState: ESTADO_ADMIN })

  test('regra criada na tela esconde o campo no negócio conforme o valor do outro', async ({ page }) => {
    const api = await apiComo(ADMIN)
    const nomeOrigem = unico('Segmento')
    const nomeAlvo = unico('Detalhe do varejo')
    const origem = await novoCampo(api, nomeOrigem)
    const alvo = await novoCampo(api, nomeAlvo)
    const { negocio } = await funilComNegocio(api)
    try {
      await page.goto('/admin/campos-formularios')
      await page.getByRole('button', { name: /Negócios/ }).click()
      await page.getByPlaceholder('Buscar campo...').fill(nomeAlvo)
      await page.getByRole('row').filter({ hasText: nomeAlvo }).click()
      const modal = page.getByRole('dialog', { name: 'Editar campo' })
      await modal.getByRole('button', { name: 'Regras pelo valor de outro campo' }).click()
      await modal.getByLabel('Campo que dispara a regra').selectOption({ label: nomeOrigem })
      await modal.getByLabel('Condição').selectOption({ label: 'for igual a' })
      await modal.getByLabel('Valor da comparação').fill('Indústria')
      await modal.getByLabel('Ação da regra').selectOption({ label: 'esconder este campo' })
      await modal.getByRole('button', { name: 'Adicionar regra' }).click()
      await expect(toast(page, 'Regra adicionada.')).toBeVisible()
      await expect(modal.getByText(`Quando ${nomeOrigem} for igual a “Indústria”`)).toBeVisible()

      // Sem o valor, o campo aparece na aba Dados; com "Indústria", some.
      await page.goto(`/negocios/${negocio}`)
      await expect(page.locator('.dd-campo').filter({ hasText: nomeAlvo })).toHaveCount(1)
      await ok(await api.put(`/api/valores-campo/Negocio/${negocio}`, { data: { valores: { [origem]: 'Indústria' } } }))
      await page.reload()
      await expect(page.locator('.dd-campo').filter({ hasText: nomeOrigem })).toHaveCount(1)
      await expect(page.locator('.dd-campo').filter({ hasText: nomeAlvo })).toHaveCount(0)
    } finally {
      await api.delete(`/odata/Campos(${alvo})`)
      await api.delete(`/odata/Campos(${origem})`)
      await api.dispose()
    }
  })

  test('item do checklist ligado a campo: configurado no funil, conclui ao preencher e libera a etapa', async ({ page }) => {
    const api = await apiComo(ADMIN)
    const nomeCampo = unico('Orçamento aprovado')
    const campo = await novoCampo(api, nomeCampo)
    const f = await funilComNegocio(api)
    try {
      // Configuração na tela do funil.
      await page.goto('/admin/funis')
      await page.getByRole('button', { name: new RegExp(f.nomeFunil) }).first().click()
      await page.getByRole('button', { name: 'Checklists da etapa Qualificação' }).click()
      await page.getByLabel('Novo checklist da etapa Qualificação').fill('Antes da proposta')
      await page.getByRole('button', { name: 'Novo checklist' }).click()
      await page.getByRole('textbox', { name: 'Novo item de Antes da proposta', exact: true }).fill('Orçamento aprovado pelo cliente')
      await page.getByLabel('Como o novo item de Antes da proposta é concluído').selectOption({ label: `Campo: ${nomeCampo}` })
      await page.getByRole('button', { name: 'Item', exact: true }).click()
      await expect(page.getByLabel('Como o item Orçamento aprovado pelo cliente é concluído')).toHaveValue(String(campo))

      // No negócio: o item não se marca à mão e segura a mudança de etapa.
      await page.goto(`/negocios/${f.negocio}`)
      await page.getByRole('tab', { name: /Checklist/ }).click()
      const item = page.getByRole('checkbox', { name: /Orçamento aprovado pelo cliente/ })
      await expect(item).toBeDisabled()
      await expect(item).not.toBeChecked()
      await expect(page.getByText(`Preencha o campo “${nomeCampo}” na aba Dados.`)).toBeVisible()
      expect((await api.patch(`/odata/Negocios(${f.negocio})`, { data: { EtapaId: f.e2 } })).status()).toBe(422)

      await ok(await api.put(`/api/valores-campo/Negocio/${f.negocio}`, { data: { valores: { [campo]: 'Sim' } } }))
      await page.reload()
      await page.getByRole('tab', { name: /Checklist/ }).click()
      await expect(page.getByRole('checkbox', { name: /Orçamento aprovado pelo cliente/ })).toBeChecked()
      await expect(page.getByText('Nenhum item obrigatório pendente.')).toBeVisible()
      await ok(await api.patch(`/odata/Negocios(${f.negocio})`, { data: { EtapaId: f.e2 } }))
    } finally {
      await api.delete(`/odata/Campos(${campo})`)
      await api.dispose()
    }
  })
})
