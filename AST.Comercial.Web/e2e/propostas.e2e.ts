import { expect, test, type Page } from '@playwright/test'
import { ADMIN, ESTADO_ADMIN, apiComo, assinar, itemMais, lerDados, ok, unico } from './apoio'

interface PropostaApi { Id: number; Valor: number | null; StatusAprovacao: string | null; StatusResposta: string; RespondidaPorNome: string | null; MotivoRecusa: string | null }

async function proposta(id: number) {
  const api = await apiComo(ADMIN)
  const p = await ok<PropostaApi>(await api.get(`/odata/Propostas(${id})`))
  await api.dispose()
  return p
}

/** Cria pela tela e devolve o id (fica na página de detalhe). */
async function criarPelaTela(page: Page, titulo: string) {
  const dados = lerDados()
  await page.goto('/propostas?novo=1')
  const modal = page.getByRole('dialog', { name: 'Nova proposta' })
  await modal.getByLabel('Título *').fill(titulo)
  await modal.getByLabel('Buscar cliente').fill(dados.clienteNome.slice(0, 8))
  await modal.getByRole('option', { name: dados.clienteNome }).click()
  await modal.getByRole('button', { name: 'Criar e abrir' }).click()
  await expect(page).toHaveURL(/\/propostas\/\d+/)
  await expect(page.getByRole('heading', { level: 1, name: titulo })).toBeVisible()
  return Number(page.url().match(/\/propostas\/(\d+)/)![1])
}

/** Preenche a linha i do item (o PATCH sai no change; o Recalcular vem depois, com espera). */
async function preencherItem(page: Page, i: number, descricao: string, qtd: string, preco: string, desconto = '0') {
  const descricaoInput = page.getByLabel('Produto ou descrição').nth(i)
  await descricaoInput.fill(descricao)
  await descricaoInput.press('Tab')
  // O preço tem máscara de moeda: os dígitos entram pelos centavos (1500 → "150000" → 1.500,00).
  const centavos = String(Math.round(Number(preco) * 100))
  for (const [rotulo, valor] of [['Quantidade', qtd], ['Preço unitário', centavos], ['Desconto em porcentagem', desconto]] as const) {
    const campo = page.getByLabel(rotulo, { exact: true }).nth(i)
    await campo.fill(valor)
    await campo.press('Tab')
  }
}

async function compartilhar(page: Page) {
  await (await itemMais(page, 'Compartilhar')).click()
  await expect(page.getByRole('status').filter({ hasText: 'Link gerado.' })).toBeVisible()
  const link = await page.getByLabel('Link público da proposta').inputValue()
  expect(link).toMatch(/\/p\/[\w-]+$/)
  return new URL(link).pathname
}

