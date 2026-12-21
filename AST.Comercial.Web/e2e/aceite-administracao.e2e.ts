// Aceite de Segurança e Administração (docs/aceite/05-seguranca-administracao.md): usuários, perfis e equipes pelas telas.
// Cada teste limpa o que criou, mesmo quando falha no meio.
import { expect, test } from '@playwright/test'
import { ADMIN, ESTADO_ADMIN, VENDEDOR, apiComo, lista, ok, unico } from './apoio'

test.use({ storageState: ESTADO_ADMIN })

test('ADM-24 e ADM-25: cria um usuário, desativa, acha na lista de inativos e reativa', async ({ page }) => {
  const nome = unico('Usuário Aceite')
  const email = `aceite-${Date.now().toString(36)}${Math.floor(Math.random() * 1000)}@teste.local`
  const api = await apiComo(ADMIN)
  const perfis = await ok<{ id: number; nome: string; base: string; padrao: boolean }[]>(await api.get('/api/permissoes/perfis'))
  const perfilVendedor = perfis.find((p) => p.padrao && p.base === 'Vendedor')!
  try {
    await page.goto('/admin/usuarios')
    await page.getByRole('button', { name: 'Novo usuário' }).click()
    const dialogo = page.getByRole('dialog', { name: 'Novo usuário' })
    await dialogo.locator('#us-nome').fill(nome)
    await dialogo.locator('#us-email').fill(email)
    await dialogo.locator('#us-perfil').selectOption({ label: perfilVendedor.nome })
    await dialogo.locator('#us-senha').fill('Aceite@2026!x')
    await dialogo.getByRole('button', { name: 'Salvar' }).click()
    await expect(page.getByText('Usuário criado.').first()).toBeVisible()

    await page.getByLabel('Buscar usuário').fill(email)
    const linha = page.getByRole('row').filter({ hasText: email })
    await expect(linha).toContainText('Ativo')

    await page.getByRole('button', { name: `Desativar ${nome}` }).click()
    await page.getByRole('dialog', { name: 'Desativar usuário' }).getByRole('button', { name: 'Desativar', exact: true }).click()
    await expect(page.getByText('Usuário desativado.').first()).toBeVisible()
    await expect(linha).toHaveCount(0) // a lista padrão mostra só os ativos

    await page.getByLabel('Filtrar por status').selectOption('inativos')
    await expect(linha).toContainText('Inativo')

    await page.getByRole('button', { name: `Ativar ${nome}` }).click()
    await expect(page.getByText('Usuário ativado.').first()).toBeVisible()
    await page.getByLabel('Filtrar por status').selectOption('ativos')
    await expect(linha).toContainText('Ativo')

    // Conferido no servidor: o usuário está ativo de novo.
    const usuarios = lista<{ Id: number; Ativo: boolean }>(await ok(await api.get(`/odata/Usuarios@Todos?$filter=Email eq '${email}'&$select=Id,Ativo`)))
    expect(usuarios[0]?.Ativo).toBe(true)
  } finally {
    const resp = await api.get(`/odata/Usuarios@Todos?$filter=Email eq '${email}'&$select=Id`)
    if (resp.ok()) for (const u of lista<{ Id: number }>(await resp.json())) await api.delete(`/odata/Usuarios(${u.Id})`)
    await api.dispose()
  }
})

