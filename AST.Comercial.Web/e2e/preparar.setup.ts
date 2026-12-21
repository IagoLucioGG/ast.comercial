// Preparação: cria pela API os dados que as telas usam e salva a sessão do admin e da vendedora
// (login feito pela própria tela, que também fica testado aqui).
import { test as preparar, expect } from '@playwright/test'
import { mkdirSync, writeFileSync } from 'node:fs'
import { ADMIN, ARQUIVO_DADOS, ESTADO_ADMIN, ESTADO_VENDEDOR, PASTA_AUTH, VENDEDOR, abrir, apiComo, entrar, ok, type DadosE2E } from './apoio'

preparar('dados e sessões', async ({ browser }) => {
  // O primeiro acesso ao Vite pré-empacota as dependências (e recarrega a página): dá folga só aqui.
  preparar.setTimeout(240_000)
  mkdirSync(PASTA_AUTH, { recursive: true })
  {
    const aquecer = await browser.newPage()
    await abrir(aquecer, '/login', (p) => expect(p.getByLabel('Email')).toBeVisible({ timeout: 60_000 }), 3)
    await aquecer.close()
  }
  const admin = await apiComo(ADMIN)

  const perfis = await ok<{ id: number; base: string; padrao: boolean }[]>(await admin.get('/api/permissoes/perfis'))
  const perfilVendedor = perfis.find((p) => p.padrao && p.base === 'Vendedor')
  expect(perfilVendedor, 'perfil padrão Vendedor').toBeTruthy()

  const vendedor = await ok(await admin.post('/odata/Usuarios', {
    data: { Nome: VENDEDOR.nome, Email: VENDEDOR.email, Senha: VENDEDOR.senha, PerfilAcessoId: perfilVendedor!.id },
  }))
  const cliente = await ok(await admin.post('/odata/Clientes', { data: { Nome: 'Cliente E2E Ltda' } }))
  const campo = await ok(await admin.post('/odata/Campos', {
    data: { Nome: 'Comissão E2E', Tipo: 'Decimal', EntidadeAlvo: 'Negocio', Formula: '$registro.Valor * 0.1' },
  }))

  // Negócio do admin: a vendedora (escopo "Próprios") não deve enxergá-lo.
  const funis = await ok<{ value: { Id: number }[] }>(await admin.get('/odata/Funis?$orderby=Ordem&$top=1'))
  const funilId = funis.value[0]!.Id
  const etapas = await ok<{ value: { Id: number }[] }>(await admin.get(`/odata/Funis(${funilId})/Etapas?$orderby=Ordem`))
  const negocioDoAdminTitulo = 'Negócio reservado do admin'
  await ok(await admin.post('/odata/Negocios', {
    data: { Titulo: negocioDoAdminTitulo, ClienteId: cliente.Id, FunilId: funilId, EtapaId: etapas.value[0]!.Id, Valor: 5000 },
  }))
  await admin.dispose()

  const dados: DadosE2E = {
    clienteId: cliente.Id, clienteNome: cliente.Nome, campoComissaoId: campo.Id, campoComissaoNome: campo.Nome,
    vendedorId: vendedor.Id, negocioDoAdminTitulo,
  }
  writeFileSync(ARQUIVO_DADOS, JSON.stringify(dados, null, 2))

  for (const [usuario, arquivo] of [[ADMIN, ESTADO_ADMIN], [VENDEDOR, ESTADO_VENDEDOR]] as const) {
    const contexto = await browser.newContext()
    const page = await contexto.newPage()
    await entrar(page, usuario)
    await contexto.storageState({ path: arquivo })
    if (usuario === ADMIN) {
      // Aquece as telas usadas nos testes: a primeira abertura de cada uma no Vite a frio é lenta.
      for (const url of ['/negocios', '/negocios?novo=1', '/admin', '/admin/perfis', '/admin/motivos-perda', '/clientes', '/clientes?novo=1', '/atividades', '/propostas', '/propostas?novo=1', '/admin/automacoes', '/produtos', '/relatorios'])
        await abrir(page, url, (p) => expect(p.locator('main, .app-main, #app').first()).toBeVisible({ timeout: 60_000 }), 2)
      await page.waitForLoadState('networkidle').catch(() => undefined)
    }
    await contexto.close()
  }
})
