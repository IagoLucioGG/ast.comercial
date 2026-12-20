import { describe, expect, it } from 'vitest'
import { descreverMeta, formatarValor, lerFiltrosMeta } from '../tipos'

describe('metas personalizadas', () => {
  it('descreve a meta personalizada pela agregação e pela entidade', () => {
    expect(descreverMeta({ metrica: 'Personalizada', entidade: 'Negocio', agregacao: 'Soma' })).toBe('Soma de negócios')
    expect(descreverMeta({ metrica: 'Personalizada', entidade: 'Atividade', agregacao: 'Media' })).toBe('Média de atividades')
    expect(descreverMeta({ metrica: 'Personalizada', entidade: 'Cliente', agregacao: 'Contagem' })).toBe('Contagem de clientes')
  })

  it('mantém o rótulo das métricas fixas', () => {
    expect(descreverMeta({ metrica: 'ValorGanho', entidade: null, agregacao: null })).toBe('Valor ganho')
  })

  it('formata como moeda só a personalizada que tem moeda', () => {
    const base = { moedaSimbolo: 'R$', moedaCodigo: 'BRL' }
    expect(formatarValor(1500, { ...base, metrica: 'Personalizada', moedaId: 1 })).toBe('R$ 1.500,00')
    expect(formatarValor(12, { ...base, metrica: 'Personalizada', moedaId: null })).toBe('12')
    expect(formatarValor(1500, { ...base, metrica: 'ValorGanho' })).toBe('R$ 1.500,00')
  })

  it('lê os filtros gravados e ignora JSON inválido', () => {
    expect(lerFiltrosMeta('[{"campo":"Funil","operador":"eq","valor":3}]')).toEqual([{ campo: 'Funil', operador: 'eq', valor: 3 }])
    expect(lerFiltrosMeta('não é json')).toEqual([])
    expect(lerFiltrosMeta(null)).toEqual([])
  })
})
