import { describe, expect, it } from 'vitest'
import { avisosDeCores, clarear, contraste, corTexto, escurecer, luminancia, normalizarCor, variaveisDaMarca } from '../marca'

describe('marca: cores', () => {
  it('normaliza #RGB, #RRGGBB e sem #; recusa o que não é cor', () => {
    expect(normalizarCor('#FFF')).toBe('#ffffff')
    expect(normalizarCor('1F4FD8')).toBe('#1f4fd8')
    expect(normalizarCor('  #1f4fd8 ')).toBe('#1f4fd8')
    for (const ruim of ['vermelho', '#12345', '#gggggg', 'rgb(1,2,3)', '', null, undefined]) expect(normalizarCor(ruim)).toBeNull()
  })

  it('calcula o contraste pela fórmula do WCAG (igual ao servidor)', () => {
    expect(contraste('#000000', '#ffffff')).toBeCloseTo(21, 1)
    expect(contraste('#336699', '#336699')).toBeCloseTo(1, 3)
    expect(luminancia('#ffffff')).toBeCloseTo(1, 5)
    expect(corTexto('#13214a')).toBe('#ffffff')
    expect(corTexto('#fde68a')).toBe('#111827')
  })

  it('avisa quando a cor de destaque fica ilegível sobre o branco ou quando as duas se confundem', () => {
    expect(avisosDeCores('#13214a', '#1f4fd8')).toEqual([])
    const claro = avisosDeCores('#13214a', '#ffe066')
    expect(claro).toHaveLength(1)
    expect(claro[0]).toContain('contraste')
    expect(avisosDeCores('#1f4fd8', '#1f50d8')[0]).toContain('muito parecidas')
    expect(avisosDeCores(null, null)).toEqual([])
  })

  it('gera as variações claras e escuras', () => {
    const base = '#1f4fd8'
    expect(luminancia(clarear(base, 0.9))).toBeGreaterThan(luminancia(base))
    expect(luminancia(escurecer(base, 0.12))).toBeLessThan(luminancia(base))
    expect(clarear(base, 1)).toBe('#ffffff')
    expect(escurecer(base, 1)).toBe('#000000')
  })
})

describe('marca: variáveis CSS', () => {
  it('sem cor configurada não muda nada na aparência padrão', () => {
    expect(variaveisDaMarca(null, null)).toEqual({})
    expect(variaveisDaMarca('invalida', '')).toEqual({})
  })

  it('destaque vira a família --accent e principal vira o menu lateral', () => {
    const v = variaveisDaMarca('#13214a', '#0f766e')
    expect(v['--accent']).toBe('#0f766e')
    expect(v['--sidebar-ativo']).toBe('#0f766e')
    expect(v['--accent-contrast']).toBe('#ffffff')
    expect(v['--accent-hover']).toBe(escurecer('#0f766e', 0.12))
    expect(v['--accent-soft']).toBe(clarear('#0f766e', 0.9))
    expect(v['--sidebar-bg']).toBe('#13214a')
  })

  it('menu lateral claro troca o texto para tons escuros', () => {
    const v = variaveisDaMarca('#f3f4f6', null)
    expect(luminancia(v['--sidebar-text']!)).toBeLessThan(0.2)
    expect(v['--accent']).toBeUndefined()
  })
})
