import { expect, test, type Page } from '@playwright/test'
import { ADMIN, ESTADO_ADMIN, apiComo, lerDados, ok, unico } from './apoio'

// Regra de aprovação de negócio: criada na tela e aplicada ao ganhar. Cada teste usa o próprio funil
// como condição, para a regra não pegar negócios dos outros testes; a regra é desativada no fim.

const toast = (page: Page, texto: string) => page.getByRole('status').filter({ hasText: texto })
type Api = Awaited<ReturnType<typeof apiComo>>

async function funilComNegocio(api: Api, valor: number) {
  const nomeFunil = unico('Funil aprovação')
  const funil = (await ok<{ Id: number }>(await api.post('/odata/Funis', { data: { Nome: nomeFunil, Ordem: 73 } }))).Id
  const etapa = (await ok<{ Id: number }>(await api.post(`/odata/Funis(${funil})/Etapas`, { data: { Nome: 'Única', Ordem: 1 } }))).Id
  const negocio = (await ok<{ Id: number }>(await api.post('/odata/Negocios', {
    data: { Titulo: unico('Negócio com aprovação'), ClienteId: lerDados().clienteId, FunilId: funil, EtapaId: etapa, Valor: valor },
  }))).Id
  return { funil, nomeFunil, negocio }
}

async function idDoAdmin(api: Api) {
  const r = await ok<{ value: { Id: number }[] }>(await api.get(`/odata/Usuarios?$filter=${encodeURIComponent(`Email eq '${ADMIN.email}'`)}&$select=Id`))
  return r.value[0]!.Id
}

async function desativar(api: Api, fluxo: number | undefined) {
  if (fluxo) await api.delete(`/odata/FluxosAprovacao(${fluxo})`)
}

test.describe('Regra de aprovação de negócio', () => {
  test.use({ storageState: ESTADO_ADMIN })

  test('admin cria a regra de negócio na tela', async ({ page }) => {
    const api = await apiComo(ADMIN)
    const { nomeFunil } = await funilComNegocio(api, 10)
    const nome = unico('Negócios do funil')
    let fluxoId: number | undefined
    try {
      await page.goto('/admin/fluxos-aprovacao')
      await page.getByRole('button', { name: /Novo fluxo/ }).click()
      await page.locator('#fa-nome').fill(nome)
      await page.locator('#fa-entidade').selectOption({ label: 'Negócio' })
      await page.getByRole('button', { name: /Adicionar grupo/ }).click()
      await page.getByLabel('Campo da condição 1.1').selectOption({ label: 'Funil' })
      await page.getByLabel('Valor da condição 1.1').selectOption({ label: nomeFunil })
      await page.getByLabel('Usuário aprovador 1 do nível 1').selectOption({ index: 1 })
      await page.getByRole('button', { name: 'Salvar fluxo' }).click()
      await expect(toast(page, 'Fluxo salvo.')).toBeVisible()
      await expect(page.getByRole('row').filter({ hasText: nome })).toContainText('Negócio')

      const lista = await ok<{ id: number; nome: string; entidade: string }[]>(await api.get('/api/fluxos-aprovacao'))
      const salvo = lista.find((f) => f.nome === nome)!
      fluxoId = salvo.id
      expect(salvo.entidade).toBe('Negocio')
    } finally {
      await desativar(api, fluxoId)
      await api.dispose()
    }
  })

  test('negócio pede aprovação no ganhar e, aprovado, pode ser ganho', async ({ page }) => {
    const api = await apiComo(ADMIN)
    const { funil, negocio } = await funilComNegocio(api, 250000)
    const fluxo = (await ok<{ id: number }>(await api.post('/api/fluxos-aprovacao', {
      data: {
        nome: unico('Negócio grande'), entidade: 'Negocio', tipo: 'ControleAlcada', ordem: 0, mensagem: 'Fale com a diretoria.',
        filtros: [{ grupo: 0, campoReferencia: 'FunilId', operador: 'Igual', valor: String(funil) }],
        niveis: [{ descricao: 'Diretoria', aprovadores: [{ usuarioId: await idDoAdmin(api) }] }],
      },
    }))).id
    try {
      await page.goto(`/negocios/${negocio}`)
      await page.getByRole('button', { name: /Ganhar/ }).first().click()
      const modal = page.getByRole('dialog', { name: 'Ganhar negócio' })
      await expect(modal.getByRole('alert')).toContainText('precisa de aprovação')
      await expect(modal.getByRole('alert')).toContainText('Fale com a diretoria.')
      await expect(modal.getByRole('button', { name: 'Marcar como ganho' })).toBeDisabled()
      await modal.getByRole('button', { name: /Solicitar aprovação/ }).click()
      await expect(toast(page, 'Aprovação solicitada.')).toBeVisible()
      await expect(modal.getByRole('alert')).toContainText('aguardando aprovação')
      await expect(modal.getByRole('button', { name: /Solicitar aprovação/ })).toHaveCount(0)

      // Caixa de aprovações: o pedido aparece como negócio, com link para ele.
      await page.goto('/aprovacoes')
      const cartao = page.getByRole('article', { name: `Aprovação do negócio Negócio ${negocio}` })
      await expect(cartao).toBeVisible()
      await expect(cartao.getByRole('link', { name: /Abrir negócio/ })).toHaveAttribute('href', `/negocios/${negocio}`)

      const minhas = await ok<{ id: number; registroId: number; entidade: string }[]>(await api.get('/api/aprovacoes/minhas'))
      const sol = minhas.find((s) => s.entidade === 'Negocio' && s.registroId === negocio)!
      await ok(await api.post(`/api/aprovacoes/${sol.id}/aprovar`, { data: { comentario: 'Ok' } }))

      await page.goto(`/negocios/${negocio}`)
      await page.getByRole('button', { name: /Ganhar/ }).first().click()
      const modal2 = page.getByRole('dialog', { name: 'Ganhar negócio' })
      await expect(modal2.getByRole('button', { name: 'Marcar como ganho' })).toBeEnabled()
    } finally {
      await desativar(api, fluxo)
      await api.dispose()
    }
  })
})
