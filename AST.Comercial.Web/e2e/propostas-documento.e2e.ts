import { expect, test, type Page } from '@playwright/test'
import { ADMIN, ESTADO_ADMIN, apiComo, itemMais, lerDados, ok, unico } from './apoio'

// Propostas P3: documento gerado do modelo (campos, repetições, avisos), salvo na proposta e mostrado no link.

const toast = (page: Page, texto: string) => page.getByRole('status').filter({ hasText: texto })

const SECAO = '<h1><field path="$proposta.Titulo">T</field></h1>'
  + '<table><tbody><tr data-each="itens"><td>$item.ProdutoNome</td><td>$item.Total</td></tr></tbody></table>'
  + '<p>Total: <field path="$proposta.Valor" format="extenso"></field></p><p>$proposta.CampoInexistente</p>'

async function modeloComSecao(nome: string, html = SECAO) {
  const api = await apiComo(ADMIN)
  const m = await ok<{ Id: number }>(await api.post('/odata/ModelosDocumento', { data: { Nome: nome, EntidadeAlvo: 'Proposta' } }))
  await ok(await api.post('/odata/SecoesModelo', { data: { ModeloDocumentoId: m.Id, Nome: 'Proposta', Ordem: 1, ConteudoHtml: html } }))
  await api.dispose()
  return m.Id
}

