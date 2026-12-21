import { describe, expect, it } from 'vitest'
import { compararRevisoes, type LadoRevisao } from '../compararRevisoes'
import type { ItemProposta } from '@/composables/usePropostaApi'

let seq = 1
const item = (x: Partial<ItemProposta>): ItemProposta => ({ Id: seq++, PropostaId: 1, Ordem: 0, Quantidade: 1, PrecoUnitario: 100, Desconto: 0, Total: 100, ...x })
const lado = (x: Partial<LadoRevisao> = {}): LadoRevisao => ({
  proposta: { Id: 1, Titulo: 'Implantação', Valor: 100, FormaPagamento: 'Boleto', DataExpiracao: '2027-01-31T00:00:00Z' },
  itens: [], parcelas: [], ...x,
})

describe('compararRevisoes', () => {
  it('revisões iguais não têm diferença', () => {
    const itens = [item({ ProdutoId: 7, ProdutoNome: 'Licença' })]
    const r = compararRevisoes(lado({ itens }), lado({ itens: itens.map((i) => ({ ...i, Id: i.Id + 1000 })) }))
    expect(r.iguais).toBe(true)
  })

  it('mostra condições alteradas com antes e depois', () => {
    const b = lado()
    b.proposta = { ...b.proposta, Valor: 90, FormaPagamento: 'Pix', DataExpiracao: '2027-02-15T00:00:00Z', Observacoes: '  ' }
    const r = compararRevisoes(lado(), b)
    expect(r.campos).toEqual([
      { rotulo: 'Valor total', antes: '100,00', depois: '90,00' },
      { rotulo: 'Forma de pagamento', antes: 'Boleto', depois: 'Pix' },
      { rotulo: 'Validade', antes: '31/01/2027', depois: '15/02/2027' },
    ])
  })

  it('casa itens pelo produto e aponta incluídos, removidos e alterados', () => {
    const antes = lado({ itens: [
      item({ ProdutoId: 1, ProdutoNome: 'Licença', Quantidade: 2, Total: 200 }),
      item({ ProdutoNome: 'Treinamento', Ordem: 1 }),
    ] })
    const depois = lado({ itens: [
      item({ ProdutoId: 1, ProdutoNome: 'Licença', Quantidade: 3, Desconto: 10, Total: 270 }),
      item({ ProdutoNome: 'Suporte', Ordem: 1 }),
    ] })
    const r = compararRevisoes(antes, depois)
    expect(r.itens).toEqual([
      { situacao: 'alterado', descricao: 'Licença', mudancas: ['Quantidade: 2 → 3', 'Desconto: 0% → 10%', 'Total: 200,00 → 270,00'] },
      { situacao: 'removido', descricao: 'Treinamento', mudancas: [] },
      { situacao: 'incluido', descricao: 'Suporte', mudancas: [] },
    ])
  })

  it('produto repetido casa na ordem: um a mais é incluído', () => {
    const antes = lado({ itens: [item({ ProdutoId: 5, ProdutoNome: 'Hora técnica' })] })
    const depois = lado({ itens: [item({ ProdutoId: 5, ProdutoNome: 'Hora técnica' }), item({ ProdutoId: 5, ProdutoNome: 'Hora técnica', Ordem: 1 })] })
    expect(compararRevisoes(antes, depois).itens).toEqual([{ situacao: 'incluido', descricao: 'Hora técnica', mudancas: [] }])
  })

  it('compara parcelas pelo número', () => {
    const antes = lado({ parcelas: [{ Id: 1, PropostaId: 1, Numero: 1, Valor: 50, DataVencimento: '2027-01-10' }, { Id: 2, PropostaId: 1, Numero: 2, Valor: 50, DataVencimento: '2027-02-10' }] })
    const depois = lado({ parcelas: [{ Id: 3, PropostaId: 1, Numero: 1, Valor: 100, DataVencimento: '2027-01-10' }] })
    expect(compararRevisoes(antes, depois).parcelas).toEqual([
      { numero: 1, antes: '50,00 em 10/01/2027', depois: '100,00 em 10/01/2027' },
      { numero: 2, antes: '50,00 em 10/02/2027', depois: '—' },
    ])
  })

  it('usa o formatador de moeda recebido', () => {
    const b = lado()
    b.proposta = { ...b.proposta, Valor: 1500 }
    const r = compararRevisoes(lado(), b, (v) => `R$ ${v}`)
    expect(r.campos[0]).toEqual({ rotulo: 'Valor total', antes: 'R$ 100', depois: 'R$ 1500' })
  })
})
