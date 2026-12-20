import { describe, it, expect } from 'vitest'
import { escolhaInicial, exigeEscolha, partesDaEscolha, partesFixas, validarEscolha, type Kit } from '../useKitProduto'

const parte = (id: number, grupoId: number | null, opcional = false, nome = `P${id}`) =>
  ({ id, grupoId, produtoId: id + 100, nome, codigo: null, preco: 10, quantidade: 1, opcional, ordem: id })

const kit: Kit = {
  produtoId: 1, ehKit: true, precoPelasPartes: false,
  grupos: [{ id: 1, nome: 'Cor', apenasUm: true, ordem: 0 }],
  partes: [parte(1, null), parte(2, null, true), parte(3, 1), parte(4, 1), parte(5, 1)],
}

describe('kit de produto', () => {
  it('partes fixas ficam fora do grupo "apenas um" e das opcionais', () => {
    expect(partesFixas(kit).map((p) => p.id)).toEqual([1])
  })

  it('exige escolha com grupo "apenas um" ou parte opcional, e só então', () => {
    expect(exigeEscolha(kit)).toBe(true)
    expect(exigeEscolha({ ...kit, grupos: [], partes: [parte(1, null)] })).toBe(false)
    expect(exigeEscolha({ ...kit, grupos: [], partes: [parte(1, null), parte(2, null, true)] })).toBe(true)
  })

  it('escolha inicial leva as fixas e a primeira de cada grupo "apenas um"', () => {
    expect(escolhaInicial(kit)).toEqual([1, 3])
  })

  it('valida uma parte por grupo "apenas um"', () => {
    expect(validarEscolha(kit, [1])).toContain('Cor')
    expect(validarEscolha(kit, [3, 4])).toContain('só uma')
    expect(validarEscolha(kit, [4])).toBeNull()
  })

  it('o item guarda as fixas, a opcional marcada e a cor escolhida', () => {
    expect(partesDaEscolha(kit, [5]).map((p) => p.id)).toEqual([1, 5])
    expect(partesDaEscolha(kit, [2, 3]).map((p) => p.id)).toEqual([1, 2, 3])
  })
})
