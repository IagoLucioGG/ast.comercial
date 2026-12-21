import { expect, test, type Page } from '@playwright/test'
import { ADMIN, ESTADO_ADMIN, ESTADO_VENDEDOR, apiComo, ok, unico } from './apoio'

async function criarClientePelaTela(page: Page, nome: string, email?: string) {
  await page.goto('/clientes?novo=1')
  const modal = page.getByRole('dialog', { name: /Novo Cliente/i })
  await expect(modal.getByLabel('Nome', { exact: true })).toBeVisible()
  await modal.getByLabel('Nome', { exact: true }).fill(nome)
  if (email) await modal.getByLabel('E-mail', { exact: true }).fill(email)
  await modal.getByRole('button', { name: 'Criar', exact: true }).click()
  return modal
}

async function clientePorNome(nome: string) {
  const api = await apiComo(ADMIN)
  const r = await ok<{ value: { Id: number; Nome: string; Email: string | null; Telefone: string | null }[] }>(
    await api.get(`/odata/Clientes?$filter=${encodeURIComponent(`Nome eq '${nome.replace(/'/g, "''")}'`)}`))
  await api.dispose()
  return r.value
}

test.describe('Clientes', () => {
  test.use({ storageState: ESTADO_ADMIN })

  test('cria pelo formulário, acha na busca e abre o detalhe', async ({ page }) => {
    const nome = unico('Padaria Pão Quente')
    const modal = await criarClientePelaTela(page, nome, 'contato@padaria.teste')
    await expect(modal).toBeHidden()

    const busca = page.getByPlaceholder('Buscar por nome ou email...')
    await busca.fill(nome)
    await busca.press('Enter')
    const linha = page.getByRole('row').filter({ hasText: nome })
    await expect(linha).toHaveCount(1)

    await linha.getByText(nome).click()
    await expect(page).toHaveURL(/\/clientes\/\d+$/)
    await expect(page.getByRole('heading', { level: 1, name: nome })).toBeVisible()
    for (const aba of ['Dados', 'Contatos', 'Negócios', 'Propostas', 'Atividades', 'Histórico'])
      await expect(page.getByRole('tab', { name: aba })).toBeVisible()
  })

  test('nome repetido pede confirmação antes de salvar', async ({ page }) => {
    const nome = unico('Mercado Repetido')
    await expect(await criarClientePelaTela(page, nome)).toBeHidden()

    // Primeira vez: recusa a confirmação, o formulário fica aberto com o aviso.
    page.once('dialog', (d) => d.dismiss())
    const modal = await criarClientePelaTela(page, nome)
    await expect(modal.getByRole('alert')).toContainText('Já existe')
    expect(await clientePorNome(nome)).toHaveLength(1)

    // Segunda vez: confirma e grava o repetido.
    page.once('dialog', (d) => d.accept())
    await modal.getByRole('button', { name: 'Criar', exact: true }).click()
    await expect(modal).toBeHidden()
    await expect.poll(async () => (await clientePorNome(nome)).length).toBe(2)
  })

  test('edita os dados no detalhe', async ({ page }) => {
    const nome = unico('Distribuidora')
    await expect(await criarClientePelaTela(page, nome)).toBeHidden()
    const [cliente] = await clientePorNome(nome)

    await page.goto(`/clientes/${cliente!.Id}`)
    // Escopo na aba Dados: os colaboradores, no cabeçalho, também têm um "Editar".
    const dados = page.getByRole('region', { name: 'Dados' })
    await dados.getByRole('button', { name: /Editar/ }).click()
    await dados.getByLabel('Telefone', { exact: true }).fill('(81) 3333-4444')
    await dados.getByRole('button', { name: /Salvar/ }).click()
    await expect(page.getByRole('status').filter({ hasText: 'Dados salvos.' })).toBeVisible()

    await expect.poll(async () => (await clientePorNome(nome))[0]?.Telefone).toBe('(81) 3333-4444')
  })

  test('lista e cabeçalho mostram os negócios abertos e o Novo negócio já vem com o cliente', async ({ page }) => {
    const nome = unico('Cliente com negócio')
    const api = await apiComo(ADMIN)
    const cliente = await ok<{ Id: number }>(await api.post('/odata/Clientes', { data: { Nome: nome, Cidade: 'Recife', Estado: 'PE' } }))
    const funis = await ok<{ value: { Id: number }[] }>(await api.get('/odata/Funis?$select=Id&$orderby=Ordem,Id&$top=1'))
    const etapas = await ok<{ id: number; funilId: number; ordem: number }[]>(await api.get('/odata/Negocios@Etapas'))
    const etapa = etapas.filter((e) => e.funilId === funis.value[0]!.Id).sort((a, b) => a.ordem - b.ordem)[0]!
    await ok(await api.post('/odata/Negocios', { data: { Titulo: unico('Negócio do resumo'), ClienteId: cliente.Id, FunilId: funis.value[0]!.Id, EtapaId: etapa.id, Valor: 4500 } }))
    await api.dispose()

    await page.goto('/clientes')
    await expect(page.getByRole('heading', { level: 1, name: 'Clientes' })).toBeVisible()
    const busca = page.getByPlaceholder('Buscar por nome ou email...')
    await busca.fill(nome)
    await busca.press('Enter')
    const linha = page.getByRole('row').filter({ hasText: nome })
    await expect(linha).toContainText('Recife/PE')
    await expect(linha).toContainText(/R\$\s4\.500/)

    await page.goto(`/clientes/${cliente.Id}`)
    const resumo = page.getByRole('definition').filter({ hasText: /R\$\s4\.500/ })
    await expect(resumo).toContainText('1 ·')
    await page.getByRole('link', { name: /Novo negócio/ }).first().click()
    const modal = page.getByRole('dialog', { name: 'Novo negócio' })
    await expect(modal.getByLabel('Cliente *')).toHaveValue(nome)
  })

  test('busca sem resultado oferece limpar os filtros', async ({ page }) => {
    await page.goto('/clientes')
    const busca = page.getByPlaceholder('Buscar por nome ou email...')
    await busca.fill(unico('Ninguém tem este nome'))
    await busca.press('Enter')
    await expect(page.getByText('Nenhum resultado com a busca ou o filtro atual.')).toBeVisible()
    await page.getByRole('button', { name: 'Limpar filtros' }).click()
    await expect(busca).toHaveValue('')
    await expect(page.getByRole('row').nth(1)).toBeVisible()
  })

  test('cliente inexistente mostra aviso', async ({ page }) => {
    await page.goto('/clientes/999999')
    await expect(page.getByRole('alert')).toContainText('Cliente não encontrado')
  })
})

test.describe('Clientes como vendedora', () => {
  test.use({ storageState: ESTADO_VENDEDOR })

  test('cria cliente e fica como responsável', async ({ page }) => {
    const nome = unico('Cliente da vendedora')
    await expect(await criarClientePelaTela(page, nome)).toBeHidden()
    const api = await apiComo(ADMIN)
    const r = await ok<{ value: { ResponsavelId: number; Responsavel: { Email: string } }[] }>(
      await api.get(`/odata/Clientes?$filter=${encodeURIComponent(`Nome eq '${nome}'`)}&$expand=Responsavel($select=Email)`))
    await api.dispose()
    expect(r.value[0]?.Responsavel.Email).toBe('vendedora.e2e@teste.local')
  })
})
