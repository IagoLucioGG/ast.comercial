import { describe, it, expect } from 'vitest'
import { CATEGORIAS, OUTRA_UNIDADE, UNIDADES, deInputData, numeroOuNulo, paraInputData, selecaoUnidade } from '../tiposProduto'

describe('unidade do produto', () => {
  it('oferece as unidades comuns e as categorias do cadastro', () => {
    expect(UNIDADES.map((u) => u.valor)).toEqual(['un', 'h', 'mês', 'ano', 'licença', 'usuário', 'kg', 'm', 'caixa'])
    expect(CATEGORIAS.map((c) => c.valor)).toEqual(['Produto', 'Servico', 'Assinatura'])
  })

  it('unidade da lista seleciona a própria opção', () => {
    expect(selecaoUnidade('h')).toBe('h')
    expect(selecaoUnidade(' caixa ')).toBe('caixa')
  })

  it('texto livre cai em "Outra…" e vazio fica sem seleção', () => {
    expect(selecaoUnidade('pacote')).toBe(OUTRA_UNIDADE)
    expect(selecaoUnidade('')).toBe('')
    expect(selecaoUnidade('   ')).toBe('')
    expect(selecaoUnidade(null)).toBe('')
    expect(selecaoUnidade(undefined)).toBe('')
  })
})

describe('conversões dos campos do cadastro de produto', () => {
  it('número vazio ou inválido vira nulo; zero continua zero', () => {
    expect(numeroOuNulo('')).toBeNull()
    expect(numeroOuNulo(null)).toBeNull()
    expect(numeroOuNulo(undefined)).toBeNull()
    expect(numeroOuNulo('abc')).toBeNull()
    expect(numeroOuNulo('12.5')).toBe(12.5)
    expect(numeroOuNulo(0)).toBe(0)
  })

  it('data do campo de vigência vai e volta sem mudar o dia', () => {
    expect(paraInputData('2027-03-15T00:00:00Z')).toBe('2027-03-15')
    expect(paraInputData(null)).toBe('')
    expect(deInputData('2027-03-15')).toBe('2027-03-15T00:00:00Z')
    expect(deInputData('')).toBeNull()
    expect(paraInputData(deInputData('2027-12-31'))).toBe('2027-12-31')
  })
})
