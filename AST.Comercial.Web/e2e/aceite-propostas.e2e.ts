import { expect, test, type Page } from '@playwright/test'
import { ADMIN, ESTADO_ADMIN, apiComo, lerDados, ok, unico } from './apoio'

// Aceite de propostas e aprovações (PRO-xx): três fluxos de tela sem e2e antes.
//  1. Aprovador rejeita uma proposta na tela Aprovações (motivo obrigatório) e a encontra no Histórico.
//  2. Funil sem "Permitir gerar propostas" some com "Nova proposta"; funil com tela cheia mostra "Sair".
//  3. Configurações > Integrações e aplicativos > Assinatura eletrônica: campos por provedor e salvar.

const toast = (page: Page, texto: string) => page.getByRole('status').filter({ hasText: texto })
type Api = Awaited<ReturnType<typeof apiComo>>

async function idDoAdmin(api: Api) {
  const r = await ok<{ value: { Id: number }[] }>(await api.get(`/odata/Usuarios?$filter=${encodeURIComponent(`Email eq '${ADMIN.email}'`)}&$select=Id`))
  return r.value[0]!.Id
}

async function funilComNegocio(api: Api, opcoes: Record<string, unknown>) {
  const nome = unico('Funil aceite')
  const funil = (await ok<{ Id: number }>(await api.post('/odata/Funis', { data: { Nome: nome, Ordem: 76, ...opcoes } }))).Id
  const etapa = (await ok<{ Id: number }>(await api.post(`/odata/Funis(${funil})/Etapas`, { data: { Nome: 'Única', Ordem: 1 } }))).Id
  const titulo = unico('Negócio aceite')
  const negocio = (await ok<{ Id: number }>(await api.post('/odata/Negocios', {
    data: { Titulo: titulo, ClienteId: lerDados().clienteId, FunilId: funil, EtapaId: etapa, Valor: 1000 },
  }))).Id
  return { nome, funil, negocio, titulo }
}