test.describe('Propostas', () => {
  test.use({ storageState: ESTADO_ADMIN })

  test('itens, totais e condições batem com o servidor', async ({ page }) => {
    const id = await criarPelaTela(page, unico('Proposta de implantação'))

    await page.getByRole('button', { name: 'Adicionar item' }).click()
    await preencherItem(page, 0, 'Licença anual', '2', '100', '10')
    await page.getByRole('button', { name: 'Adicionar item' }).click()
    await preencherItem(page, 1, 'Treinamento', '1', '99.99')
    await expect.poll(async () => (await proposta(id)).Valor, { timeout: 20_000 }).toBe(279.99)

    await page.getByRole('tab', { name: /Resumo/ }).click()
    await page.getByLabel(/Desconto geral/).fill('30')
    await page.getByLabel(/^Frete/).fill('50')
    await page.getByRole('button', { name: 'Salvar condições' }).click()
    await expect(page.getByRole('status').filter({ hasText: 'Condições salvas.' })).toBeVisible()
    await expect.poll(async () => (await proposta(id)).Valor, { timeout: 20_000 }).toBe(299.99)
  })

  test('modal exige título e cliente', async ({ page }) => {
    await page.goto('/propostas?novo=1')
    const modal = page.getByRole('dialog', { name: 'Nova proposta' })
    await modal.getByRole('button', { name: 'Criar e abrir' }).click()
    await expect(modal.getByRole('alert')).toHaveText(/Informe o título|Selecione o cliente/)
    await expect(modal).toBeVisible()
  })

  test('rejeitada na aprovação não pode ser compartilhada', async ({ page }) => {
    const id = await criarPelaTela(page, unico('Proposta rejeitada'))
    // Sem fluxo de aprovação, aprovar e rejeitar ficam no menu Mais.
    await expect(page.getByRole('region', { name: 'Aprovação da proposta' })).toHaveCount(0)
    await (await itemMais(page, 'Rejeitar')).click()
    const decisao = page.getByRole('dialog', { name: 'Rejeitar' })
    await decisao.getByPlaceholder('Explique o motivo da rejeição').fill('Margem abaixo do mínimo')
    await decisao.getByRole('button', { name: /Rejeitar/ }).click()
    await expect(page.getByRole('status').filter({ hasText: 'Proposta rejeitada.' })).toBeVisible()

    expect((await proposta(id)).StatusAprovacao).toBe('Rejeitada')
    await expect(await itemMais(page, 'Compartilhar')).toBeDisabled()
  })

  test('cliente aceita pelo link público, sem login', async ({ page, browser }) => {
    test.slow() // dois navegadores (equipe e cliente) no mesmo teste
    const id = await criarPelaTela(page, unico('Proposta para aceite'))
    await page.getByRole('button', { name: 'Adicionar item' }).click()
    await preencherItem(page, 0, 'Consultoria', '1', '1500')
    await expect.poll(async () => (await proposta(id)).Valor, { timeout: 20_000 }).toBe(1500)
    await (await itemMais(page, 'Aprovar')).click()
    await expect(page.getByRole('status').filter({ hasText: 'Proposta aprovada.' })).toBeVisible()
    const caminho = await compartilhar(page)

    const anonimo = await browser.newContext() // sem sessão
    const publica = await anonimo.newPage()
    await publica.goto(caminho)
    await expect(publica.getByRole('heading', { level: 1 })).toContainText('Proposta para aceite')
    await expect(publica.getByText('Aguardando sua resposta')).toBeVisible()
    // Com documento (gerado pelo modelo padrão ao compartilhar), os itens ficam recolhidos em "Ver itens".
    const verItens = publica.getByText(/^Ver itens/)
    if (await verItens.count()) await verItens.click()
    await expect(publica.getByRole('table').first()).toContainText('Consultoria')
    await expect(publica.getByRole('table').first()).toContainText('1.500,00')

    await publica.getByRole('button', { name: 'Aceitar proposta' }).click()
    // Nome vazio: o navegador barra o envio (campo obrigatório) e nada é gravado.
    await publica.getByRole('button', { name: 'Confirmar aceite' }).click()
    await expect(publica.getByLabel('Seu nome *')).toHaveJSProperty('validity.valueMissing', true)
    expect((await proposta(id)).StatusResposta).toBe('Aguardando')
    await publica.getByLabel('Seu nome *').fill('Fulano Comprador')
    await publica.getByLabel('Seu e-mail (opcional)').fill('fulano@cliente.teste')
    // Sem assinatura o aceite não sai; com ela, sai.
    await publica.getByRole('button', { name: 'Confirmar aceite' }).click()
    await expect(publica.getByRole('alert')).toHaveText('Desenhe sua assinatura para aceitar.')
    await assinar(publica)
    await publica.getByRole('button', { name: 'Confirmar aceite' }).click()
    await expect(publica.getByRole('status').filter({ hasText: 'Proposta aceita. Obrigado!' })).toBeVisible()
    await expect(publica.getByRole('button', { name: 'Aceitar proposta' })).toHaveCount(0)
    await anonimo.close()

    const p = await proposta(id)
    expect(p.StatusResposta).toBe('Aceita')
    expect(p.RespondidaPorNome).toBe('Fulano Comprador')

    await page.reload()
    await expect(page.getByRole('region', { name: 'Resposta do cliente' })).toContainText('Aceita pelo cliente')
    await expect(page.getByRole('img', { name: 'Assinatura de Fulano Comprador' })).toBeVisible()
  })

  test('cliente recusa pelo link com motivo', async ({ page, browser }) => {
    test.slow() // dois navegadores (equipe e cliente) no mesmo teste
    const id = await criarPelaTela(page, unico('Proposta para recusa'))
    const caminho = await compartilhar(page)

    const anonimo = await browser.newContext()
    const publica = await anonimo.newPage()
    await publica.goto(caminho)
    await publica.getByRole('button', { name: 'Recusar' }).click()
    await publica.getByLabel('Motivo (opcional)').fill('Fechamos com outro fornecedor')
    await publica.getByRole('button', { name: 'Confirmar recusa' }).click()
    await expect(publica.getByRole('status').filter({ hasText: 'Você recusou a proposta' })).toBeVisible()
    await anonimo.close()

    const p = await proposta(id)
    expect(p.StatusResposta).toBe('Recusada')
    expect(p.MotivoRecusa).toBe('Fechamos com outro fornecedor')
  })

  test('link inexistente mostra aviso', async ({ browser }) => {
    const anonimo = await browser.newContext()
    const publica = await anonimo.newPage()
    await publica.goto('/p/chave-que-nao-existe-0000000000000000000000')
    await expect(publica.getByRole('heading', { name: 'Proposta não encontrada' })).toBeVisible()
    await anonimo.close()
  })
})
