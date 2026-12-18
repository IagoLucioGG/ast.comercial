import { expect, test } from '@playwright/test'
import { ADMIN, ESTADO_ADMIN, apiComo, lerDados, ok, unico } from './apoio'

// Ações novas e ajustadas das automações (paridade 5.2), configuradas pela tela.
// A execução em si está coberta nos testes da API (AutomacoesAcoesTests).

test.describe('Automações: ações de negócio', () => {
  test.use({ storageState: ESTADO_ADMIN })

  test('configura perder com motivo, colaborador e campo personalizado', async ({ page }) => {
    const api = await apiComo(ADMIN)
    const nomeCampo = unico('Canal automação')
    const campoId = (await ok<{ Id: number }>(await api.post('/odata/Campos', { data: { Nome: nomeCampo, Tipo: 'Texto', EntidadeAlvo: 'Negocio', Visivel: true } }))).Id
    const nome = unico('Perde e avisa')
    const nomeMotivo = unico('Sem orçamento')
    const motivo = await ok<{ Id?: number; id?: number }>(await api.post('/odata/AdminCadastros/motivos-perda', { data: { Nome: nomeMotivo, Ordem: 90 } }))
    const motivoId = motivo.Id ?? motivo.id
    try {
      await page.goto('/admin/automacoes')
      await page.getByRole('listbox', { name: 'Entidades com automação' }).getByRole('option', { name: 'Negócio' }).click()
      await page.getByRole('button', { name: 'Nova automação' }).click()
      const editor = page.getByRole('dialog', { name: 'Regras da automação (nova)' })
      await editor.getByLabel('Nome *').fill(nome)
      await editor.getByLabel('Quando executar *').selectOption({ value: 'Editado' })

      await editor.getByLabel('Tipo de ação a adicionar').selectOption({ label: 'Perder negócio' })
      await editor.getByRole('button', { name: 'Adicionar ação' }).click()
      await editor.getByRole('combobox', { name: /Motivo da perda/ }).selectOption({ label: nomeMotivo })

      await editor.getByLabel('Tipo de ação a adicionar').selectOption({ label: 'Adicionar colaborador' })
      await editor.getByRole('button', { name: 'Adicionar ação' }).click()
      await editor.getByRole('combobox', { name: /Usuário que passa a colaborar/ }).selectOption({ label: 'Vendedora E2E' })

      await editor.getByLabel('Tipo de ação a adicionar').selectOption({ label: 'Editar dados' })
      await editor.getByRole('button', { name: 'Adicionar ação' }).click()
      // Status do negócio não aparece para edição direta (muda por Ganhar/Perder/Alterar status).
      await expect(editor.getByLabel('Campo da alteração 1').locator('option[value="StatusId"]')).toHaveCount(0)
      await editor.getByLabel('Campo da alteração 1').selectOption({ label: nomeCampo })
      await editor.getByLabel('Novo valor da alteração 1').fill('Indicação')

      await editor.getByRole('button', { name: /^\W*Salvar\W*$/ }).click()
      await expect(page.getByRole('status').filter({ hasText: 'Automação salva.' })).toBeVisible()

      const r = await ok<{ itens: { acoes: { tipo: string; configuracao: Record<string, unknown> }[] }[] }>(
        await api.get(`/api/automacoes?entidadeAlvo=Negocio&busca=${encodeURIComponent(nome)}&top=10`))
      const acoes = r.itens[0]!.acoes
      expect(acoes.map((a) => a.tipo)).toEqual(['PerderNegocio', 'AdicionarColaborador', 'EditarDados'])
      expect(acoes[0]!.configuracao.motivoPerdaId).toBe(motivoId)
      expect(acoes[1]!.configuracao.usuarioId).toBe(lerDados().vendedorId)
      expect(acoes[2]!.configuracao.alteracoes).toEqual([{ campoId, valor: 'Indicação' }])
    } finally {
      // "Editado" sem condição pegaria todo negócio do ambiente de testes: desativa logo.
      const r = await ok<{ itens: { id: number }[] }>(await api.get(`/api/automacoes?entidadeAlvo=Negocio&busca=${encodeURIComponent(nome)}&top=10`))
      for (const a of r.itens) await api.post(`/api/automacoes/${a.id}/desativar`)
      await api.delete(`/odata/Campos(${campoId})`)
      await api.dispose()
    }
  })
})
