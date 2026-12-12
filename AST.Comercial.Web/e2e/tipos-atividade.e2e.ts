import { expect, test, type Page } from '@playwright/test'
import { ADMIN, ESTADO_ADMIN, ESTADO_VENDEDOR, apiComo, ok, unico } from './apoio'

const toast = (page: Page, texto: string | RegExp) => page.getByRole('status').filter({ hasText: texto })

interface Tipo { id: number; nome: string; icone: string | null; cor: string | null; padrao: boolean }

/** Tipos pela rota do cadastro (JSON camelCase). */
async function tipos(): Promise<Tipo[]> {
  const api = await apiComo(ADMIN)
  const r = await ok<Tipo[]>(await api.get('/odata/AdminCadastros/tipos-atividade'))
  await api.dispose()
  return r
}

async function novoTipo(nome: string, icone = 'mdi-star-outline') {
  const api = await apiComo(ADMIN)
  const t = await ok<Tipo>(await api.post('/odata/AdminCadastros/tipos-atividade', { data: { nome, icone, cor: '#0ea5e9', ordem: 60 } }))
  await api.dispose()
  return t.id
}

test.describe('Tipos de atividade', () => {
  test.use({ storageState: ESTADO_ADMIN })

  test('cria tipo com ícone e cor e ele aparece no formulário de atividade', async ({ page }) => {
    const nome = unico('Visita técnica')
    await page.goto('/admin/tipos-atividade')
    await expect(page.getByRole('row').filter({ hasText: 'Reunião' })).toBeVisible()

    await page.locator('button.adm-btn.primario', { hasText: 'Novo' }).click()
    const modal = page.getByRole('dialog', { name: 'Novo Tipo de atividade' })
    await modal.getByRole('textbox', { name: 'Nome', exact: true }).fill(nome)
    const visita = modal.getByRole('radiogroup', { name: 'Ícone' }).getByRole('radio', { name: 'Visita' })
    await visita.click()
    await expect(visita).toHaveAttribute('aria-checked', 'true')
    await modal.getByRole('textbox', { name: 'Cor', exact: true }).fill('#0ea5e9')
    await modal.getByRole('button', { name: 'Salvar' }).click()
    await expect(toast(page, 'Tipo de atividade criado.')).toBeVisible()
    await expect(page.getByRole('row').filter({ hasText: nome })).toBeVisible()

    const criado = (await tipos()).find((t) => t.nome === nome)
    expect(criado).toMatchObject({ icone: 'mdi-car-outline', cor: '#0ea5e9', padrao: false })

    // Nova atividade com o tipo criado (o cache das telas é recarregado depois de salvar no cadastro).
    const titulo = unico('Visitar a fábrica')
    await page.goto('/atividades?novo=1')
    const painel = page.getByRole('dialog', { name: 'Nova atividade' })
    await painel.getByLabel('Título *').fill(titulo)
    const chip = painel.getByRole('group', { name: 'Tipo' }).getByRole('button', { name: nome })
    await chip.click()
    await expect(chip).toHaveAttribute('aria-pressed', 'true')
    await painel.getByRole('button', { name: /^\W*Criar\W*$/ }).click()
    await expect(toast(page, 'Atividade criada.')).toBeVisible()

    const item = page.locator('li.item', { hasText: titulo })
    await expect(item.locator('.icone-tipo')).toHaveAttribute('title', nome)
    await expect(item.locator('.icone-tipo i')).toHaveClass(/mdi-car-outline/)

    const api = await apiComo(ADMIN)
    const r = await ok<{ value: { TipoAtividadeId: number }[] }>(await api.get(`/odata/Atividades?$filter=${encodeURIComponent(`Titulo eq '${titulo}'`)}`))
    await api.dispose()
    expect(r.value[0]?.TipoAtividadeId).toBe(criado!.id)
  })

  test('não exclui tipo em uso e mostra quantas atividades usam', async ({ page }) => {
    const nome = unico('Tipo usado')
    const id = await novoTipo(nome)
    const api = await apiComo(ADMIN)
    await ok(await api.post('/odata/Atividades', { data: { Titulo: unico('Usa o tipo'), TipoAtividadeId: id } }))
    await api.dispose()

    await page.goto('/admin/tipos-atividade')
    await page.getByRole('button', { name: `Excluir ${nome}` }).click()
    await page.getByRole('dialog', { name: 'Excluir Tipo de atividade' }).getByRole('button', { name: 'Excluir' }).click()
    await expect(toast(page, /1 atividade\(s\) deste tipo/)).toBeVisible()
    await expect(page.getByRole('row').filter({ hasText: nome })).toBeVisible()
  })

  test('filtro por tipo na lista de atividades', async ({ page }) => {
    const nome = unico('Tipo filtro')
    const id = await novoTipo(nome, 'mdi-flag-outline')
    const comTipo = unico('Com o tipo novo')
    const semTipo = unico('Sem o tipo novo')
    const api = await apiComo(ADMIN)
    await ok(await api.post('/odata/Atividades', { data: { Titulo: comTipo, TipoAtividadeId: id } }))
    await ok(await api.post('/odata/Atividades', { data: { Titulo: semTipo } }))
    await api.dispose()

    await page.goto('/atividades')
    await page.getByLabel('Filtrar por tipo').selectOption({ label: nome })
    await expect(page.locator('li.item', { hasText: comTipo })).toBeVisible()
    await expect(page.locator('li.item', { hasText: semTipo })).toHaveCount(0)
  })
})

test.describe('Tipos de atividade como vendedora', () => {
  test.use({ storageState: ESTADO_VENDEDOR })

  test('vê os tipos da empresa no formulário, sem acesso ao cadastro', async ({ page }) => {
    const nome = unico('Tipo para vendedora')
    await novoTipo(nome)

    await page.goto('/atividades?novo=1')
    const grupo = page.getByRole('dialog', { name: 'Nova atividade' }).getByRole('group', { name: 'Tipo' })
    await expect(grupo.getByRole('button', { name: nome })).toBeVisible()
    await expect(grupo.getByRole('button', { name: 'Tarefa' })).toHaveAttribute('aria-pressed', 'true')
  })
})
