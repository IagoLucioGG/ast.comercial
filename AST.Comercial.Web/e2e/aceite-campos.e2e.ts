// Aceite de campos, formulários externos e produtos: três fluxos de tela que não tinham teste de ponta a ponta.
// Cenários CAM-xx de docs/aceite/03-campos-formularios-produtos.md.
import { expect, test, type Page } from '@playwright/test'
import { ADMIN, ESTADO_ADMIN, apiComo, lerDados, lista, ok, unico } from './apoio'

const toast = (page: Page, texto: string) => page.getByRole('status').filter({ hasText: texto })
const aspas = (texto: string) => encodeURIComponent(`Nome eq '${texto}'`)

test.describe('Aceite: formulário externo de ponta a ponta', () => {
  test.use({ storageState: ESTADO_ADMIN })

  test('admin cria o formulário, o visitante envia, o envio aparece e desativar fecha o link', async ({ page, browser }) => {
    const nome = unico('Contato do site')
    const mensagem = unico('Obrigado pelo contato')
    const empresa = unico('Padaria Aceite')
    let formularioId = 0
    try {
      await page.goto('/admin/formularios-externos')
      await page.getByRole('button', { name: 'Novo formulário' }).click()
      const modal = page.getByRole('dialog', { name: 'Novo formulário externo' })
      await modal.getByLabel('Nome (uso interno)').fill(nome)
      // O primeiro campo da lista é o nome do cliente: troca o rótulo que o visitante vai ver.
      await modal.getByRole('list', { name: 'Campos do formulário' }).getByRole('textbox').first().fill('Nome da empresa')
      await modal.getByLabel('Mensagem de agradecimento').fill(mensagem)
      // Funil, etapa e responsável vêm preenchidos com o primeiro de cada lista; espera o carregamento.
      await expect(modal.locator('#fx-resp')).not.toHaveValue('')
      await expect(modal.locator('#fx-etapa')).not.toHaveValue('')
      await modal.getByRole('button', { name: 'Salvar', exact: true }).click()
      await expect(toast(page, 'Formulário criado.')).toBeVisible()

      const cartao = page.locator('article.fx-cartao').filter({ hasText: nome })
      const link = (await page.getByLabel(`Link público de ${nome}`).innerText()).trim()
      expect(link).toMatch(/\/f\/[\w-]{20,}$/)

      // Visitante sem login (contexto novo, sem a sessão do admin).
      const anonimo = await browser.newContext({ locale: 'pt-BR' })
      const publica = await anonimo.newPage()
      try {
        await publica.goto(link)
        await expect(publica.getByRole('heading', { name: nome })).toBeVisible()
        await publica.getByRole('button', { name: 'Enviar', exact: true }).click()
        await expect(publica.getByRole('alert')).toContainText('Preencha o campo "Nome da empresa".')
        await publica.getByLabel('Nome da empresa').fill(empresa)
        await publica.getByRole('button', { name: 'Enviar', exact: true }).click()
        await expect(publica.getByRole('heading', { name: 'Enviado' })).toBeVisible()
        await expect(publica.getByText(mensagem)).toBeVisible()
      } finally { await publica.close() }

      // O servidor criou cliente e negócio no funil do formulário.
      const api = await apiComo(ADMIN)
      const clientes = await ok<{ value: { Id: number }[] }>(await api.get(`/odata/Clientes?$filter=${aspas(empresa)}`))
      expect(clientes.value).toHaveLength(1)
      const negocios = await ok<{ value: { Id: number; Titulo: string }[] }>(await api.get(`/odata/Negocios?$filter=ClienteId eq ${clientes.value[0]!.Id}`))
      expect(negocios.value).toHaveLength(1)
      expect(negocios.value[0]!.Titulo).toBe(empresa)
      await api.dispose()

      // Lista de envios no admin.
      await page.reload()
      await expect(cartao).toContainText('1 envio')
      await cartao.getByRole('button', { name: 'Envios' }).click()
      const envios = page.getByRole('dialog', { name: `Envios recentes: ${nome}` })
      // Cliente e negócio têm o mesmo nome (o título do negócio vem da empresa): dois links.
      await expect(envios.getByRole('link', { name: empresa })).toHaveCount(2)
      await expect(envios).toContainText('(novo)')
      await envios.getByRole('button', { name: 'Fechar' }).click()

      // Desativar: o link deixa de abrir.
      await cartao.getByRole('switch', { name: `Formulário ${nome} ativo` }).uncheck()
      await expect(toast(page, 'Formulário desativado.')).toBeVisible()
      const fora = await browser.newContext({ locale: 'pt-BR' })
      const paginaFora = await fora.newPage()
      try {
        await paginaFora.goto(link)
        await expect(paginaFora.getByRole('heading', { name: 'Formulário não encontrado' })).toBeVisible()
      } finally { await fora.close() }
    } finally {
      const api = await apiComo(ADMIN)
      // GET /api/formularios-externos devolve { urlBase, itens }.
      const formularios = lista<{ id: number; nome: string }>(await ok(await api.get('/api/formularios-externos')))
      formularioId = formularios.find((f) => f.nome === nome)?.id ?? 0
      if (formularioId) await api.delete(`/api/formularios-externos/${formularioId}`)
      const clientes = await ok<{ value: { Id: number }[] }>(await api.get(`/odata/Clientes?$filter=${aspas(empresa)}`))
      for (const c of clientes.value) {
        const negocios = await ok<{ value: { Id: number }[] }>(await api.get(`/odata/Negocios?$filter=ClienteId eq ${c.Id}`))
        for (const n of negocios.value) await api.delete(`/odata/Negocios(${n.Id})`)
        await api.delete(`/odata/Clientes(${c.Id})`)
      }
      await api.dispose()
    }
  })
})

