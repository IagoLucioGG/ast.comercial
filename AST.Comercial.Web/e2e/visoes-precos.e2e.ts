import { expect, test, type Page } from '@playwright/test'
import { ADMIN, ESTADO_ADMIN, ESTADO_VENDEDOR, apiComo, ok, unico } from './apoio'

// Abas compartilhadas com trava "só o dono altera" e listas de preço em Configurações.

const toast = (page: Page, texto: string) => page.getByRole('status').filter({ hasText: texto })

async function removerAba(id: number) {
  const api = await apiComo(ADMIN)
  await api.delete(`/odata/Visualizacoes(${id})`)
  await api.dispose()
}

test.describe('Abas compartilhadas (admin)', () => {
  test.use({ storageState: ESTADO_ADMIN })

  test('cria aba travada pela tela', async ({ page }) => {
    const nome = unico('Clientes travados')
    await page.goto('/clientes')
    await page.getByRole('button', { name: 'Nova aba' }).click()
    await page.getByPlaceholder('Ex: Administradores ativos').fill(nome)
    await page.getByLabel('Só eu posso alterar ou excluir esta aba').check()
    await page.getByRole('button', { name: /Criar aba/ }).click()
    await expect(toast(page, 'Aba salva.')).toBeVisible()
    await expect(page.getByRole('button', { name: new RegExp(nome) }).first()).toBeVisible()

    const api = await apiComo(ADMIN)
    const r = await ok<{ value: { Id: number; SomenteDonoEdita: boolean }[] }>(
      await api.get(`/odata/Visualizacoes?$filter=${encodeURIComponent(`Nome eq '${nome}'`)}`))
    await api.dispose()
    expect(r.value[0]!.SomenteDonoEdita).toBe(true)
    await removerAba(r.value[0]!.Id)
  })

  test('listas de preço ficam em Configurações', async ({ page }) => {
    await page.goto('/admin/listas-preco')
    await expect(page.getByRole('heading', { name: 'Listas de preço' }).first()).toBeVisible()
    await expect(page.getByRole('button', { name: /Nova lista/ })).toBeVisible()
  })
})

test.describe('Abas compartilhadas (vendedora)', () => {
  test.use({ storageState: ESTADO_VENDEDOR })

  test('vê a aba travada do admin mas não edita nem exclui', async ({ page }) => {
    const nome = unico('Aba do gestor')
    const api = await apiComo(ADMIN)
    const id = (await ok<{ Id: number }>(await api.post('/odata/Visualizacoes', {
      data: { Nome: nome, EntidadeAlvo: 'Cliente', SomenteDonoEdita: true, Ordem: 99 },
    }))).Id
    await api.dispose()
    try {
      await page.goto('/clientes')
      await page.getByRole('button', { name: `Ações da aba ${nome}`, exact: true }).click()
      await expect(page.getByText('Compartilhada com você. Só quem criou altera.')).toBeVisible()
      await expect(page.getByRole('button', { name: 'Editar aba' })).toHaveCount(0)
      await expect(page.getByRole('button', { name: 'Excluir aba' })).toHaveCount(0)
    } finally { await removerAba(id) }
  })
})
