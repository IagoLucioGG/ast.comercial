import { expect, test, type Page } from '@playwright/test'
import { ADMIN, ESTADO_ADMIN, apiComo, itemMais, lerDados, ok, unico } from './apoio'

// Propostas P1: tipo (proposta/documento), código prefixo-número-revisão, destinatário, duplicar e numeração.

interface PropostaApi { Id: number; Tipo: string; Prefixo: string; Numero: number; Revisao: number; PessoaContatoId: number | null; ClienteId: number; Titulo: string }
interface Numeracao { tipo: string; prefixo: string; proximoNumero: number }

async function proposta(id: number) {
  const api = await apiComo(ADMIN)
  const p = await ok<PropostaApi>(await api.get(`/odata/Propostas(${id})`))
  await api.dispose()
  return p
}

const toast = (page: Page, texto: string) => page.getByRole('status').filter({ hasText: texto })

test.describe('Propostas: código, tipo e duplicar', () => {
  test.use({ storageState: ESTADO_ADMIN })
  test.describe.configure({ mode: 'serial' }) // o último teste mexe no prefixo de documentos

  test('cria documento com destinatário e mostra o código', async ({ page }) => {
    const dados = lerDados()
    const nomeContato = unico('Contato destinatário')
    const api = await apiComo(ADMIN)
    const contato = await ok<{ Id: number }>(await api.post('/odata/PessoasContato', { data: { Nome: nomeContato, ClienteId: dados.clienteId } }))
    await api.dispose()

    const titulo = unico('Contrato de serviço')
    await page.goto('/propostas?novo=1')
    const modal = page.getByRole('dialog', { name: 'Nova proposta' })
    await modal.getByLabel('Tipo').selectOption('Documento')
    await modal.getByLabel('Título *').fill(titulo)
    await modal.getByLabel('Buscar cliente').fill(dados.clienteNome.slice(0, 8))
    await modal.getByRole('option', { name: dados.clienteNome }).click()
    await modal.getByLabel('Destinatário (contato)').selectOption({ label: nomeContato })
    await modal.getByRole('button', { name: 'Criar e abrir' }).click()
    await expect(page).toHaveURL(/\/propostas\/\d+/)
    const id = Number(page.url().match(/\/propostas\/(\d+)/)![1])

    const p = await proposta(id)
    expect(p.Tipo).toBe('Documento')
    expect(p.Revisao).toBe(1)
    expect(p.PessoaContatoId).toBe(contato.Id)
    await expect(page.locator('.cabecalho .numero')).toHaveText(`${p.Prefixo}-${p.Numero}-1 · Documento`)
    // Documento não gera pedido.
    await expect(page.getByRole('button', { name: /Gerar pedido/ })).toHaveCount(0)
  })

  test('duplicar cria cópia com número novo', async ({ page }) => {
    const dados = lerDados()
    const api = await apiComo(ADMIN)
    const origem = await ok<PropostaApi>(await api.post('/odata/Propostas', { data: { Titulo: unico('Proposta original'), ClienteId: dados.clienteId } }))
    await api.dispose()

    await page.goto(`/propostas/${origem.Id}`)
    await expect(page.locator('.cabecalho .numero')).toHaveText(`${origem.Prefixo}-${origem.Numero}-1`)
    await (await itemMais(page, 'Duplicar')).click()
    await expect(toast(page, 'Cópia criada:')).toBeVisible()
    await expect(page).not.toHaveURL(new RegExp(`/propostas/${origem.Id}$`))
    const idCopia = Number(page.url().match(/\/propostas\/(\d+)/)![1])

    const copia = await proposta(idCopia)
    expect(copia.Titulo).toBe(`Cópia de ${origem.Titulo}`)
    expect(copia.Tipo).toBe('Proposta')
    expect(copia.Numero).toBeGreaterThan(origem.Numero)
    await expect(page.locator('.cabecalho .numero')).toHaveText(`${copia.Prefixo}-${copia.Numero}-1`)
  })

  test('admin muda o prefixo de documentos em Configurações', async ({ page }) => {
    const api = await apiComo(ADMIN)
    const antes = (await ok<Numeracao[]>(await api.get('/api/numeracao-propostas'))).find((n) => n.tipo === 'Documento')!
    try {
      await page.goto('/admin/numeracao-propostas')
      const form = page.getByRole('form', { name: 'Numeração de propostas' })
      const documentos = form.getByRole('group', { name: /Numeração de Documentos/ })
      await documentos.getByLabel('Prefixo').fill('CTR')
      await expect(documentos.getByText(`A próxima será CTR-${antes.proximoNumero}-1`)).toBeVisible()
      // Um só Salvar para os dois tipos.
      await expect(form.getByRole('button', { name: 'Salvar' })).toHaveCount(1)
      await form.getByRole('button', { name: 'Salvar' }).click()
      await expect(toast(page, 'Numeração salva.')).toBeVisible()

      const dados = lerDados()
      const doc = await ok<PropostaApi>(await api.post('/odata/Propostas', { data: { Titulo: unico('Doc CTR'), ClienteId: dados.clienteId, Tipo: 'Documento' } }))
      expect(doc.Prefixo).toBe('CTR')
    } finally {
      const atual = (await ok<Numeracao[]>(await api.get('/api/numeracao-propostas'))).find((n) => n.tipo === 'Documento')!
      await api.put('/api/numeracao-propostas', { data: { tipo: 'Documento', prefixo: antes.prefixo, proximoNumero: atual.proximoNumero } })
      await api.dispose()
    }
  })
})
