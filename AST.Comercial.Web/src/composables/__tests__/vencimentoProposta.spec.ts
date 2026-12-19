import { describe, expect, it } from 'vitest'
import { haQuantosDias, vencimentoProposta } from '../usePropostaApi'

// 19/12/2026 17:24 em Brasília (UTC-3).
const agora = new Date('2026-12-19T20:24:00Z')

describe('vencimentoProposta', () => {
  it('conta dias de calendário em Brasília, não horas arredondadas', () => {
    // Validade 21/12 às 00:00 de Brasília: faltam 2 dias de calendário (antes mostrava 3).
    expect(vencimentoProposta('2026-12-21T03:00:00Z', agora)).toEqual({ texto: 'Vence em 2 dias', tom: 'aviso' })
    expect(vencimentoProposta('2026-12-20T15:00:00Z', agora)?.texto).toBe('Vence amanhã')
    // 23:30 de hoje em Brasília ainda é hoje (mesmo já sendo amanhã em UTC).
    expect(vencimentoProposta('2026-12-20T02:30:00Z', agora)?.texto).toBe('Vence hoje')
  })

  it('mais de 3 dias não avisa; vencida avisa com a data', () => {
    expect(vencimentoProposta('2026-12-24T03:00:00Z', agora)).toBeNull()
    expect(vencimentoProposta('2026-12-18T03:00:00Z', agora)).toEqual({ texto: 'Venceu em 18/12', tom: 'perigo' })
    expect(vencimentoProposta(null, agora)).toBeNull()
  })
})

describe('haQuantosDias', () => {
  it('fala em dias de calendário de Brasília', () => {
    expect(haQuantosDias('2026-12-19T12:00:00Z', agora)).toBe('hoje')
    // 18/12 às 23:00 de Brasília já é 19/12 em UTC, mas foi ontem.
    expect(haQuantosDias('2026-12-19T02:00:00Z', agora)).toBe('ontem')
    expect(haQuantosDias('2026-12-16T15:00:00Z', agora)).toBe('há 3 dias')
    expect(haQuantosDias(null, agora)).toBe('')
  })
})
