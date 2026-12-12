import { describe, expect, it } from 'vitest'
import { ehReferencia, mesmoValor, paraEnvio } from '../useValoresCampo'

describe('valores de campo personalizado', () => {
  it('lista de múltipla escolha compara sem considerar a ordem', () => {
    expect(mesmoValor([1, 2], [2, 1])).toBe(true)
    expect(mesmoValor([1, 2], [1])).toBe(false)
    expect(mesmoValor([], null)).toBe(true)
    expect(mesmoValor([3], null)).toBe(false)
  })

  it('referência compara pelo id e vai ao servidor só com o id', () => {
    const ref = { id: 7, nome: 'ACME' }
    expect(ehReferencia(ref)).toBe(true)
    expect(ehReferencia([7])).toBe(false)
    expect(mesmoValor(ref, { id: 7, nome: 'Outro nome' })).toBe(true)
    expect(mesmoValor(ref, null)).toBe(false)
    expect(paraEnvio(ref)).toBe(7)
    expect(paraEnvio([1, 2])).toEqual([1, 2])
  })

  it('valores simples comparam como texto', () => {
    expect(mesmoValor(10, '10')).toBe(true)
    expect(mesmoValor('', null)).toBe(true)
    expect(mesmoValor(true, 'false')).toBe(false)
  })
})
