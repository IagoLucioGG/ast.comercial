import { describe, expect, it } from 'vitest'
import { aplicarMascara, confereMascara, exemploMascara } from '../mascaraCampo'

describe('aplicarMascara', () => {
  it('insere os literais conforme o usuário digita', () => {
    expect(aplicarMascara('AAA-9999', 'a')).toBe('a')
    expect(aplicarMascara('AAA-9999', 'abc')).toBe('abc')
    expect(aplicarMascara('AAA-9999', 'abc1')).toBe('abc-1')
    expect(aplicarMascara('AAA-9999', 'abc1234')).toBe('abc-1234')
  })

  it('aceita o literal digitado pelo usuário sem duplicar', () => {
    expect(aplicarMascara('AAA-9999', 'abc-')).toBe('abc-')
    expect(aplicarMascara('AAA-9999', 'abc-12')).toBe('abc-12')
  })

  it('descarta o que não cabe na posição e o que passa do tamanho', () => {
    expect(aplicarMascara('AAA-9999', '1a2b3c')).toBe('abc')
    expect(aplicarMascara('AAA-9999', 'abc-12x3456789')).toBe('abc-1234')
    expect(aplicarMascara('99/99', '1a2b3c4')).toBe('12/34')
  })

  it('# vale como dígito e * como qualquer caractere', () => {
    expect(aplicarMascara('###', '1a2b3')).toBe('123')
    expect(aplicarMascara('*-9', 'x7')).toBe('x-7')
  })

  it('ao apagar, tira o literal solto no fim', () => {
    expect(aplicarMascara('AAA-9999', 'abc-', true)).toBe('abc')
    expect(aplicarMascara('AAA-9999', 'abc-1', true)).toBe('abc-1')
    expect(aplicarMascara('(99) 9999', '(1', true)).toBe('(1')
  })

  it('texto vazio continua vazio', () => {
    expect(aplicarMascara('AAA-9999', '')).toBe('')
  })
})

describe('confereMascara', () => {
  it('exige o tamanho e a classe de cada posição', () => {
    expect(confereMascara('AAA-9999', 'ABC-1234')).toBe(true)
    expect(confereMascara('AAA-9999', 'ABC-123')).toBe(false)
    expect(confereMascara('AAA-9999', 'AB1-1234')).toBe(false)
    expect(confereMascara('AAA-9999', 'ABC 1234')).toBe(false)
  })
})

describe('exemploMascara', () => {
  it('troca as posições por um exemplo', () => {
    expect(exemploMascara('AAA-9999')).toBe('AAA-0000')
    expect(exemploMascara('*#')).toBe('X0')
  })
})
