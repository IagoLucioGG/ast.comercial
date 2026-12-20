import { expect, test, type Page } from '@playwright/test'
import { ADMIN, ESTADO_ADMIN, ESTADO_VENDEDOR, apiComo, ok, unico } from './apoio'

const toast = (page: Page, texto: string) => page.getByRole('status').filter({ hasText: texto })

async function api<T>(caminho: string): Promise<T> {
  const c = await apiComo(ADMIN)
  const r = await ok<T>(await c.get(caminho))
  await c.dispose()
  return r
}

async function produtoPorNome(nome: string) {
  const r = await api<{ value: { Id: number; Preco: number; PrecoCusto: number | null; Unidade: string | null; Categoria: string; Codigo: string | null }[] }>(
    `/odata/Produtos?$filter=${encodeURIComponent(`Nome eq '${nome}'`)}`)
  return r.value[0]
}

/** Cria pelo modal e fica no detalhe do produto. */
/** preco são os dígitos digitados no campo de moeda (entram pelos centavos): '125050' = 1.250,50. */
async function criarPelaTela(page: Page, nome: string, preco: string, codigo?: string) {
  await page.goto('/produtos?novo=1')
  const modal = page.getByRole('dialog', { name: 'Novo produto' })
  await modal.getByLabel('Nome *').fill(nome)
  if (codigo) await modal.getByLabel('Código', { exact: true }).fill(codigo)
  await modal.getByLabel('Preço base').fill(preco)
  await modal.getByRole('button', { name: /Criar e abrir/ }).click()
  await expect(toast(page, 'Produto criado.')).toBeVisible()
  await expect(page).toHaveURL(/\/produtos\/\d+$/)
  await expect(page.getByRole('heading', { level: 1, name: nome })).toBeVisible()
  return Number(page.url().match(/\/produtos\/(\d+)/)![1])
}

/** Lista de preço criada direto na API (os testes de tela da lista estão abaixo). */
async function novaListaPelaApi(nome: string) {
  const c = await apiComo(ADMIN)
  const l = await ok<{ Id: number }>(await c.post('/odata/ListasPreco', { data: { Nome: nome } }))
  await c.dispose()
  return l.Id
}

