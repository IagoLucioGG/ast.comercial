import { expect, test, type Page } from '@playwright/test'
import { ADMIN, ESTADO_ADMIN, apiComo, lerDados, ok, unico } from './apoio'

// Os cadastros de contato, produto, atividade e proposta mostram, além dos seus campos, os do formulário padrão
// da entidade. Cada teste põe um campo personalizado obrigatório no formulário e o tira no fim (banco compartilhado).

const toast = (page: Page, texto: string | RegExp) => page.getByRole('status').filter({ hasText: texto })

interface Preparado { campoId: number; noFormId: number; rotulo: string }

async function campoObrigatorioNoFormulario(entidade: string): Promise<Preparado> {
  const api = await apiComo(ADMIN)
  const campoId = (await ok<{ Id: number }>(await api.post('/odata/Campos', { data: { Nome: unico(`Extra ${entidade}`), Tipo: 'Texto', EntidadeAlvo: entidade, Visivel: true } }))).Id
  const forms = await ok<{ value: { Id: number }[] }>(await api.get(`/odata/Formularios?$filter=${encodeURIComponent(`EntidadeAlvo eq '${entidade}' and Padrao eq true`)}&$top=1`))
  const rotulo = unico('Código externo')
  const noFormId = (await ok<{ Id: number }>(await api.post('/odata/CamposFormulario', {
    data: { FormularioId: forms.value[0]!.Id, CampoId: campoId, Rotulo: rotulo, Obrigatorio: true, Visivel: true, Ordem: 90 },
  }))).Id
  await api.dispose()
  return { campoId, noFormId, rotulo }
}

async function desfazer(p: Preparado) {
  const api = await apiComo(ADMIN)
  await api.delete(`/odata/CamposFormulario(${p.noFormId})`)
  await api.delete(`/odata/Campos(${p.campoId})`)
  await api.dispose()
}

async function valorDoCampo(entidade: string, registro: number, campoId: number) {
  const api = await apiComo(ADMIN)
  const v = await ok<Record<string, unknown>>(await api.get(`/api/valores-campo/${entidade}/${registro}`))
  await api.dispose()
  return v[String(campoId)]
}

async function idPorFiltro(conjunto: string, filtro: string) {
  const api = await apiComo(ADMIN)
  const r = await ok<{ value: { Id: number }[] }>(await api.get(`/odata/${conjunto}?$filter=${encodeURIComponent(filtro)}&$select=Id`))
  await api.dispose()
  return r.value[0]!.Id
}