test.describe('Aceite: campo com máscara e valor único', () => {
  test.use({ storageState: ESTADO_ADMIN })

  test('admin configura pela tela e o servidor aplica máscara e valor único', async ({ page }) => {
    const nome = unico('Placa')
    const dados = lerDados()
    const api = await apiComo(ADMIN)
    const negocios: number[] = []
    let campoId = 0
    try {
      await page.goto('/admin/campos-formularios')
      await page.getByRole('button', { name: /Negócios/ }).click()
      await page.locator('button.btn-novo').click()
      const modal = page.getByRole('dialog', { name: 'Novo campo' })
      await modal.getByRole('button', { name: 'Texto simples' }).click()
      await modal.getByLabel('Título do campo').fill(nome)
      await modal.getByPlaceholder('Escreva um texto informativo para os usuários...').fill('Placa do veículo, no formato antigo.')
      await modal.getByRole('button', { name: /Configurações avançadas/ }).click()
      await modal.getByLabel('Máscara de entrada').fill('AAA-9999')
      await modal.getByRole('switch', { name: 'Valor único' }).check()
      await modal.getByRole('button', { name: 'Salvar', exact: true }).click()
      await expect(toast(page, 'Campo salvo.')).toBeVisible()

      const lista = await ok<{ value: { Id: number; Mascara: string; ValorUnico: boolean; Descricao: string }[] }>(
        await api.get(`/odata/Campos?$filter=${aspas(nome)}`))
      expect(lista.value).toHaveLength(1)
      const campo = lista.value[0]!
      campoId = campo.Id
      expect(campo).toMatchObject({ Mascara: 'AAA-9999', ValorUnico: true, Descricao: 'Placa do veículo, no formato antigo.' })

      const funis = await ok<{ value: { Id: number }[] }>(await api.get('/odata/Funis?$orderby=Ordem&$top=1'))
      const etapas = await ok<{ value: { Id: number }[] }>(await api.get(`/odata/Funis(${funis.value[0]!.Id})/Etapas?$orderby=Ordem`))
      for (const titulo of [unico('Negócio placa A'), unico('Negócio placa B')]) {
        const n = await ok<{ Id: number }>(await api.post('/odata/Negocios', {
          data: { Titulo: titulo, ClienteId: dados.clienteId, FunilId: funis.value[0]!.Id, EtapaId: etapas.value[0]!.Id },
        }))
        negocios.push(n.Id)
      }
      const gravar = (negocio: number, valor: string) =>
        api.put(`/api/valores-campo/Negocio/${negocio}`, { data: { valores: { [String(campoId)]: valor } } })

      // Fora da máscara: recusado. No formato: aceito.
      const foraDaMascara = await gravar(negocios[0]!, 'AB-12345')
      expect(foraDaMascara.status()).toBe(422)
      expect(await foraDaMascara.text()).toContain('AAA-9999')
      expect((await gravar(negocios[0]!, 'XYZ-1234')).status()).toBe(204)
      // Repetido em outro negócio: recusado, com o número do registro que já tem o valor.
      const repetido = await gravar(negocios[1]!, 'XYZ-1234')
      expect(repetido.status()).toBe(422)
      expect(await repetido.text()).toContain(`Registro #${negocios[0]}`)
      expect((await gravar(negocios[1]!, 'XYZ-9999')).status()).toBe(204)
    } finally {
      for (const n of negocios) await api.delete(`/odata/Negocios(${n})`)
      if (campoId) await api.delete(`/odata/Campos(${campoId})`)
      await api.dispose()
    }
  })
})

