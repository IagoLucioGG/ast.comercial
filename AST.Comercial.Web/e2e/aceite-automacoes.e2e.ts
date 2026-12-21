import { expect, request, test, type Page } from '@playwright/test'
import { ADMIN, API, ESTADO_ADMIN, apiComo, ok, unico } from './apoio'

// Roteiro de aceite da área "Automações e integrações" (docs/aceite/04-automacoes-integracoes.md).
// Três fluxos de tela que não tinham e2e: importação de planilha, etiqueta com "Vale para" e chave de API.
// As regras do servidor de cada um estão nos testes de integração (AceiteImportacaoTests, MetasEtiquetasTests e IntegracoesProntasTests).

const toast = (page: Page, texto: string | RegExp) => page.getByRole('status').filter({ hasText: texto })

test.describe('Aceite: automações e integrações', () => {
  test.use({ storageState: ESTADO_ADMIN })

  test('AUT-29 importa clientes de uma planilha CSV pelo assistente e vê no histórico', async ({ page }) => {
    const sufixo = Date.now().toString(36)
    const arquivo = `clientes-aceite-${sufixo}.csv`
    const emailA = `a.${sufixo}@aceite.teste`
    const emailB = `b.${sufixo}@aceite.teste`
    const csv = `Nome;E-mail\nImporta A ${sufixo};${emailA}\nImporta B ${sufixo};${emailB}\n`
    const api = await apiComo(ADMIN)
    try {
      await page.goto('/admin/importacao-dados')
      await expect(page.getByRole('heading', { name: 'O que você quer importar?' })).toBeVisible()
      await page.getByRole('button', { name: 'Continuar' }).click()

      await page.locator('input[type="file"]').setInputFiles({ name: arquivo, mimeType: 'text/csv', buffer: Buffer.from(csv, 'utf8') })
      await expect(page.getByText(arquivo)).toBeVisible()
      await page.getByRole('button', { name: 'Continuar' }).click()

      // O servidor reconhece as colunas pelo cabeçalho.
      await expect(page.getByRole('heading', { name: 'Relacione as colunas com os campos' })).toBeVisible()
      await expect(page.getByLabel('Campo de destino da coluna Nome')).toHaveValue('Nome')
      await expect(page.getByLabel('Campo de destino da coluna E-mail')).toHaveValue('Email')
      await page.getByRole('button', { name: /^\W*Validar/ }).click()

      await expect(page.getByText('Nenhum erro encontrado. O arquivo está pronto para importar.')).toBeVisible()
      await page.getByRole('button', { name: 'Continuar' }).click()
      await page.getByRole('button', { name: /Importar 2 linhas/ }).click()
      await expect(page.getByText('Importação concluída sem erros.')).toBeVisible({ timeout: 30_000 })

      const lista = await ok<{ value: { Id: number; Nome: string }[] }>(
        await api.get(`/odata/Clientes?$filter=${encodeURIComponent(`Email eq '${emailA}' or Email eq '${emailB}'`)}`))
      expect(lista.value.map((c) => c.Nome).sort()).toEqual([`Importa A ${sufixo}`, `Importa B ${sufixo}`])

      await page.getByRole('tab', { name: /Histórico/ }).click()
      const linha = page.getByRole('row').filter({ hasText: arquivo })
      await expect(linha).toBeVisible()
      await expect(linha).toContainText('Concluída')
    } finally {
      const lista = await ok<{ value: { Id: number }[] }>(
        await api.get(`/odata/Clientes?$filter=${encodeURIComponent(`Email eq '${emailA}' or Email eq '${emailB}'`)}`))
      for (const c of lista.value) await api.delete(`/odata/Clientes(${c.Id})`)
      await api.dispose()
    }
  })

  test('AUT-25 cria etiqueta com descrição e "Vale para" só em negócio, e a exclui', async ({ page }) => {
    const nome = unico('Etiqueta aceite')
    const api = await apiComo(ADMIN)
    try {
      await page.goto('/admin/etiquetas')
      await page.locator('button.adm-btn.primario', { hasText: 'Nova' }).click()
      const modal = page.getByRole('dialog', { name: 'Novo Etiqueta' })

      // Nome é obrigatório.
      await modal.getByRole('button', { name: 'Salvar' }).click()
      await expect(modal.getByRole('alert').filter({ hasText: 'Nome é obrigatório.' })).toBeVisible()

      await modal.getByRole('textbox', { name: 'Nome', exact: true }).fill(nome)
      await modal.getByRole('textbox', { name: 'Descrição' }).fill('Clientes que pediram retorno em 30 dias')
      await modal.getByRole('group', { name: 'Vale para' }).getByLabel('Negócio').check()
      await modal.getByRole('button', { name: 'Salvar' }).click()
      await expect(toast(page, 'Etiqueta criada.')).toBeVisible()
      await expect(page.getByRole('row').filter({ hasText: nome })).toBeVisible()

      const r = await ok<{ value: { Id: number; Descricao: string | null; ValePara: string[] }[] }>(
        await api.get(`/odata/Etiquetas?$filter=${encodeURIComponent(`Nome eq '${nome}'`)}`))
      expect(r.value).toHaveLength(1)
      expect(r.value[0]).toMatchObject({ Descricao: 'Clientes que pediram retorno em 30 dias', ValePara: ['Negocio'] })

      await page.getByRole('button', { name: `Excluir ${nome}` }).click()
      await page.getByRole('dialog', { name: 'Excluir Etiqueta' }).getByRole('button', { name: 'Excluir' }).click()
      await expect(toast(page, 'Etiqueta excluída.')).toBeVisible()
      await expect(page.getByRole('row').filter({ hasText: nome })).toHaveCount(0)
    } finally {
      const r = await ok<{ value: { Id: number }[] }>(await api.get(`/odata/Etiquetas?$filter=${encodeURIComponent(`Nome eq '${nome}'`)}`))
      for (const e of r.value) await api.delete(`/odata/Etiquetas(${e.Id})`)
      await api.dispose()
    }
  })

  test('AUT-28 cria chave de API para um usuário de integração, usa no X-Api-Key e revoga', async ({ page }) => {
    const nomeUsuario = unico('Integração aceite')
    const nomeChave = unico('Zapier aceite')
    const api = await apiComo(ADMIN)
    const usuario = await ok<{ Id: number }>(await api.post('/odata/Usuarios', {
      data: { Nome: nomeUsuario, Email: `${Date.now().toString(36)}@integracoes.teste`, Tipo: 'Integracao' },
    }))
    try {
      await page.goto('/admin/integracoes-prontas')
      await page.getByRole('tab', { name: 'Chaves de API' }).click()
      await page.getByRole('button', { name: /Nova chave/ }).click()
      const modal = page.getByRole('dialog', { name: 'Nova chave de API' })
      await modal.getByLabel(/^Nome/).fill(nomeChave)
      await modal.getByLabel(/^Usuário de integração/).selectOption({ label: nomeUsuario })
      await modal.getByRole('button', { name: 'Criar chave' }).click()

      // A chave aparece uma vez só.
      const exibida = page.getByRole('dialog', { name: 'Sua nova chave' })
      const chave = (await exibida.locator('.adm-token').innerText()).trim()
      expect(chave).toMatch(/^astk_/)
      await exibida.getByRole('button', { name: 'Já guardei' }).click()
      await expect(page.getByRole('row').filter({ hasText: nomeChave })).toContainText('Ativa')
      await expect(page.getByText(chave)).toHaveCount(0)

      const comChave = await request.newContext({ baseURL: API, extraHTTPHeaders: { 'X-Api-Key': chave } })
      expect((await comChave.get('/odata/Clientes?$top=1')).status()).toBe(200)

      await page.getByRole('button', { name: `Revogar ${nomeChave}` }).click()
      await page.getByRole('dialog', { name: 'Revogar chave' }).getByRole('button', { name: 'Revogar' }).click()
      await expect(page.getByRole('row').filter({ hasText: nomeChave })).toContainText('Revogada em')
      expect((await comChave.get('/odata/Clientes?$top=1')).status()).toBe(401)
      await comChave.dispose()
    } finally {
      await api.patch(`/odata/Usuarios(${usuario.Id})`, { data: { Ativo: false } })
      await api.dispose()
    }
  })
})