test.describe('Cadastros seguem o formulário da entidade', () => {
  test.use({ storageState: ESTADO_ADMIN })

  test('contato: campo do formulário é exigido e gravado, e aparece ao editar', async ({ page }) => {
    const p = await campoObrigatorioNoFormulario('PessoaContato')
    try {
      const dados = lerDados()
      const nome = unico('Contato com formulário')
      await page.goto('/contatos?novo=1')
      const modal = page.getByRole('dialog', { name: 'Novo contato' })
      await modal.getByPlaceholder('Buscar cliente pelo nome...').fill(dados.clienteNome.slice(0, 8))
      await modal.getByRole('option', { name: dados.clienteNome }).click()
      await modal.locator('#cf-nome').fill(nome)
      await modal.getByRole('button', { name: 'Criar', exact: true }).click()
      await expect(toast(page, `Preencha o campo "${p.rotulo}".`)).toBeVisible()

      await modal.getByLabel(p.rotulo).fill('CTT-001')
      await modal.getByRole('button', { name: 'Criar', exact: true }).click()
      await expect(toast(page, 'Contato criado.')).toBeVisible()
      const id = await idPorFiltro('PessoasContato', `Nome eq '${nome}'`)
      expect(await valorDoCampo('PessoaContato', id, p.campoId)).toBe('CTT-001')
    } finally { await desfazer(p) }
  })

  test('produto: campo do formulário na criação e na aba Dados', async ({ page }) => {
    const p = await campoObrigatorioNoFormulario('Produto')
    try {
      const nome = unico('Produto com formulário')
      await page.goto('/produtos?novo=1')
      const modal = page.getByRole('dialog', { name: 'Novo produto' })
      await modal.getByLabel('Nome *').fill(nome)
      await modal.getByRole('button', { name: /Criar e abrir/ }).click()
      await expect(modal.getByText(`Preencha ${p.rotulo}.`)).toBeVisible()

      await modal.getByLabel(p.rotulo).fill('PRD-77')
      await modal.getByRole('button', { name: /Criar e abrir/ }).click()
      await expect(toast(page, 'Produto criado.')).toBeVisible()
      await expect(page).toHaveURL(/\/produtos\/\d+$/)
      const id = Number(page.url().split('/').pop())
      expect(await valorDoCampo('Produto', id, p.campoId)).toBe('PRD-77')

      // Aba Dados: o campo aparece com o valor e é gravado junto com o produto.
      const campo = page.getByLabel(p.rotulo)
      await expect(campo).toHaveValue('PRD-77')
      await campo.fill('PRD-78')
      await page.getByRole('button', { name: /Salvar$/ }).click()
      await expect(toast(page, 'Produto salvo.')).toBeVisible()
      expect(await valorDoCampo('Produto', id, p.campoId)).toBe('PRD-78')
    } finally { await desfazer(p) }
  })

  test('atividade: campo do formulário é exigido e gravado', async ({ page }) => {
    const p = await campoObrigatorioNoFormulario('Atividade')
    try {
      const titulo = unico('Atividade com formulário')
      await page.goto('/atividades?novo=1')
      const painel = page.getByRole('dialog', { name: 'Nova atividade' })
      await painel.getByLabel('Título *').fill(titulo)
      await painel.getByRole('button', { name: /^\W*Criar\W*$/ }).click()
      await expect(painel.getByText(`Preencha ${p.rotulo}.`)).toBeVisible()

      await painel.getByLabel(p.rotulo).fill('ATV-9')
      await painel.getByRole('button', { name: /^\W*Criar\W*$/ }).click()
      await expect(toast(page, 'Atividade criada.')).toBeVisible()
      const id = await idPorFiltro('Atividades', `Titulo eq '${titulo}'`)
      expect(await valorDoCampo('Atividade', id, p.campoId)).toBe('ATV-9')
    } finally { await desfazer(p) }
  })

  test('proposta: validade vem do formulário na criação e o campo extra é editado nas condições', async ({ page }) => {
    const p = await campoObrigatorioNoFormulario('Proposta')
    try {
      const dados = lerDados()
      const titulo = unico('Proposta com formulário')
      await page.goto('/propostas?novo=1')
      const modal = page.getByRole('dialog', { name: 'Nova proposta' })
      await modal.getByLabel('Título *').fill(titulo)
      await modal.getByLabel('Buscar cliente').fill(dados.clienteNome.slice(0, 8))
      await modal.getByRole('option', { name: dados.clienteNome }).click()
      await expect(modal.getByLabel('Validade')).toBeVisible()
      await modal.getByLabel('Validade').fill('2027-06-30')
      await modal.getByRole('button', { name: 'Criar e abrir' }).click()
      await expect(modal.getByRole('alert').filter({ hasText: 'Preencha o campo' })).toContainText(p.rotulo)

      await modal.getByLabel(p.rotulo).fill('PROP-5')
      await modal.getByRole('button', { name: 'Criar e abrir' }).click()
      await expect(toast(page, 'Proposta criada.')).toBeVisible()
      const id = await idPorFiltro('Propostas', `Titulo eq '${titulo}'`)
      expect(await valorDoCampo('Proposta', id, p.campoId)).toBe('PROP-5')

      await page.goto(`/propostas/${id}`)
      await page.getByRole('tab', { name: /Condições/ }).click()
      await page.getByLabel(p.rotulo).fill('PROP-6')
      await page.getByRole('button', { name: 'Salvar condições' }).click()
      await expect(toast(page, 'Condições salvas.')).toBeVisible()
      expect(await valorDoCampo('Proposta', id, p.campoId)).toBe('PROP-6')
    } finally { await desfazer(p) }
  })
})
