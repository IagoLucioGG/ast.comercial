import { expect, test } from '@playwright/test'
import { ADMIN, ESTADO_ADMIN, ESTADO_VENDEDOR, apiComo, ok, unico } from './apoio'

test.describe('Configurações como administrador', () => {
  test.use({ storageState: ESTADO_ADMIN })

  test('tela inicial com os painéis e a busca', async ({ page }) => {
    await page.goto('/admin')
    await expect(page.getByRole('heading', { level: 1, name: 'Configurações' })).toBeVisible()
    for (const painel of ['Geral', 'Usuários', 'Propostas e vendas', 'Integrações', 'Opções pré-cadastradas'])
      await expect(page.getByRole('heading', { level: 2, name: painel })).toBeVisible()

    await page.getByLabel('Buscar configuração').fill('motivo')
    await page.getByLabel('Buscar configuração').press('Enter')
    await expect(page).toHaveURL(/\/admin\/motivos-perda/)
  })

  test('cria um perfil e muda a permissão de excluir negócios', async ({ page }) => {
    const nome = unico('Perfil E2E')
    await page.goto('/admin/perfis')
    const lista = page.getByRole('complementary', { name: 'Perfis de acesso' })
    await lista.getByRole('button', { name: 'Novo' }).click()

    await page.locator('#pf-nome').fill(nome)
    await page.getByRole('dialog').getByRole('button', { name: 'Salvar' }).click()
    await expect(page.getByRole('heading', { level: 3, name: nome })).toBeVisible()

    const excluir = page.getByRole('checkbox', { name: /^Negócios: excluir$/i })
    const marcadoAntes = await excluir.isChecked()
    await excluir.click()
    await expect(page.getByText(/alteraç(ão|ões) não salva/)).toBeVisible()
    await page.getByRole('button', { name: 'Salvar permissões' }).click()
    await expect(page.getByText('Nenhuma alteração pendente.')).toBeVisible()

    // Conferido no servidor
    const api = await apiComo(ADMIN)
    const perfis = await ok<{ id: number; nome: string }[]>(await api.get('/api/permissoes/perfis'))
    const perfil = perfis.find((p) => p.nome === nome)!
    const matriz = await ok<{ permissoes: { entidade: string; podeExcluir: boolean }[] }>(await api.get(`/api/permissoes?perfilId=${perfil.id}`))
    expect(matriz.permissoes.find((p) => p.entidade === 'Negocio')?.podeExcluir).toBe(!marcadoAntes)
    await api.dispose()
  })
})

test.describe('Configurações como vendedora', () => {
  test.use({ storageState: ESTADO_VENDEDOR })

  test('não vê o menu de configurações e não entra pela URL', async ({ page }) => {
    await page.goto('/')
    const menu = page.getByRole('complementary', { name: 'Menu principal' })
    await expect(menu.getByRole('link', { name: 'Negócios' })).toBeVisible()
    await expect(menu.getByRole('link', { name: 'Configurações' })).toHaveCount(0)

    await page.goto('/admin/perfis')
    await expect(page).not.toHaveURL(/\/admin/)
    await expect(page.getByRole('status').filter({ hasText: 'Sem permissão' })).toBeVisible()
  })
})
