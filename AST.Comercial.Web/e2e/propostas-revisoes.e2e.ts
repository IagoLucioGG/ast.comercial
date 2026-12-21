import { expect, test, type Page } from '@playwright/test'
import { ADMIN, ESTADO_ADMIN, apiComo, lerDados, ok, unico } from './apoio'

// Propostas P2: revisar (mesmo número, revisão seguinte), revisão antiga só para consulta, comparar e link antigo.

interface PropostaApi { Id: number; Prefixo: string; Numero: number; Revisao: number; UltimaRevisao: boolean }

const toast = (page: Page, texto: string) => page.getByRole('status').filter({ hasText: texto })

/** Proposta com um item, pela API (o teste é sobre as revisões, não sobre a criação). */
async function novaComItem(titulo: string) {
  const dados = lerDados()
  const api = await apiComo(ADMIN)
  const p = await ok<PropostaApi>(await api.post('/odata/Propostas', { data: { Titulo: titulo, ClienteId: dados.clienteId } }))
  const item = await ok<{ Id: number }>(await api.post('/odata/Propostas@Produtos', {
    data: { PropostaId: p.Id, ProdutoNome: 'Consultoria', Quantidade: 1, PrecoUnitario: 1000, Ordem: 0 },
  }))
  await ok(await api.post(`/odata/Propostas(${p.Id})/Recalcular`))
  await api.dispose()
  return { ...p, itemId: item.Id }
}

async function revisarPelaTela(page: Page, p: { Prefixo: string; Numero: number }, revisao: number) {
  await page.getByRole('button', { name: 'Revisar' }).click()
  await expect(toast(page, `Revisão criada: ${p.Prefixo}-${p.Numero}-${revisao}`)).toBeVisible()
  await expect(page.locator('.cabecalho .numero')).toHaveText(`${p.Prefixo}-${p.Numero}-${revisao}`)
  return Number(page.url().match(/\/propostas\/(\d+)/)![1])
}

test.describe('Propostas: revisões', () => {
  test.use({ storageState: ESTADO_ADMIN })

  test('revisar deixa a anterior só para consulta e a lista mostra só a atual', async ({ page }) => {
    const titulo = unico('Proposta revisada')
    const p = await novaComItem(titulo)
    await page.goto(`/propostas/${p.Id}`)
    await expect(page.locator('.cabecalho .numero')).toHaveText(`${p.Prefixo}-${p.Numero}-1`)
    const novaId = await revisarPelaTela(page, p, 2)
    expect(novaId).not.toBe(p.Id)
    await expect(page.getByLabel('Produto ou descrição').first()).toHaveValue('Consultoria')

    await page.getByRole('tab', { name: /Revisões/ }).click()
    const tabela = page.getByRole('table', { name: 'Revisões da proposta' })
    await expect(tabela.getByRole('row')).toHaveCount(3) // cabeçalho + 2 revisões
    await tabela.getByRole('row', { name: new RegExp(`${p.Prefixo}-${p.Numero}-1`) }).getByRole('link', { name: 'Abrir' }).click()

    await expect(page).toHaveURL(new RegExp(`/propostas/${p.Id}$`))
    const aviso = page.getByRole('note').filter({ hasText: 'revisão antiga' })
    await expect(aviso).toContainText(`${p.Prefixo}-${p.Numero}-2`)
    await expect(page.getByRole('button', { name: 'Revisar' })).toHaveCount(0)
    await expect(page.getByRole('button', { name: 'Compartilhar' })).toHaveCount(0)
    await page.getByRole('tab', { name: /Itens/ }).click()
    // Revisão antiga: itens como texto, sem campos de edição.
    await expect(page.getByLabel('Quantidade', { exact: true })).toHaveCount(0)
    await expect(page.locator('tr.leitura').first()).toBeVisible()
    await expect(page.getByRole('button', { name: 'Adicionar item' })).toHaveCount(0)
    await page.getByRole('tab', { name: /Resumo/ }).click()
    await expect(page.getByLabel('Forma de pagamento')).toBeDisabled()
    await expect(page.getByRole('button', { name: 'Salvar condições' })).toHaveCount(0)

    await aviso.getByRole('link', { name: 'Abrir a revisão atual' }).click()
    await expect(page).toHaveURL(new RegExp(`/propostas/${novaId}$`))

    // A lista de propostas mostra só a revisão que vale.
    await page.goto('/propostas')
    await page.getByPlaceholder('Buscar proposta...').fill(titulo)
    await expect(page.getByRole('row').filter({ hasText: titulo })).toHaveCount(1)
  })

  test('compara duas revisões', async ({ page }) => {
    const p = await novaComItem(unico('Proposta comparada'))
    await page.goto(`/propostas/${p.Id}`)
    const novaId = await revisarPelaTela(page, p, 2)

    const api = await apiComo(ADMIN)
    // Rota de filhos fora do OData: devolve a lista (ou { value }) em camelCase.
    const corpo = await ok<any>(await api.get(`/odata/Propostas@Produtos?$filter=PropostaId eq ${novaId}`))
    const item = (Array.isArray(corpo) ? corpo : corpo.value ?? corpo.Value)[0]
    await ok(await api.patch(`/odata/Propostas@Produtos(${item.id ?? item.Id})`, { data: { Quantidade: 3 } }))
    await ok(await api.post('/odata/Propostas@Produtos', { data: { PropostaId: novaId, ProdutoNome: 'Treinamento', Quantidade: 1, PrecoUnitario: 200, Ordem: 1 } }))
    await ok(await api.patch(`/odata/Propostas(${novaId})`, { data: { FormaPagamento: 'Pix' } }))
    await api.dispose()

    await page.reload()
    await page.getByRole('tab', { name: /Revisões/ }).click()
    await expect(page.getByLabel('Revisão de origem')).toHaveValue(String(p.Id))
    await expect(page.getByRole('row').filter({ hasText: 'Você está aqui' })).toContainText(`-2`)
    // A comparação com a revisão anterior já aparece ao abrir a aba.
    const r = page.getByRole('region', { name: /Diferenças/ })
    await expect(r.getByRole('table', { name: 'Condições alteradas' })).toContainText('Forma de pagamento')
    await expect(r.getByRole('table', { name: 'Condições alteradas' })).toContainText('Pix')
    const itensAlterados = r.getByRole('list', { name: 'Itens alterados' })
    await expect(itensAlterados).toContainText('Quantidade: 1 → 3')
    await expect(itensAlterados.getByRole('listitem').filter({ hasText: 'Treinamento' })).toContainText('Incluído')
  })

  test('link da revisão antiga avisa e não aceita resposta', async ({ page, browser }) => {
    const p = await novaComItem(unico('Proposta com link antigo'))
    const api = await apiComo(ADMIN)
    const { chave } = await ok<{ chave: string }>(await api.post(`/odata/Propostas(${p.Id})/Compartilhar`))
    await api.dispose()
    await page.goto(`/propostas/${p.Id}`)
    await revisarPelaTela(page, p, 2)

    const anonimo = await browser.newContext()
    const publica = await anonimo.newPage()
    await publica.goto(`/p/${chave}`)
    await expect(publica.getByRole('note')).toContainText(`substituída por uma revisão mais nova (${p.Prefixo}-${p.Numero}-2)`)
    await expect(publica.getByRole('button', { name: 'Aceitar proposta' })).toHaveCount(0)
    await anonimo.close()
  })
})
