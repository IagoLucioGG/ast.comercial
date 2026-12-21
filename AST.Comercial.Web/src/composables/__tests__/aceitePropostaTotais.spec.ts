import { describe, expect, it } from 'vitest'
import { ref } from 'vue'
import { arredondar, formatarMoeda, registrarSimbolos, simboloMoeda, totalLinha, usePropostaTotais } from '../usePropostaTotais'
import { dinheiro, iniciaisDe, numeroProposta, situacaoVisual } from '@/components/aprovacoes/aprovacaoApi'

// Aceite de propostas: totais com desconto, frete e moeda; helpers da tela Aprovações.

describe('totais da proposta (itens e pagamento)', () => {
  it('total da linha aplica o desconto em % e limita entre 0 e 100', () => {
    expect(totalLinha({ Quantidade: 2, PrecoUnitario: 250, Desconto: 10 })).toBe(450)
    expect(totalLinha({ Quantidade: 3, PrecoUnitario: 100, Desconto: 150 })).toBe(0)
    expect(totalLinha({ Quantidade: 3, PrecoUnitario: 100, Desconto: -20 })).toBe(300)
    expect(totalLinha({})).toBe(0)
  })

  it('arredonda a 2 casas sem erro de ponto flutuante', () => {
    expect(arredondar(1.005)).toBe(1.01)
    expect(arredondar(Number.NaN)).toBe(0)
    expect(totalLinha({ Quantidade: 3, PrecoUnitario: 0.1, Desconto: 0 })).toBe(0.3)
  })

  it('total = soma dos itens menos desconto geral mais frete, e nunca fica negativo', () => {
    const linhas = ref([{ Quantidade: 2, PrecoUnitario: 500, Desconto: 10 }, { Quantidade: 1, PrecoUnitario: 100, Desconto: 0 }])
    const desconto = ref<number | null>(50)
    const frete = ref<number | null>(30)
    const t = usePropostaTotais(linhas, desconto, frete)
    expect(t.subtotal.value).toBe(1000)
    expect(t.total.value).toBe(980)
    desconto.value = 5000
    expect(t.total.value).toBe(0)
    desconto.value = null
    frete.value = null
    expect(t.total.value).toBe(1000)
  })
})

describe('moeda da proposta', () => {
  it('usa o símbolo cadastrado, o código quando não há símbolo e só o número sem moeda', () => {
    registrarSimbolos([{ Codigo: 'brl', Simbolo: 'R$' }, { Codigo: 'USD', Simbolo: 'US$' }])
    expect(simboloMoeda('BRL')).toBe('R$')
    expect(simboloMoeda('usd')).toBe('US$')
    expect(simboloMoeda('CHF')).toBe('CHF')
    expect(simboloMoeda(null)).toBe('')
    expect(formatarMoeda(1234.5, 'USD')).toBe('US$ 1.234,50')
    expect(formatarMoeda(1234.5, null)).toBe('1.234,50') // nunca assume R$
    expect(formatarMoeda(null, 'BRL')).toBe('R$ 0,00')
  })
})

describe('tela Aprovações (helpers)', () => {
  it('mostra o código da proposta, ou monta PRO-número-1 nas antigas', () => {
    expect(numeroProposta({ id: 9, numero: 252, codigo: 'DOC-12-2' })).toBe('DOC-12-2')
    expect(numeroProposta({ id: 9, numero: 252 })).toBe('PRO-252-1')
    expect(numeroProposta({ id: 9, numero: null })).toBe('PRO-9-1')
  })

  it('situação visual por estado da solicitação', () => {
    expect(situacaoVisual('Aprovada')).toEqual({ rotulo: 'Aprovada', tom: 'sucesso' })
    expect(situacaoVisual('Rejeitada')).toEqual({ rotulo: 'Rejeitada', tom: 'perigo' })
    expect(situacaoVisual('Cancelada').tom).toBe('neutro')
    expect(situacaoVisual('EmAndamento')).toEqual({ rotulo: 'Em andamento', tom: 'aviso' })
  })

  it('valor do resumo usa a moeda do registro e traço quando não há valor', () => {
    expect(dinheiro(null)).toBe('-')
    expect(dinheiro({ valor: null, moedaCodigo: 'BRL', moedaSimbolo: 'R$' })).toBe('-')
    expect(dinheiro({ valor: 7500, moedaCodigo: 'EUR', moedaSimbolo: '€' })).toBe('€ 7.500,00')
  })

  it('iniciais ignoram prefixo entre colchetes', () => {
    expect(iniciaisDe('[Demo] Carla Vendedora')).toBe('CV')
    expect(iniciaisDe('Admin')).toBe('A')
    expect(iniciaisDe(null)).toBe('?')
  })
})