test.describe('Aceite: famílias, grupos e produto', () => {
  test.use({ storageState: ESTADO_ADMIN })

  test('cria família e grupo nas configurações, classifica o produto e a família com grupo não é excluída', async ({ page }) => {
    const familia = unico('Família aceite')
    const grupo = unico('Grupo aceite')
    const produto = unico('Produto classificado')
    const api = await apiComo(ADMIN)
    let produtoId = 0
    try {
      await page.goto('/admin/familias-produto')
      await page.getByRole('button', { name: /Nova Família de produto/ }).click()
      const modalFamilia = page.getByRole('dialog', { name: /Família de produto/ })
      await modalFamilia.getByLabel('Nome').fill(familia)
      await modalFamilia.getByRole('button', { name: 'Salvar', exact: true }).click()
      await expect(toast(page, 'Família de produto criada.')).toBeVisible()

      await page.goto('/admin/grupos-produto')
      await page.getByRole('button', { name: /Novo Grupo de produto/ }).click()
      const modalGrupo = page.getByRole('dialog', { name: /Grupo de produto/ })
      await modalGrupo.getByLabel('Nome').fill(grupo)
      await modalGrupo.getByLabel('Família').selectOption({ label: familia })
      await modalGrupo.getByRole('button', { name: 'Salvar', exact: true }).click()
      await expect(toast(page, 'Grupo de produto criado.')).toBeVisible()

      const criado = await ok<{ Id: number }>(await api.post('/odata/Produtos', { data: { Nome: produto, Preco: 100 } }))
      produtoId = criado.Id
      await page.goto(`/produtos/${produtoId}`)
      const dados = page.getByRole('region', { name: 'Dados' })
      await dados.locator('label', { has: page.getByText('Família', { exact: true }) }).locator('select').selectOption({ label: familia })
      await dados.locator('label', { has: page.getByText('Grupo', { exact: true }) }).locator('select').selectOption({ label: grupo })
      await dados.getByRole('button', { name: /Salvar/ }).click()
      await expect(toast(page, 'Produto salvo.')).toBeVisible()

      const familias = await ok<{ id: number; nome: string }[]>(await api.get('/odata/AdminCadastros/familias-produto'))
      const grupos = await ok<{ id: number; nome: string }[]>(await api.get('/odata/AdminCadastros/grupos-produto'))
      const salvo = await ok<{ FamiliaProdutoId: number; GrupoProdutoId: number }>(await api.get(`/odata/Produtos(${produtoId})`))
      expect(salvo.FamiliaProdutoId).toBe(familias.find((f) => f.nome === familia)!.id)
      expect(salvo.GrupoProdutoId).toBe(grupos.find((g) => g.nome === grupo)!.id)

      // Família que ainda tem grupo ativo não pode ser excluída.
      await page.goto('/admin/familias-produto')
      await page.getByRole('button', { name: `Excluir ${familia}` }).click()
      await page.getByRole('dialog', { name: /Excluir/ }).getByRole('button', { name: 'Excluir', exact: true }).click()
      await expect(toast(page, 'Esta família tem grupos ativos')).toBeVisible()
    } finally {
      if (produtoId) await api.delete(`/odata/Produtos(${produtoId})`)
      const grupos = await ok<{ id: number; nome: string }[]>(await api.get('/odata/AdminCadastros/grupos-produto'))
      for (const g of grupos.filter((x) => x.nome === grupo)) await api.delete(`/odata/AdminCadastros/grupos-produto/${g.id}`)
      const familias = await ok<{ id: number; nome: string }[]>(await api.get('/odata/AdminCadastros/familias-produto'))
      for (const f of familias.filter((x) => x.nome === familia)) await api.delete(`/odata/AdminCadastros/familias-produto/${f.id}`)
      await api.dispose()
    }
  })
})
