import { describe, expect, it } from 'vitest'
import { ehArquivos, ehMultiplo, ehReferencia, formatarTamanho, mesmoValor, paraEnvio, rotaArquivos, temFiltroItens } from '../useValoresCampo'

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

  it('vários valores e anexos comparam como lista; anexo vai ao servidor com os ids', () => {
    expect(mesmoValor(['a@x.com', 'b@x.com'], ['b@x.com', 'a@x.com'])).toBe(true)
    expect(mesmoValor(['a@x.com'], ['a@x.com', 'b@x.com'])).toBe(false)
    const arquivos = [{ id: 3, nome: 'a.pdf', tamanho: 10, tipo: 'application/pdf' }]
    expect(ehArquivos(arquivos)).toBe(true)
    expect(ehArquivos([1, 2])).toBe(false)
    expect(mesmoValor(arquivos, [{ ...arquivos[0]!, nome: 'outro.pdf' }])).toBe(true)
    expect(paraEnvio(arquivos)).toEqual([3])
  })

  it('identifica campo de vários valores e campo com filtro de itens', () => {
    const base = { Id: 1, Nome: 'x', Chave: 'Negocio_X', Nativo: false, Obrigatorio: false }
    expect(ehMultiplo({ ...base, Tipo: 'Email', PermiteMultiplosValores: true })).toBe(true)
    expect(ehMultiplo({ ...base, Tipo: 'Data', PermiteMultiplosValores: true })).toBe(false)
    expect(ehMultiplo({ ...base, Tipo: 'Texto' })).toBe(false)
    expect(temFiltroItens({ ...base, Tipo: 'Referencia', FormulaFiltroItens: '$item.Ativo' })).toBe(true)
    expect(temFiltroItens({ ...base, Tipo: 'Lista', FiltroItens: '[]' })).toBe(false)
    expect(rotaArquivos('Negocio', 5, 9, 2)).toBe('/api/valores-campo/Negocio/5/9/arquivos/2')
    expect(formatarTamanho(1536)).toBe('2 KB')
  })

  it('valores simples comparam como texto', () => {
    expect(mesmoValor(10, '10')).toBe(true)
    expect(mesmoValor('', null)).toBe(true)
    expect(mesmoValor(true, 'false')).toBe(false)
  })
})
