import { describe, expect, it } from 'vitest'
import { literal, montarFiltroOData, parsearFiltroParaCondicoes, type Condicao } from '../filtroOData'

let seq = 0
const c = (caminho: string, operador: string, valor: string): Condicao => ({ id: ++seq, caminho, label: caminho, operador, valor, tipoValor: 'string' })
const ida = () => ++seq

describe('literal', () => {
  it('dobra aspas simples', () => {
    expect(literal("D'Ávila")).toBe("'D''Ávila'")
  })
})

describe('montarFiltroOData', () => {
  it('sem condição preenchida devolve null', () => {
    expect(montarFiltroOData([])).toBeNull()
    expect(montarFiltroOData([c('Nome', 'eq', '')])).toBeNull()
  })

  it('une condições com and', () => {
    expect(montarFiltroOData([c('Cidade', 'eq', 'Recife'), c('Nome', 'contains', 'Pão')]))
      .toBe("Cidade eq 'Recife' and contains(Nome,'Pão')")
  })

  it('operador in vira grupo com or', () => {
    expect(montarFiltroOData([c('StatusId', 'in', '1,2')])).toBe("(StatusId eq '1' or StatusId eq '2')")
    expect(montarFiltroOData([c('StatusId', 'in', '3')])).toBe("StatusId eq '3'")
  })

  it('escapa aspas do valor (antes quebrava o $filter e abria injeção na consulta)', () => {
    expect(montarFiltroOData([c('Nome', 'eq', "x' or 1 eq 1 or Nome eq 'y")]))
      .toBe("Nome eq 'x'' or 1 eq 1 or Nome eq ''y'")
  })
})

describe('parsearFiltroParaCondicoes', () => {
  it('lê de volta o que montarFiltroOData gerou', () => {
    const origem = [c('Cidade', 'eq', "Santa Bárbara d'Oeste"), c('Nome', 'contains', 'Mercado and Cia'), c('StatusId', 'in', '1,2'), c('Valor', 'ge', '100')]
    const lido = parsearFiltroParaCondicoes(montarFiltroOData(origem)!, ida)

    expect(lido.map(({ caminho, operador, valor }) => ({ caminho, operador, valor }))).toEqual(
      origem.map(({ caminho, operador, valor }) => ({ caminho, operador, valor })),
    )
  })

  it('ignora o que não reconhece', () => {
    expect(parsearFiltroParaCondicoes('year(CriadoEm) eq 2026', ida)).toEqual([])
    expect(parsearFiltroParaCondicoes('', ida)).toEqual([])
  })
})
