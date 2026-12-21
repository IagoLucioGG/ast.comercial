import { expect, test, type Page } from '@playwright/test'
import { ADMIN, ESTADO_ADMIN, ESTADO_VENDEDOR, apiComo, lerDados, ok, unico } from './apoio'

const toast = (page: Page, texto: string) => page.getByRole('status').filter({ hasText: texto })

/** Funil com duas etapas criado pela API (os testes configuram as regras pela tela). */
async function novoFunil(nome: string, config?: Record<string, unknown>) {
  const api = await apiComo(ADMIN)
  const f = await ok<{ Id: number }>(await api.post('/odata/Funis', { data: { Nome: nome, Ordem: 50 } }))
  const e1 = await ok<{ Id: number }>(await api.post(`/odata/Funis(${f.Id})/Etapas`, { data: { Nome: 'Início', Ordem: 1 } }))
  const e2 = await ok<{ Id: number }>(await api.post(`/odata/Funis(${f.Id})/Etapas`, { data: { Nome: 'Fechamento', Ordem: 2 } }))
  if (config) await ok(await api.patch(`/odata/Funis(${f.Id})`, { data: config }))
  await api.dispose()
  return { id: f.Id, primeira: e1.Id, ultima: e2.Id }
}

async function novoNegocio(titulo: string, funil: number, etapa: number) {
  const api = await apiComo(ADMIN)
  const n = await ok<{ Id: number }>(await api.post('/odata/Negocios', { data: { Titulo: titulo, ClienteId: lerDados().clienteId, FunilId: funil, EtapaId: etapa } }))
  await api.dispose()
  return n.Id
}

async function funil(id: number) {
  const api = await apiComo(ADMIN)
  const f = await ok<Record<string, unknown>>(await api.get(`/odata/Funis(${id})`))
  await api.dispose()
  return f
}

async function abrirEditor(page: Page, nome: string) {
  await page.goto('/admin/funis')
  await page.getByRole('button', { name: new RegExp(nome) }).first().click()
  await expect(page.getByRole('heading', { name: 'Dados do funil' })).toBeVisible()
}

