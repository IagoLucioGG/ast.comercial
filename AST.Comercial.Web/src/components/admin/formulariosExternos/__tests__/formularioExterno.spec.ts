import { describe, expect, it } from 'vitest'
import { codigoIframe, linkPublico, montarValores, mover, respostaVazia, urlRedirecionamentoSegura } from '../formularioExterno'

describe('linkPublico', () => {
  it('usa o endereço configurado e tira a barra final', () => {
    expect(linkPublico('abc_DEF-123', 'https://crm.exemplo.com/', 'http://localhost')).toBe('https://crm.exemplo.com/f/abc_DEF-123')
  })
  it('sem endereço configurado usa a origem do navegador', () => {
    expect(linkPublico('tok', null, 'http://localhost:5173')).toBe('http://localhost:5173/f/tok')
  })
})

describe('codigoIframe', () => {
  it('monta o iframe e protege o título', () => {
    const c = codigoIframe('https://x.com/f/t', 'Fale "conosco" <já>')
    expect(c).toContain('src="https://x.com/f/t"')
    expect(c).toContain('title="Fale &quot;conosco&quot; &lt;já&gt;"')
    expect(c.startsWith('<iframe')).toBe(true)
    expect(c.endsWith('</iframe>')).toBe(true)
  })
})

describe('montarValores', () => {
  it('descarta vazios, apara textos e mantém falso e zero', () => {
    expect(montarValores({ a: '  oi  ', b: '', c: '   ', d: null, e: undefined, f: [], g: false, h: 0, i: [1, 2] }))
      .toEqual({ a: 'oi', g: false, h: 0, i: [1, 2] })
  })
  it('respostaVazia', () => {
    expect(respostaVazia('')).toBe(true)
    expect(respostaVazia(false)).toBe(false)
    expect(respostaVazia(0)).toBe(false)
  })
})

describe('mover', () => {
  it('troca de posição sem alterar a lista original', () => {
    const l = ['a', 'b', 'c']
    expect(mover(l, 2, 0)).toEqual(['c', 'a', 'b'])
    expect(l).toEqual(['a', 'b', 'c'])
  })
  it('ignora posição fora da lista', () => {
    expect(mover(['a', 'b'], 0, -1)).toEqual(['a', 'b'])
    expect(mover(['a', 'b'], 1, 2)).toEqual(['a', 'b'])
  })
})

describe('urlRedirecionamentoSegura', () => {
  it('aceita só http e https', () => {
    expect(urlRedirecionamentoSegura('https://site.com/obrigado')).toBe('https://site.com/obrigado')
    expect(urlRedirecionamentoSegura('javascript:alert(1)')).toBeNull()
    expect(urlRedirecionamentoSegura('data:text/html,x')).toBeNull()
    expect(urlRedirecionamentoSegura('não é url')).toBeNull()
    expect(urlRedirecionamentoSegura(null)).toBeNull()
  })
})