test('ADM-15: duplica um perfil, renomeia e exclui', async ({ page }) => {
  const copia = unico('Perfil Cópia')
  const renomeado = unico('Perfil Renomeado')
  const api = await apiComo(ADMIN)
  const perfis = await ok<{ id: number; nome: string; base: string; padrao: boolean }[]>(await api.get('/api/permissoes/perfis'))
  const vendedor = perfis.find((p) => p.padrao && p.base === 'Vendedor')!
  try {
    await page.goto('/admin/perfis')
    const lista = page.getByRole('complementary', { name: 'Perfis de acesso' })
    await lista.getByRole('button', { name: new RegExp(`^${vendedor.nome}`) }).click()
    await page.getByRole('button', { name: 'Duplicar' }).click()
    const duplicar = page.getByRole('dialog', { name: `Duplicar "${vendedor.nome}"` })
    await duplicar.locator('#pf-nome').fill(copia)
    await duplicar.getByRole('button', { name: 'Salvar' }).click()
    await expect(page.getByRole('heading', { level: 3, name: copia, exact: true })).toBeVisible()

    await page.getByRole('button', { name: 'Renomear' }).click()
    const editar = page.getByRole('dialog', { name: 'Editar perfil' })
    await editar.locator('#pf-nome').fill(renomeado)
    await editar.getByRole('button', { name: 'Salvar' }).click()
    await expect(page.getByRole('heading', { level: 3, name: renomeado })).toBeVisible()

    await page.getByRole('button', { name: 'Excluir', exact: true }).click()
    const excluir = page.getByRole('dialog', { name: `Excluir perfil: ${renomeado}` })
    await expect(excluir).toContainText('O perfil não tem usuários.')
    await excluir.getByRole('button', { name: 'Excluir', exact: true }).click()
    await expect(page.getByText('Perfil excluído.').first()).toBeVisible()
    await expect(lista.getByRole('button', { name: new RegExp(`^${renomeado}`) })).toHaveCount(0)

    const depois = await ok<{ nome: string }[]>(await api.get('/api/permissoes/perfis'))
    expect(depois.some((p) => p.nome === renomeado || p.nome === copia)).toBe(false)
  } finally {
    const todos = await ok<{ id: number; nome: string }[]>(await api.get('/api/permissoes/perfis'))
    for (const p of todos.filter((x) => x.nome === copia || x.nome === renomeado)) await api.delete(`/api/permissoes/perfis/${p.id}`)
    await api.dispose()
  }
})

test('ADM-26: cria uma equipe, define o responsável e exclui', async ({ page }) => {
  const nome = unico('Equipe Aceite')
  const api = await apiComo(ADMIN)
  try {
    await page.goto('/admin/equipes')
    await page.getByRole('button', { name: 'Nova equipe' }).click()
    const dialogo = page.getByRole('dialog', { name: 'Nova equipe' })
    await dialogo.locator('#eq-nome').fill(nome)
    await dialogo.getByRole('button', { name: 'Salvar' }).click()
    await expect(page.getByText('Equipe criada.').first()).toBeVisible()

    await page.getByRole('button', { name: `Gerir membros de ${nome}` }).click()
    const painel = page.getByRole('dialog', { name: `Membros: ${nome}` })
    await painel.locator('#mb-usuario').selectOption({ label: `${VENDEDOR.nome} (${VENDEDOR.email})` })
    await painel.locator('#mb-papel').selectOption('Lider')
    // O nome acessível do botão inclui o ícone ("󰐕 Adicionar"): procura pelo fim do texto.
    await painel.getByRole('button', { name: /Adicionar$/ }).click()
    await expect(painel).toContainText('1 membro(s)')
    await expect(painel.getByText('Responsável', { exact: true }).first()).toBeVisible()
    await painel.getByRole('button', { name: 'Fechar' }).first().click()

    const linha = page.getByRole('row').filter({ hasText: nome })
    await expect(linha).toContainText(VENDEDOR.nome) // coluna Responsável

    await page.getByRole('button', { name: `Excluir ${nome}` }).click()
    await page.getByRole('dialog', { name: 'Excluir equipe' }).getByRole('button', { name: 'Excluir', exact: true }).click()
    await expect(page.getByText('Equipe excluída.').first()).toBeVisible()
    await expect(linha).toHaveCount(0)
  } finally {
    const lista = await api.get(`/odata/Equipes?$filter=Nome eq '${nome}'&$select=Id`)
    if (lista.ok()) for (const e of (await lista.json()).value as { Id: number }[]) await api.delete(`/odata/Equipes(${e.Id})`)
    await api.dispose()
  }
})
