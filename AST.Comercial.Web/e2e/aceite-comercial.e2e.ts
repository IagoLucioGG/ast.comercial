// Aceite do cliente, área comercial: metas, radar do dia (Resumo) e registro de interação no histórico.
// Roteiro e IDs dos cenários em docs/aceite/01-comercial.md (COM-MET-01, COM-BRI-02, COM-CLI-04).
import { expect, test, type Page } from '@playwright/test'
import { ADMIN, ESTADO_ADMIN, apiComo, lerDados, ok, unico } from './apoio'

const toast = (page: Page, texto: string) => page.getByRole('status').filter({ hasText: texto })

test.describe('Aceite comercial', () => {
  test.use({ storageState: ESTADO_ADMIN })

  test('COM-MET-01: cria uma meta de negócios criados para a empresa, vê o progresso e exclui', async ({ page }) => {
    const nome = unico('Meta aceite')
    await page.goto('/metas?escopo=empresa')
    await page.getByRole('button', { name: 'Nova meta' }).click()
    const painel = page.getByRole('dialog', { name: 'Nova meta' })
    await expect(painel).toBeVisible()
    await painel.getByLabel('Nome', { exact: true }).fill(nome)
    await painel.getByLabel('Métrica').selectOption({ label: 'Negócios criados' })
    await painel.getByLabel('Alvo').fill('3')
    await painel.getByLabel('Empresa inteira').check()
    await painel.getByRole('button', { name: 'Salvar' }).click()
    await expect(toast(page, 'Meta criada.')).toBeVisible()
    await expect(painel).toBeHidden()

    // O cartão mostra o nome, o alvo e a barra de progresso.
    const cartao = page.locator('article.card').filter({ has: page.getByRole('heading', { name: nome }) })
    await expect(cartao).toBeVisible()
    await expect(cartao).toContainText('de 3')
    await expect(cartao.getByRole('progressbar', { name: `Progresso de ${nome}` })).toBeVisible()
    const api = await apiComo(ADMIN)
    const gravada = await ok<{ value: { Alvo: number }[] }>(
      await api.get(`/odata/Metas?$filter=${encodeURIComponent(`Nome eq '${nome}'`)}`))
    await api.dispose()
    expect(gravada.value).toHaveLength(1)
    expect(gravada.value[0]!.Alvo).toBe(3)

    // Limpeza pela própria tela (cobre também a exclusão).
    await cartao.getByRole('button', { name: `Excluir ${nome}` }).click()
    const confirmacao = page.getByRole('dialog', { name: 'Excluir meta' })
    await confirmacao.getByRole('button', { name: 'Excluir', exact: true }).click()
    await expect(toast(page, 'Meta excluída.')).toBeVisible()
    await expect(page.getByRole('heading', { name: nome })).toHaveCount(0)
  })

  test('COM-BRI-02: o radar do Resumo mostra a atividade atrasada e conclui sem sair da tela', async ({ page }) => {
    const titulo = unico('Ligar atrasado')
    const api = await apiComo(ADMIN)
    // Vencimento em 1990: fica sempre entre as mais antigas, que são as que o radar mostra primeiro.
    const criada = await ok<{ Id: number }>(await api.post('/odata/Atividades', { data: { Titulo: titulo, DataVencimento: '1990-01-01T12:00:00Z' } }))

    await page.goto('/')
    const radar = page.getByRole('list', { name: 'Radar do dia' })
    await expect(radar).toBeVisible()
    const item = radar.getByRole('listitem').filter({ hasText: titulo })
    await expect(item).toBeVisible()
    await expect(item).toContainText('Venceu em 01/01')

    await item.getByRole('button', { name: `Concluir ${titulo}` }).click()
    await expect(toast(page, 'Atividade concluída.')).toBeVisible()
    await expect(radar.getByRole('listitem').filter({ hasText: titulo })).toHaveCount(0)

    const depois = await ok<{ Concluida: boolean }>(await api.get(`/odata/Atividades(${criada.Id})`))
    await api.dispose()
    expect(depois.Concluida).toBe(true)
  })

  test('COM-CLI-04: registra uma interação no histórico do cliente e exclui', async ({ page }) => {
    const dados = lerDados()
    const texto = unico('Conversa por telefone')
    await page.goto(`/clientes/${dados.clienteId}`)
    await page.getByRole('tab', { name: 'Histórico' }).click()
    await page.getByRole('button', { name: 'Registrar interação' }).click()
    const formulario = page.locator('form.tl-form')
    await expect(formulario).toBeVisible()

    // Texto vazio é recusado na própria tela.
    await formulario.getByRole('button', { name: 'Salvar' }).click()
    await expect(formulario.getByRole('alert')).toContainText('Escreva o texto da interação.')

    await formulario.getByPlaceholder('O que aconteceu?').fill(texto)
    await formulario.getByRole('button', { name: 'Salvar' }).click()
    await expect(toast(page, 'Interação registrada.')).toBeVisible()
    const item = page.locator('li.tl-item').filter({ hasText: texto })
    await expect(item).toBeVisible()

    page.once('dialog', (d) => void d.accept())
    await item.getByRole('button', { name: 'Excluir interação' }).click()
    await expect(toast(page, 'Interação excluída.')).toBeVisible()
    await expect(page.locator('li.tl-item').filter({ hasText: texto })).toHaveCount(0)
  })
})