test.describe('Propostas: documento', () => {
  test.use({ storageState: ESTADO_ADMIN })

  test('editor insere campos e blocos e salva cabeçalho e margens', async ({ page }) => {
    const id = await modeloComSecao(unico('Modelo editor'), '<p>Olá</p>')
    await page.goto(`/admin/modelo-documento/${id}`)
    await expect(page.getByRole('button', { name: 'Valor total', exact: true })).toBeVisible()

    await page.getByRole('button', { name: 'Blocos', exact: true }).click()
    await page.getByRole('button', { name: 'Tabela de itens' }).click()
    await page.getByRole('button', { name: /Cabeçalho/ }).click()
    await page.getByRole('button', { name: 'Campos', exact: true }).click()
    await page.getByRole('button', { name: 'Código (PRO-252-1)' }).click()
    await page.getByRole('button', { name: /Configurações/ }).click()
    await page.getByRole('group', { name: 'Configuração da página' }).getByLabel('Superior').fill('25')
    await page.getByRole('button', { name: 'Concluir' }).click()
    await expect(page.getByRole('status').filter({ hasText: 'Alterações não salvas' })).toBeVisible()
    await page.getByRole('button', { name: 'Salvar' }).click()
    await expect(toast(page, 'Modelo salvo.')).toBeVisible()

    const api = await apiComo(ADMIN)
    const m = await ok<{ CabecalhoHtml: string; MargemSuperior: number }>(await api.get(`/odata/ModelosDocumento(${id})`))
    const secoes = await ok<{ value: { ConteudoHtml: string }[] }>(await api.get(`/odata/SecoesModelo?$filter=ModeloDocumentoId eq ${id}`))
    await api.dispose()
    expect(m.MargemSuperior).toBe(25)
    expect(m.CabecalhoHtml).toContain('path="$proposta.Codigo"')
    expect(secoes.value[0]!.ConteudoHtml).toContain('data-each="itens"')
  })

  test('lista de modelos duplica e exclui pela tela', async ({ page }) => {
    const nome = unico('Modelo da lista')
    const id = await modeloComSecao(nome, '<p>Olá</p>')
    await page.goto('/admin/modelos-documentos')
    const tabela = page.getByRole('table', { name: 'Modelos de documento' })
    const linha = tabela.getByRole('row').filter({ hasText: nome }).first()
    await expect(linha).toContainText('Equipes: todas')
    await linha.getByRole('button', { name: `Duplicar ${nome}` }).click()
    await expect(toast(page, `Criado "Cópia de ${nome}".`)).toBeVisible()

    const copia = tabela.getByRole('row').filter({ hasText: `Cópia de ${nome}` })
    await copia.getByRole('button', { name: `Excluir Cópia de ${nome}` }).click()
    await page.getByRole('dialog', { name: 'Excluir modelo' }).getByRole('button', { name: 'Excluir' }).click()
    await expect(toast(page, 'Modelo excluído.')).toBeVisible()
    await expect(copia).toHaveCount(0)

    await linha.getByRole('button', { name: `Editar ${nome}` }).click()
    await expect(page).toHaveURL(new RegExp(`/admin/modelo-documento/${id}$`))
  })

  test('painel Uso define o padrão e a nova proposta já vem com ele', async ({ page }) => {
    const nome = unico('Modelo padrão da empresa')
    const id = await modeloComSecao(nome, '<p>Olá</p>')
    const api = await apiComo(ADMIN)
    const funis = await ok<{ value: { Id: number; Nome: string }[] }>(await api.get('/odata/Funis?$select=Id,Nome&$orderby=Ordem,Nome&$top=1'))
    const funil = funis.value[0]!
    try {
      await page.goto(`/admin/modelo-documento/${id}`)
      await page.getByRole('button', { name: /Configurações/ }).click()
      const uso = page.getByRole('group', { name: 'Uso do modelo' })
      await uso.getByLabel('Modelo padrão da empresa').check()
      await uso.getByLabel(`Padrão no funil ${funil.Nome}`).check()
      await page.getByRole('button', { name: 'Concluir' }).click()
      await page.getByRole('button', { name: 'Salvar' }).click()
      await expect(toast(page, 'Modelo salvo.')).toBeVisible()
      const m = await ok<{ Padrao: boolean; FunisPadrao: number[] }>(await api.get(`/odata/ModelosDocumento(${id})`))
      expect(m.Padrao).toBe(true)
      expect(m.FunisPadrao).toEqual([funil.Id])

      await page.goto('/propostas?novo=1')
      const modal = page.getByRole('dialog', { name: 'Nova proposta' })
      await expect(modal.getByLabel('Modelo de documento (opcional)')).toHaveValue(String(id))
    } finally {
      await api.patch(`/odata/ModelosDocumento(${id})`, { data: { Padrao: false, FunisPadrao: [] } })
      await api.dispose()
    }
  })

  test('aba Documento mostra prévia com avisos, gera e o link público mostra o documento', async ({ page, browser }) => {
    const modelo = await modeloComSecao(unico('Modelo proposta'))
    const dados = lerDados()
    const titulo = unico('Proposta com documento')
    const api = await apiComo(ADMIN)
    const p = await ok<{ Id: number }>(await api.post('/odata/Propostas', { data: { Titulo: titulo, ClienteId: dados.clienteId, ModeloDocumentoId: modelo } }))
    await ok(await api.post('/odata/Propostas@Produtos', { data: { PropostaId: p.Id, ProdutoNome: 'Consultoria técnica', Quantidade: 2, PrecoUnitario: 750, Ordem: 0 } }))
    await ok(await api.post(`/odata/Propostas(${p.Id})/Recalcular`))
    await api.dispose()

    await page.goto(`/propostas/${p.Id}`)
    await page.getByRole('tab', { name: /Documento/ }).click()
    const previa = page.frameLocator('iframe[title="Pré-visualização do documento"]')
    await expect(previa.getByRole('heading', { name: titulo })).toBeVisible()
    await expect(previa.getByText('Consultoria técnica')).toBeVisible()
    await expect(previa.getByText('mil e quinhentos reais')).toBeVisible()
    await expect(page.getByText('Campo não encontrado: $proposta.CampoInexistente')).toBeVisible()
    await expect(page.getByRole('status').filter({ hasText: 'Ainda não há documento salvo' })).toBeVisible()

    await page.getByRole('button', { name: 'Gerar e salvar' }).click()
    await expect(toast(page, 'Documento gerado e salvo na proposta.')).toBeVisible()
    await expect(page.getByRole('status').filter({ hasText: 'Documento salvo em' })).toBeVisible()
    await expect(page.frameLocator('iframe[title="Documento salvo"]').getByText('Consultoria técnica')).toBeVisible()

    // PDF pelo Chromium do servidor, com o código no nome do arquivo.
    const download = page.waitForEvent('download')
    await page.getByRole('button', { name: /Baixar PDF/ }).click()
    expect((await download).suggestedFilename()).toMatch(/^PRO-\d+-1 - Proposta com documento .+\.pdf$/)

    await (await itemMais(page, 'Compartilhar')).click()
    await expect(toast(page, 'Link gerado.')).toBeVisible()
    const link = await page.getByLabel('Link público da proposta').inputValue()

    const anonimo = await browser.newContext()
    const publica = await anonimo.newPage()
    await publica.goto(new URL(link).pathname)
    const documento = publica.frameLocator('iframe[title="Documento da proposta"]')
    await expect(documento.getByRole('heading', { name: titulo })).toBeVisible()
    await expect(documento.getByText('Consultoria técnica')).toBeVisible()
    const pdfCliente = publica.waitForEvent('download')
    await publica.getByRole('link', { name: /Baixar PDF/ }).click()
    expect((await pdfCliente).suggestedFilename()).toMatch(/\.pdf$/)
    await anonimo.close()
  })
})