test.describe('Aceite: propostas e aprovações', () => {
  test.use({ storageState: ESTADO_ADMIN })

  test('aprovador rejeita a proposta com motivo e ela vai para o Histórico', async ({ page }) => {
    const api = await apiComo(ADMIN)
    // Cliente próprio: a regra só pega as propostas deste teste.
    const cliente = (await ok<{ Id: number }>(await api.post('/odata/Clientes', { data: { Nome: unico('Cliente aprovação aceite') } }))).Id
    const nomeFluxo = unico('Regra aceite proposta')
    const fluxo = (await ok<{ id: number }>(await api.post('/api/fluxos-aprovacao', {
      data: {
        nome: nomeFluxo, entidade: 'Proposta', tipo: 'Bloqueio', ordem: 0, mensagem: null,
        filtros: [{ grupo: 0, campoReferencia: 'ClienteId', operador: 'Igual', valor: String(cliente) }],
        niveis: [{ descricao: 'Diretoria', aprovadores: [{ usuarioId: await idDoAdmin(api) }] }],
      },
    }))).id
    try {
      await ok(await api.post('/odata/Propostas', { data: { Titulo: unico('Proposta para rejeitar'), ClienteId: cliente } }))

      await page.goto('/aprovacoes')
      await expect(page.getByRole('heading', { name: 'Aprovações' })).toBeVisible()
      const cartao = page.getByRole('article', { name: /Aprovação da proposta/ }).filter({ hasText: nomeFluxo })
      await expect(cartao).toBeVisible()
      await cartao.getByRole('button', { name: 'Rejeitar' }).click()

      const dialogo = page.getByRole('dialog', { name: 'Rejeitar' })
      await dialogo.getByRole('button', { name: 'Rejeitar' }).click()
      await expect(dialogo.getByRole('alert')).toContainText('Informe o motivo da rejeição.')
      await dialogo.getByPlaceholder('Explique o motivo da rejeição').fill('Desconto acima da política')
      await dialogo.getByRole('button', { name: 'Rejeitar' }).click()
      await expect(toast(page, 'Proposta rejeitada.')).toBeVisible()
      await expect(cartao).toHaveCount(0) // saiu de "Pendentes para mim"

      await page.getByRole('tab', { name: /Histórico/ }).click()
      const noHistorico = page.getByRole('article', { name: /Aprovação da proposta/ }).filter({ hasText: nomeFluxo })
      await expect(noHistorico).toBeVisible()
      await expect(noHistorico).toContainText('Rejeitada')
      await expect(noHistorico).toContainText('Desconto acima da política')
    } finally {
      await api.delete(`/odata/FluxosAprovacao(${fluxo})`)
      await api.dispose()
    }
  })

  test('funil sem "Permitir gerar propostas" esconde Nova proposta, e o funil em tela cheia mostra Sair', async ({ page }) => {
    const api = await apiComo(ADMIN)
    const cliente = lerDados().clienteId
    const semPropostas = await funilComNegocio(api, { PodeGerarPropostas: false })
    const telaCheia = await funilComNegocio(api, { AbrirPropostasEmTelaCheia: true })
    try {
      // O servidor também recusa criar proposta ligada ao negócio do funil bloqueado.
      const recusada = await api.post('/odata/Propostas', { data: { Titulo: unico('Proposta barrada'), ClienteId: cliente, NegocioId: semPropostas.negocio } })
      expect(recusada.status()).toBe(422)
      // Lê o JSON: o texto cru vem com os acentos escapados (\u00E3).
      expect(((await recusada.json()) as { erro: string }).erro).toContain('não permite gerar propostas')

      await page.goto(`/negocios/${semPropostas.negocio}`)
      await expect(page.getByText(semPropostas.titulo).first()).toBeVisible()
      await expect(page.getByRole('link', { name: /Nova proposta/ })).toHaveCount(0)

      await page.goto(`/negocios/${telaCheia.negocio}`)
      await expect(page.getByText(telaCheia.titulo).first()).toBeVisible()
      await expect(page.getByRole('link', { name: /Nova proposta/ }).first()).toBeVisible()

      const proposta = (await ok<{ Id: number }>(await api.post('/odata/Propostas', {
        data: { Titulo: unico('Proposta tela cheia'), ClienteId: cliente, NegocioId: telaCheia.negocio },
      }))).Id
      await page.goto(`/propostas/${proposta}`)
      const sair = page.locator('button.sair-tela-cheia') // o menu lateral também tem um "Sair" (logout)
      await expect(sair).toBeVisible()
      await expect(sair).toContainText('Sair')
      await expect(page.locator('button.voltar')).toHaveCount(0)
      await sair.click()
      await expect(page).toHaveURL(new RegExp(`/negocios/${telaCheia.negocio}$`))
    } finally {
      await api.dispose()
    }
  })

  test('administrador vê os campos de cada provedor de assinatura eletrônica e salva a configuração', async ({ page }) => {
    const api = await apiComo(ADMIN)
    try {
      await page.goto('/admin/integracoes')
      const secao = page.getByRole('region', { name: 'Assinatura eletrônica' })
      await expect(secao).toBeVisible()
      await secao.scrollIntoViewIfNeeded()

      await secao.getByLabel('Provedor').selectOption('Clicksign')
      await expect(secao.getByLabel(/^Token de acesso/)).toBeVisible()
      await expect(secao.getByLabel(/^cryptKey/)).toHaveCount(0)
      await expect(secao.getByLabel('Endereço do webhook')).toHaveValue(/\/api\/publico\/assinatura\/clicksign$/)

      await secao.getByLabel('Provedor').selectOption('D4Sign')
      await expect(secao.getByLabel(/^tokenAPI/)).toBeVisible()
      await expect(secao.getByLabel(/^cryptKey/)).toBeVisible()
      await expect(secao.getByLabel(/^Cofre/)).toBeVisible()
      await expect(secao.getByLabel('Endereço do webhook')).toHaveValue(/\/api\/publico\/assinatura\/d4sign$/)
      await expect(secao.getByText('as credenciais do anterior são descartadas')).toBeVisible()
      await expect(secao.getByRole('button', { name: 'Testar conexão' })).toBeDisabled() // sem token salvo

      // Volta ao Clicksign, desligado, e salva: nenhuma credencial é exigida para guardar desligado.
      await secao.getByLabel('Provedor').selectOption('Clicksign')
      await expect(secao.getByLabel('Assinatura eletrônica ligada nesta empresa')).not.toBeChecked()
      await secao.getByRole('button', { name: 'Salvar' }).click()
      await expect(toast(page, 'Assinatura eletrônica salva.')).toBeVisible()

      const cfg = await ok<{ habilitado: boolean; provedor: string; tokenConfigurado: boolean }>(await api.get('/api/assinatura-eletronica/configuracao'))
      expect(cfg.provedor).toBe('Clicksign')
      expect(cfg.habilitado).toBe(false)
    } finally {
      await api.dispose()
    }
  })
})
