import { describe, expect, it } from 'vitest'
import {
  CAMPOS_CARD_PADRAO, CAMPOS_CARD_SISTEMA, MAX_CAMPOS_CARD, cardPadrao, idDoCampoCard, idsCamposPersonalizados, mesmosCamposCard, normalizarCamposCard,
} from '../camposCard'
import { MAX_IDS_FILTRO, filtroPorIds } from '../useNegociosNaoLidos'

describe('campos do card do kanban', () => {
  it('o padrão tem os seis campos do card de antes e todos existem no catálogo', () => {
    expect(CAMPOS_CARD_PADRAO).toEqual(['cliente', 'responsavel', 'saude', 'valor', 'diasEtapa', 'etiquetas'])
    expect(CAMPOS_CARD_PADRAO.length).toBeLessThanOrEqual(MAX_CAMPOS_CARD)
    const chaves = CAMPOS_CARD_SISTEMA.map((c) => c.chave)
    for (const c of CAMPOS_CARD_PADRAO) expect(chaves).toContain(c)
  })

  it('lista vazia ou ausente usa o card padrão', () => {
    expect(cardPadrao([])).toBe(true)
    expect(cardPadrao(undefined)).toBe(true)
    expect(cardPadrao(['valor'])).toBe(false)
  })

  it('lê o id do campo personalizado', () => {
    expect(idDoCampoCard('campo:12')).toBe(12)
    expect(idDoCampoCard('campo:abc')).toBeNull()
    expect(idDoCampoCard('campo:0')).toBeNull()
    expect(idDoCampoCard('valor')).toBeNull()
    expect(idsCamposPersonalizados(['valor', 'campo:3', 'campo:9'])).toEqual([3, 9])
  })

  it('normaliza: sem repetidos nem vazios, no máximo seis', () => {
    expect(normalizarCamposCard([' valor ', 'valor', '', 'cliente'])).toEqual(['valor', 'cliente'])
    expect(normalizarCamposCard(['a', 'b', 'c', 'd', 'e', 'f', 'g'])).toHaveLength(MAX_CAMPOS_CARD)
  })

  it('compara a ordem', () => {
    expect(mesmosCamposCard(['a', 'b'], ['a', 'b'])).toBe(true)
    expect(mesmosCamposCard(['a', 'b'], ['b', 'a'])).toBe(false)
  })
})

describe('filtro "Com novidades"', () => {
  it('monta o filtro por ids e não acha nada com a lista vazia', () => {
    expect(filtroPorIds([3, 5])).toBe('Id in (3,5)')
    expect(filtroPorIds([])).toBe('Id eq -1')
  })

  it('limita os ids para a URL não estourar', () => {
    const muitos = Array.from({ length: MAX_IDS_FILTRO + 50 }, (_, i) => i + 1)
    expect(filtroPorIds(muitos).split(',')).toHaveLength(MAX_IDS_FILTRO)
  })
})
