import { expect, test } from '@playwright/test'
import { ADMIN, entrar } from './apoio'

test.describe('Login', () => {
  test('senha errada mostra o erro e continua no login', async ({ page }) => {
    await page.goto('/login')
    await page.getByLabel('Email').fill(ADMIN.email)
    await page.getByLabel('Senha', { exact: true }).fill('senha-errada')
    await page.getByRole('button', { name: 'Entrar' }).click()

    await expect(page.getByRole('alert')).toHaveText(/Credenciais inválidas/)
    await expect(page).toHaveURL(/\/login/)
  })

  test('campos vazios pedem preenchimento', async ({ page }) => {
    await page.goto('/login')
    await page.getByRole('button', { name: 'Entrar' }).click()
    await expect(page.getByRole('alert')).toHaveText(/Preencha todos os campos/)
  })

  test('sem sessão, qualquer tela leva ao login', async ({ page }) => {
    await page.goto('/negocios')
    await expect(page).toHaveURL(/\/login/)
  })

  test('com sessão, entra e vê o menu', async ({ page }) => {
    await entrar(page, ADMIN)
    await expect(page.getByRole('complementary', { name: 'Menu principal' })).toBeVisible()
    // Já logado, voltar ao login redireciona para o início.
    await page.goto('/login')
    await expect(page).not.toHaveURL(/\/login/)
  })
})
