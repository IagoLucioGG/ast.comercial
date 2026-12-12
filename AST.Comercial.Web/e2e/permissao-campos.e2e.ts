import { expect, test, type Page } from '@playwright/test'
import { ADMIN, ESTADO_ADMIN, ESTADO_VENDEDOR, VENDEDOR, apiComo, lerDados, ok, unico } from './apoio'

const toast = (page: Page, texto: string) => page.getByRole('status').filter({ hasText: texto })

async function novoCampo(dados: Record<string, unknown>) {
  const api = await apiComo(ADMIN)
  const c = await ok<{ Id: number }>(await api.post('/odata/Campos', { data: { Tipo: 'Texto', EntidadeAlvo: 'Negocio', Visivel: true, ...dados } }))
  await api.dispose()
  return c.Id
}

async function removerCampo(id: number) {
  const api = await apiComo(ADMIN)
  await api.delete(`/odata/Campos(${id})`)
  await api.dispose()
}

async function campo(id: number) {
  const api = await apiComo(ADMIN)
  const c = await ok<Record<string, unknown>>(await api.get(`/odata/Campos(${id})`))
  await api.dispose()
  return c
}

async function negocioDaVendedora(titulo: string) {
  const api = await apiComo(VENDEDOR)
  const funis = await ok<{ value: { Id: number }[] }>(await api.get('/odata/Funis?$orderby=Ordem&$top=1'))
  const etapas = await ok<{ value: { Id: number }[] }>(await api.get(`/odata/Funis(${funis.value[0]!.Id})/Etapas?$orderby=Ordem`))
  const n = await ok<{ Id: number }>(await api.post('/odata/Negocios', {
    data: { Titulo: titulo, ClienteId: lerDados().clienteId, FunilId: funis.value[0]!.Id, EtapaId: etapas.value[0]!.Id },
  }))
  await api.dispose()
  return n.Id
}

test.describe('Permissão por campo: configuração', () => {
  test.use({ storageState: ESTADO_ADMIN })

  test('restringe quem vê e quem é obrigado a preencher', async ({ page }) => {
    const nome = unico('Margem interna')
    const id = await novoCampo({ Nome: nome })
    try {
      await page.goto('/admin/campos-formularios')
      await page.getByRole('button', { name: /Negócios/ }).click()
      await page.getByPlaceholder('Buscar campo...').fill(nome)
      await page.getByRole('row').filter({ hasText: nome }).click()
      const modal = page.getByRole('dialog', { name: 'Editar campo' })
      await expect(modal).toBeVisible()

      await modal.getByRole('button', { name: /Configurações de visualização/ }).click()
      const ver = modal.getByRole('group', { name: 'Quem pode ver', exact: true })
      await ver.getByLabel('Só usuários, equipes ou perfis escolhidos').check()
      await ver.getByRole('group', { name: /Quem pode ver: usuários/ }).getByLabel('Vendedora E2E').check()

      await modal.getByRole('button', { name: /Configurações de obrigatoriedade/ }).click()
      const obrig = modal.getByRole('group', { name: 'Obrigatório para', exact: true })
      await obrig.getByLabel('Só usuários, equipes ou perfis escolhidos').check()
      await obrig.getByRole('group', { name: /Obrigatório para: usuários/ }).getByLabel('Vendedora E2E').check()

      await modal.getByRole('button', { name: 'Salvar', exact: true }).click()
      await expect(toast(page, 'Campo salvo.')).toBeVisible()

      const salvo = await campo(id)
      const vendedora = lerDados().vendedorId
      expect(salvo.VisivelParaUsuarios).toEqual([vendedora])
      expect(salvo.ObrigatorioParaUsuarios).toEqual([vendedora])
    } finally {
      await removerCampo(id)
    }
  })
})

test.describe('Permissão por campo: vendedora', () => {
  test.use({ storageState: ESTADO_VENDEDOR })

  test('não vê o campo restrito e é obrigada a preencher o campo que vale para ela', async ({ page }) => {
    const api = await apiComo(ADMIN)
    const perfis = await ok<{ id: number; administrador: boolean }[]>(await api.get('/api/permissoes/perfis'))
    await api.dispose()
    const escondido = unico('Só do admin')
    const exigido = unico('Exigido da vendedora')
    const idEscondido = await novoCampo({ Nome: escondido, VisivelParaPerfis: [perfis.find((p) => p.administrador)!.id] })
    const idExigido = await novoCampo({ Nome: exigido, Obrigatorio: true, ObrigatorioParaUsuarios: [lerDados().vendedorId] })
    try {
      const negocio = await negocioDaVendedora(unico('Da vendedora com permissões'))
      await page.goto(`/negocios/${negocio}`)
      const campoExigido = page.locator('.dd-campo').filter({ hasText: exigido })
      await expect(campoExigido).toBeVisible()
      await expect(page.locator('.dd-campo').filter({ hasText: escondido })).toHaveCount(0)

      const barra = page.locator('.dd-barra')
      await barra.getByRole('button', { name: 'Editar' }).click()
      await barra.getByRole('button', { name: /Salvar/ }).click()
      await expect(toast(page, `Preencha o campo "${exigido}".`)).toBeVisible()

      await page.getByLabel(exigido).fill('preenchido pela vendedora')
      await barra.getByRole('button', { name: /Salvar/ }).click()
      await expect(toast(page, 'Dados salvos.')).toBeVisible()
      await expect(campoExigido.locator('.dd-valor')).toHaveText('preenchido pela vendedora')
    } finally {
      await removerCampo(idEscondido)
      await removerCampo(idExigido)
    }
  })
})
