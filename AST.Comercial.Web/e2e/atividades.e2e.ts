import { expect, test, type Page } from '@playwright/test'
import { ADMIN, ESTADO_ADMIN, ESTADO_VENDEDOR, apiComo, lerDados, ok, unico } from './apoio'

const amanha = () => {
  const d = new Date()
  d.setDate(d.getDate() + 1)
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`
}

async function atividadePorTitulo(titulo: string) {
  const api = await apiComo(ADMIN)
  const r = await ok<{ value: { Id: number; TipoAtividadeId: number | null; Concluida: boolean; Descricao: string | null; ClienteId: number | null; DataVencimento: string | null }[] }>(
    await api.get(`/odata/Atividades?$filter=${encodeURIComponent(`Titulo eq '${titulo}'`)}`))
  await api.dispose()
  return r.value[0]
}

/** Id do tipo de atividade da empresa pelo nome (os tipos são cadastro da empresa). */
async function tipoPorNome(nome: string) {
  const api = await apiComo(ADMIN)
  const tipos = await ok<{ Id?: number; id?: number; Nome?: string; nome?: string }[] | { value: { Id: number; Nome: string }[] }>(await api.get('/odata/Atividades@Tipos'))
  await api.dispose()
  const lista = (Array.isArray(tipos) ? tipos : tipos.value) as { Id?: number; id?: number; Nome?: string; nome?: string }[]
  const t = lista.find((x) => (x.Nome ?? x.nome) === nome)
  return t?.Id ?? t?.id
}

async function criarPelaTela(page: Page, titulo: string, opcoes: { tipo?: string; data?: string; cliente?: string } = {}) {
  await page.goto('/atividades?novo=1')
  const painel = page.getByRole('dialog', { name: 'Nova atividade' })
  await painel.getByLabel('Título *').fill(titulo)
  if (opcoes.tipo) {
    const tipo = painel.getByRole('group', { name: 'Tipo' }).getByRole('button', { name: new RegExp(`${opcoes.tipo}$`) })
    await tipo.click()
    await expect(tipo).toHaveAttribute('aria-pressed', 'true')
  }
  if (opcoes.data) await painel.getByLabel('Vencimento').fill(opcoes.data)
  if (opcoes.cliente) {
    await painel.getByLabel('Vínculo').selectOption({ label: 'Cliente' })
    await painel.getByPlaceholder('Buscar cliente…').fill(opcoes.cliente.slice(0, 10))
    await painel.locator('button.vinc-item', { hasText: opcoes.cliente }).first().click()
  }
  await painel.getByRole('button', { name: /^\W*Criar\W*$/ }).click()
  await expect(page.getByRole('status').filter({ hasText: 'Atividade criada.' })).toBeVisible()
  await expect(painel).toBeHidden()
}

test.describe('Atividades', () => {
  test.use({ storageState: ESTADO_ADMIN })

  test('cria reunião com cliente e vencimento', async ({ page }) => {
    const dados = lerDados()
    const titulo = unico('Reunião de alinhamento')
    await criarPelaTela(page, titulo, { tipo: 'Reunião', data: amanha(), cliente: dados.clienteNome })

    await expect(page.locator('li.item', { hasText: titulo })).toBeVisible()
    const a = await atividadePorTitulo(titulo)
    expect(a?.TipoAtividadeId).toBe(await tipoPorNome('Reunião'))
    expect(a?.ClienteId).toBe(dados.clienteId)
    expect(a?.DataVencimento).toBeTruthy()
  })

  test('título vazio não salva', async ({ page }) => {
    await page.goto('/atividades?novo=1')
    const painel = page.getByRole('dialog', { name: 'Nova atividade' })
    await painel.getByRole('button', { name: /^\W*Criar\W*$/ }).click()
    await expect(painel.getByText('Informe um título.')).toBeVisible()
  })

  test('conclui pela lista e aparece nas concluídas', async ({ page }) => {
    const titulo = unico('Enviar catálogo')
    await criarPelaTela(page, titulo, { data: amanha() })

    await page.getByRole('button', { name: `Concluir ${titulo}` }).click()
    await expect(page.getByRole('status').filter({ hasText: 'Atividade concluída.' })).toBeVisible()
    await page.getByRole('button', { name: /Concluídas/ }).click()
    await expect(page.locator('li.item', { hasText: titulo }).getByRole('button', { name: 'Concluída' })).toBeDisabled()
    expect((await atividadePorTitulo(titulo))?.Concluida).toBe(true)
  })

  test('reagenda pela linha e conclui várias selecionadas', async ({ page }) => {
    const atrasada = unico('Retornar proposta')
    const outra = unico('Confirmar visita')
    const ontem = new Date(); ontem.setDate(ontem.getDate() - 1); ontem.setHours(14, 30, 0, 0)
    const api = await apiComo(ADMIN)
    await ok(await api.post('/odata/Atividades', { data: { Titulo: atrasada, DataVencimento: ontem.toISOString() } }))
    await ok(await api.post('/odata/Atividades', { data: { Titulo: outra, DataVencimento: ontem.toISOString() } }))
    await api.dispose()

    await page.goto('/atividades')
    await expect(page.locator('li.item').first()).toBeVisible()
    // Com mais de 5 atrasadas, a lista mostra só as primeiras até pedir todas.
    const verTodas = page.getByRole('button', { name: /Ver todas as \d+ atrasadas/ })
    if (await verTodas.count()) await verTodas.click()
    await page.getByRole('button', { name: `Reagendar ${atrasada}` }).click()
    await page.getByRole('menu', { name: `Reagendar ${atrasada}` }).getByRole('menuitem', { name: /^Amanhã/ }).click()
    await expect(page.getByRole('status').filter({ hasText: 'Atividade reagendada para' })).toBeVisible()
    const nova = new Date((await atividadePorTitulo(atrasada))!.DataVencimento!)
    const esperado = new Date(); esperado.setDate(esperado.getDate() + 1)
    expect([nova.getDate(), nova.getHours(), nova.getMinutes()]).toEqual([esperado.getDate(), 14, 30])

    await page.getByRole('button', { name: /Selecionar/ }).click()
    await page.getByLabel(`Selecionar ${atrasada}`).check()
    await page.getByLabel(`Selecionar ${outra}`).check()
    const lote = page.getByRole('region', { name: 'Ações nas selecionadas' })
    await expect(lote).toContainText('2 selecionadas')
    await lote.getByRole('button', { name: /Concluir/ }).click()
    await expect(page.getByRole('status').filter({ hasText: '2 atividades concluídas.' })).toBeVisible()
    expect((await atividadePorTitulo(outra))?.Concluida).toBe(true)
  })

  test('edita e exclui', async ({ page }) => {
    const titulo = unico('Ligar depois')
    await criarPelaTela(page, titulo)

    await page.locator('li.item', { hasText: titulo }).locator('.item-corpo').click()
    const painel = page.getByRole('dialog', { name: 'Editar atividade' })
    await painel.getByLabel('Descrição').fill('Retornar sobre o orçamento')
    await painel.getByRole('button', { name: /Salvar/ }).click()
    await expect(page.getByRole('status').filter({ hasText: 'Atividade atualizada.' })).toBeVisible()
    await expect(painel).toBeHidden()
    await expect.poll(async () => (await atividadePorTitulo(titulo))?.Descricao).toBe('Retornar sobre o orçamento')

    // Reabrir mostra a descrição salva.
    await page.locator('li.item', { hasText: titulo }).locator('.item-corpo').click()
    await expect(painel.getByLabel('Descrição')).toHaveValue('Retornar sobre o orçamento')
    await painel.getByRole('button', { name: /Excluir/ }).click()
    await page.getByRole('dialog', { name: 'Excluir atividade' }).getByRole('button', { name: /Excluir/ }).click()
    await expect(page.getByRole('status').filter({ hasText: 'Atividade excluída.' })).toBeVisible()
    await expect(page.locator('li.item', { hasText: titulo })).toHaveCount(0)
    expect(await atividadePorTitulo(titulo)).toBeUndefined()
  })

  test('calendário mostra a atividade no dia', async ({ page }) => {
    const titulo = unico('No calendário')
    await criarPelaTela(page, titulo, { data: amanha() })
    await page.getByRole('tab', { name: 'Calendário' }).click()
    await page.getByRole('button', { name: /^\W*Semana\W*$/ }).click()
    const d = new Date(); d.setDate(d.getDate() + 1)
    if (d.getDay() === 0) await page.getByRole('button', { name: 'Próximo período' }).click() // amanhã cai na semana seguinte
    await expect(page.locator(`[title$="${titulo}"]`)).toBeVisible()
  })
})

test.describe('Atividades como vendedora', () => {
  test.use({ storageState: ESTADO_VENDEDOR })

  test('não vê a atividade do admin', async ({ page }) => {
    const titulo = unico('Atividade do admin')
    const api = await apiComo(ADMIN)
    await ok(await api.post('/odata/Atividades', { data: { Titulo: titulo } }))
    await api.dispose()

    const minha = unico('Atividade da vendedora')
    await criarPelaTela(page, minha)
    await expect(page.locator('li.item', { hasText: minha })).toBeVisible()
    await expect(page.locator('li.item', { hasText: titulo })).toHaveCount(0)
  })
})
