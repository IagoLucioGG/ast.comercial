import { describe, expect, it } from 'vitest'
import { ref } from 'vue'
import { arredondar, formatarMoeda, registrarSimbolos, totalLinha, usePropostaTotais } from '../usePropostaTotais'
import { compararMoedas, extrairLista, formatarValor, iniciais, lerCampo, literalOData, nomeSemPrefixo } from '../useFunilFormato'
import { campo, formatarData, formatarValorMoeda, inicialDe, lista, lit } from '../useEntidadeDetalhe'
import { filtroResponsaveis } from '../useFunilKanban'

// Intl usa espaço não separável entre símbolo e número em alguns formatos.
const sem = (s: string) => s.replace(/\u00a0|\u202f/g, ' ')

describe('totais da proposta (mesma regra do servidor)', () => {
  it('arredonda sem erro de ponto flutuante', () => {
    expect(arredondar(1.005)).toBe(1.01)
    expect(arredondar(Number.NaN)).toBe(0)
  })

  it('total da linha com desconto limitado a 0..100', () => {
    expect(totalLinha({ Quantidade: 2, PrecoUnitario: 100, Desconto: 10 })).toBe(180)
    expect(totalLinha({ Quantidade: 1, PrecoUnitario: 50, Desconto: 150 })).toBe(0)
    expect(totalLinha({ Quantidade: 1, PrecoUnitario: 50, Desconto: -5 })).toBe(50)
    expect(totalLinha({})).toBe(0)
  })

  it('subtotal − desconto + frete, nunca negativo', () => {
    const linhas = ref([{ Quantidade: 2, PrecoUnitario: 100, Desconto: 10 }, { Quantidade: 1, PrecoUnitario: 99.99 }])
    const desconto = ref<number | null>(30)
    const frete = ref<number | null>(50)
    const t = usePropostaTotais(linhas, desconto, frete)
    expect(t.subtotal.value).toBe(279.99)
    expect(t.total.value).toBe(299.99)

    desconto.value = 10000
    expect(t.total.value).toBe(0)
  })

  it('formata na moeda da proposta e nunca assume R$', () => {
    expect(formatarMoeda(1234.5)).toBe('1.234,50')
    registrarSimbolos([{ Codigo: 'BRL', Simbolo: 'R$' }])
    expect(formatarMoeda(1234.5, 'brl')).toBe('R$ 1.234,50')
    expect(sem(formatarMoeda(10, 'EUR'))).toContain('10,00')
    expect(formatarMoeda(10, 'XYZW')).toBe('XYZW 10,00')
  })
})

describe('formatação do funil', () => {
  it('valor com símbolo ou código da moeda', () => {
    expect(formatarValor(1500, { id: 1, codigo: 'BRL', simbolo: 'R$' })).toBe('R$ 1.500,00')
    expect(formatarValor(null, { id: 2, codigo: 'USD' })).toBe('USD 0,00')
  })

  it('BRL primeiro, depois por código', () => {
    const lista = [{ id: 3, codigo: 'USD' }, { id: 2, codigo: 'EUR' }, { id: 1, codigo: 'BRL' }].sort(compararMoedas)
    expect(lista.map((m) => m.codigo)).toEqual(['BRL', 'EUR', 'USD'])
  })

  it('iniciais e nomes sem prefixo [Demo]', () => {
    expect(iniciais('[Demo] Carla Souza Lima')).toBe('CL')
    expect(iniciais('  ')).toBe('?')
    expect(nomeSemPrefixo('[Demo] Carla')).toBe('Carla')
    expect(inicialDe('[Demo] wania')).toBe('W')
  })

  it('lê PascalCase ou camelCase e listas com ou sem value', () => {
    expect(lerCampo({ titulo: 'x' }, 'Titulo')).toBe('x')
    expect(campo({ Titulo: 'y' }, 'Titulo')).toBe('y')
    expect(extrairLista({ value: [1, 2] })).toEqual([1, 2])
    expect(lista([3])).toEqual([3])
    expect(extrairLista(null)).toEqual([])
  })

  it('escapa aspas para o $filter', () => {
    expect(literalOData("D'Ávila")).toBe("D''Ávila")
    expect(lit("o'")).toBe("o''")
  })

  it('filtro de responsáveis', () => {
    expect(filtroResponsaveis(null)).toBe('')
    expect(filtroResponsaveis([])).toBe('ResponsavelId eq -1')
    expect(filtroResponsaveis([1, 2])).toBe('(ResponsavelId eq 1 or ResponsavelId eq 2)')
  })
})

describe('datas de detalhe', () => {
  it('data sem hora não recua um dia por causa do fuso', () => {
    expect(formatarData('2026-03-01T00:00:00Z')).toBe('01/03/2026')
    expect(formatarData('2026-03-01')).toBe('01/03/2026')
    expect(formatarData('')).toBe('-')
    expect(formatarData('lixo')).toBe('-')
  })

  it('valor com símbolo', () => {
    expect(formatarValorMoeda(72700, 'R$')).toBe('R$ 72.700,00')
  })
})
