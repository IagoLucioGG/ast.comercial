import { describe, expect, it } from 'vitest'
import { novaData } from '../reagendarAtividade'
import { haQuanto } from '../resumoClientes'

// 19/12/2026 15:00 no horário local da máquina de teste.
const agora = new Date(2026, 11, 19, 15, 0)

describe('novaData (reagendar)', () => {
  it('conta a partir de hoje e mantém a hora da atividade', () => {
    const venceu = new Date(2026, 11, 3, 14, 30).toISOString()
    expect(novaData('amanha', venceu, agora)).toEqual(new Date(2026, 11, 20, 14, 30))
    expect(novaData('semana', venceu, agora)).toEqual(new Date(2026, 11, 26, 14, 30))
  })

  it('sem hora (ou sem data) marca às 9h', () => {
    expect(novaData('amanha', new Date(2026, 11, 3).toISOString(), agora)).toEqual(new Date(2026, 11, 20, 9, 0))
    expect(novaData('amanha', null, agora)).toEqual(new Date(2026, 11, 20, 9, 0))
  })
})

describe('haQuanto (última atividade)', () => {
  it('fala em dias e depois em meses', () => {
    expect(haQuanto(new Date(2026, 11, 19, 8).toISOString(), agora)).toBe('hoje')
    expect(haQuanto(new Date(2026, 11, 18, 23).toISOString(), agora)).toBe('ontem')
    expect(haQuanto(new Date(2026, 11, 9).toISOString(), agora)).toBe('há 10 dias')
    expect(haQuanto(new Date(2026, 6, 1).toISOString(), agora)).toBe('há 6 meses')
    expect(haQuanto(null, agora)).toBe('')
  })
})