test.describe('Funis: regras configuradas na tela', () => {
  test.use({ storageState: ESTADO_ADMIN })

  test('restringe quem vê, ganhar só na última etapa e remanejamento por lista', async ({ page }) => {
    const nome = unico('Funil regras')
    const destino = unico('Funil destino')
    const f = await novoFunil(nome)
    const d = await novoFunil(destino)
    await abrirEditor(page, nome)

    await page.getByLabel(/Ganhar só na última etapa/).check()
    await page.getByRole('group', { name: /^Usuários/ }).getByLabel('Vendedora E2E').check()
    await expect(page.getByText(/Só quem está marcado abaixo/)).toBeVisible()
    await page.getByLabel('Só para alguns funis').check()
    await page.getByRole('group', { name: /Funis de destino/ }).getByLabel(destino).check()
    await page.getByRole('button', { name: /Salvar/ }).first().click()
    await expect(toast(page, 'Funil salvo.')).toBeVisible()

    const salvo = await funil(f.id)
    expect(salvo.GanharSomenteUltimaEtapa).toBe(true)
    expect(salvo.UsuariosPermitidos).toEqual([lerDados().vendedorId])
    expect(salvo.Remanejamento).toBe('Lista')
    expect(salvo.FunisDestino).toEqual([d.id])
  })

  test('ganhar fora da última etapa mostra a pendência', async ({ page }) => {
    const f = await novoFunil(unico('Funil última'), { GanharSomenteUltimaEtapa: true })
    const id = await novoNegocio(unico('Negócio na primeira'), f.id, f.primeira)

    await page.goto(`/negocios/${id}`)
    await page.getByRole('button', { name: /Ganhar/ }).first().click()
    const modal = page.getByRole('dialog', { name: 'Ganhar negócio' })
    await expect(modal.getByRole('alert')).toContainText('só permite ganhar na última etapa')
    await expect(modal.getByRole('button', { name: 'Marcar como ganho' })).toBeDisabled()
  })

  test('move o negócio para outro funil pelo detalhe', async ({ page }) => {
    const destino = unico('Funil para onde vai')
    const d = await novoFunil(destino)
    const o = await novoFunil(unico('Funil de onde sai'), { Remanejamento: 'Lista', FunisDestino: [d.id] })
    const id = await novoNegocio(unico('Negócio remanejado'), o.id, o.primeira)

    await page.goto(`/negocios/${id}`)
    await page.getByRole('button', { name: 'Mover para outro funil' }).click()
    const modal = page.getByRole('dialog', { name: 'Mover para outro funil' })
    await modal.getByLabel('Funil de destino').selectOption({ label: destino })
    await modal.getByLabel('Etapa').selectOption({ label: 'Fechamento' })
    await modal.getByRole('button', { name: 'Mover negócio' }).click()
    await expect(toast(page, `Negócio movido para o funil ${destino}.`)).toBeVisible()

    const api = await apiComo(ADMIN)
    const n = await ok<{ FunilId: number; EtapaId: number }>(await api.get(`/odata/Negocios(${id})`))
    await api.dispose()
    expect([n.FunilId, n.EtapaId]).toEqual([d.id, d.ultima])
  })

  test('motivo de perda só aparece no funil dele', async ({ page }) => {
    const f = await novoFunil(unico('Funil com motivo'))
    const motivo = unico('Concorrente local')
    await page.goto('/admin/motivos-perda')
    await page.locator('button.adm-btn.primario', { hasText: 'Novo' }).click()
    const modal = page.getByRole('dialog', { name: /Novo Motivo de perda/ })
    await modal.getByRole('textbox', { name: 'Nome', exact: true }).fill(motivo)
    await modal.getByRole('group', { name: 'Vale para os funis' }).getByLabel(String((await funil(f.id)).Nome)).check()
    await modal.getByRole('button', { name: /Salvar/ }).click()
    await expect(page.getByRole('row').filter({ hasText: motivo })).toContainText(String((await funil(f.id)).Nome))

    const dados = lerDados()
    const outroFunil = await novoFunil(unico('Funil sem o motivo'))
    const noOutro = await novoNegocio(unico('Negócio sem o motivo'), outroFunil.id, outroFunil.primeira)
    const noFunil = await novoNegocio(unico('Negócio com o motivo'), f.id, f.primeira)
    void dados

    await page.goto(`/negocios/${noOutro}`)
    await page.getByRole('button', { name: /Perder/ }).first().click()
    await expect(page.locator('#pn-motivo option', { hasText: motivo })).toHaveCount(0)

    await page.goto(`/negocios/${noFunil}`)
    await page.getByRole('button', { name: /Perder/ }).first().click()
    await page.locator('#pn-motivo').selectOption({ label: motivo })
    await page.getByRole('button', { name: 'Marcar como perdido' }).click()
    await expect(toast(page, 'Negócio marcado como perdido.')).toBeVisible()
  })
})

test.describe('Funis como vendedora', () => {
  test.use({ storageState: ESTADO_VENDEDOR })

  test('não vê o funil restrito a outro usuário', async ({ page }) => {
    const nome = unico('Funil só do admin')
    const api = await apiComo(ADMIN)
    const perfis = await ok<{ id: number; administrador: boolean }[]>(await api.get('/api/permissoes/perfis'))
    await api.dispose()
    await novoFunil(nome, { PerfisPermitidos: [perfis.find((p) => p.administrador)!.id] })

    await page.goto('/negocios')
    const seletor = page.getByRole('combobox', { name: 'Funil', exact: true })
    await expect(seletor).toBeVisible()
    await expect(seletor.locator('option', { hasText: nome })).toHaveCount(0)
  })
})
