import { describe, expect, it } from 'vitest'
import { formatarValor, simplificarRotulos, tipoDeDesenho } from '../relatoriosApi'

describe('simplificarRotulos', () => {
  it('remove o prefixo quando todos compartilham o mesmo', () => {
    expect(simplificarRotulos(['Funil A › Prospecção', 'Funil A › Proposta'])).toEqual(['Prospecção', 'Proposta'])
  })
  it('mantém quando os prefixos diferem ou faltam', () => {
    const mistos = ['Funil A › Prospecção', 'Funil B › Proposta']
    expect(simplificarRotulos(mistos)).toEqual(mistos)
    expect(simplificarRotulos(['Funil A › X', 'Sem prefixo'])).toEqual(['Funil A › X', 'Sem prefixo'])
  })
})

describe('tipoDeDesenho', () => {
  it('linha com menos de 3 pontos vira barras', () => {
    expect(tipoDeDesenho('Linhas', 1)).toBe('Barras')
    expect(tipoDeDesenho('Linhas', 3)).toBe('Linhas')
    expect(tipoDeDesenho('Pizza', 1)).toBe('Pizza')
  })
})

describe('formatarValor', () => {
  it('usa R$ quando monetário sem moeda', () => {
    expect(formatarValor(1000, { agregacao: 'Soma', monetario: true }, null).replace(/\s/g, ' ')).toBe('R$ 1.000,00')
  })
})