test.describe('Produtos', () => {
  test.use({ storageState: ESTADO_ADMIN })

  test('cria pelo modal com nome, código e preço', async ({ page }) => {
    const nome = unico('Licença Pro')
    await criarPelaTela(page, nome, '125050', unico('LIC'))
    expect((await produtoPorNome(nome))?.Preco).toBe(1250.5)
  })

  test('modal exige nome', async ({ page }) => {
    await page.goto('/produtos?novo=1')
    const modal = page.getByRole('dialog', { name: 'Novo produto' })
    await modal.getByRole('button', { name: /Criar e abrir/ }).click()
    await expect(modal.getByRole('alert')).toHaveText('Informe o nome do produto.')
  })

  test('edita os dados no detalhe', async ({ page }) => {
    const nome = unico('Consultoria')
    await criarPelaTela(page, nome, '30000')

    const dados = page.getByRole('region', { name: 'Dados' })
    await dados.getByLabel('Unidade', { exact: true }).selectOption('h')
    // O <label> envolve o <select>: o texto das opções entra no nome, então o seletor vai pelo rótulo.
    await dados.locator('label', { has: page.getByText('Categoria', { exact: true }) }).locator('select').selectOption('Servico')
    await dados.getByLabel('Preço de custo', { exact: true }).fill('12000') // centavos: 120,00
    await dados.getByRole('button', { name: /Salvar/ }).click()
    await expect(toast(page, 'Produto salvo.')).toBeVisible()

    await expect.poll(async () => produtoPorNome(nome)).toMatchObject({ Unidade: 'h', Categoria: 'Servico', PrecoCusto: 120 })
  })

  test('preço por lista na aba Preços do produto', async ({ page }) => {
    const lista = unico('Lista atacado')
    const listaId = await novaListaPelaApi(lista)
    const nome = unico('Cabo HDMI')
    const id = await criarPelaTela(page, nome, '5000')

    await page.getByRole('tab', { name: /Preços/ }).click()
    const precos = page.getByRole('region', { name: 'Preços' })
    await precos.getByLabel(`Preço em ${lista}`, { exact: true }).fill('42.9')
    await precos.getByRole('button', { name: `Salvar preço em ${lista}` }).click()
    await expect(toast(page, 'Preço atualizado.')).toBeVisible()

    const itens = await api<{ value: { Preco: number }[] }>(`/odata/ItensListaPreco?$filter=ListaPrecoId eq ${listaId} and ProdutoId eq ${id}`)
    expect(itens.value[0]?.Preco).toBe(42.9)
  })

  test('lista de preço: cria, adiciona produto e ajusta o preço', async ({ page }) => {
    const produto = unico('Mouse sem fio')
    const c = await apiComo(ADMIN)
    await ok(await c.post('/odata/Produtos', { data: { Nome: produto, Preco: 80 } }))
    await c.dispose()
    const lista = unico('Lista varejo')

    await page.goto('/produtos?aba=listas')
    await page.getByRole('button', { name: /Nova lista/ }).click()
    await page.getByLabel('Nome *').fill(lista)
    await page.getByRole('button', { name: /Salvar lista/ }).click()
    await expect(toast(page, 'Lista criada.')).toBeVisible()
    await expect(page.getByRole('complementary', { name: 'Listas de preço' }).getByRole('button', { name: new RegExp(lista) })).toBeVisible()

    await page.getByLabel('Buscar produto para adicionar').fill(produto.slice(0, 12))
    await page.getByRole('option').filter({ hasText: produto }).getByRole('button').click()
    await page.getByLabel('Preço do produto na lista').fill('75')
    await page.getByRole('button', { name: /^\W*Adicionar$/ }).click()
    await expect(toast(page, 'Produto adicionado à lista.')).toBeVisible()

    const preco = page.getByLabel(`Preço de ${produto}`, { exact: true })
    await preco.fill('72.5')
    await preco.press('Enter')
    await expect(toast(page, 'Preço atualizado.')).toBeVisible()

    const listas = await api<{ value: { Id: number }[] }>(`/odata/ListasPreco?$filter=${encodeURIComponent(`Nome eq '${lista}'`)}`)
    const itens = await api<{ value: { Preco: number }[] }>(`/odata/ItensListaPreco?$filter=ListaPrecoId eq ${listas.value[0]!.Id}`)
    expect(itens.value.map((i) => i.Preco)).toEqual([72.5])
  })

  test('produto inexistente mostra aviso', async ({ page }) => {
    await page.goto('/produtos/999999')
    await expect(page.getByRole('alert')).toContainText('Produto não encontrado')
  })
})

test.describe('Produtos como vendedora', () => {
  test.use({ storageState: ESTADO_VENDEDOR })

  test('consulta sem os botões de alterar', async ({ page }) => {
    const nome = unico('Produto só leitura')
    const c = await apiComo(ADMIN)
    const p = await ok<{ Id: number }>(await c.post('/odata/Produtos', { data: { Nome: nome, Preco: 10 } }))
    await c.dispose()

    await page.goto('/produtos')
    await expect(page.getByPlaceholder('Buscar produto...')).toBeVisible()
    await expect(page.locator('button.btn-novo')).toHaveCount(0)

    await page.goto(`/produtos/${p.Id}`)
    const dados = page.getByRole('region', { name: 'Dados' })
    await expect(dados.getByText('Seu perfil só pode consultar os produtos.')).toBeVisible()
    await expect(dados.getByLabel('Nome *')).toBeDisabled()
    await expect(dados.getByRole('button', { name: /Salvar/ })).toHaveCount(0)

    await page.goto('/produtos?aba=listas')
    await expect(page.getByRole('complementary', { name: 'Listas de preço' })).toBeVisible()
    await expect(page.getByRole('button', { name: /Nova lista/ })).toHaveCount(0)
  })
})
