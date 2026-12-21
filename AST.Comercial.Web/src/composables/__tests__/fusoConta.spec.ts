import { afterEach, describe, expect, it } from 'vitest'
import { FUSO_PADRAO, definirFusoConta, fusoDaConta } from '../fusoConta'
import { haQuantosDias } from '../usePropostaApi'

afterEach(() => definirFusoConta(null))

describe('fusoConta', () => {
  it('começa em Brasília e aceita um fuso válido', () => {
    expect(fusoDaConta()).toBe(FUSO_PADRAO)
    definirFusoConta('America/Manaus')
    expect(fusoDaConta()).toBe('America/Manaus')
  })

  it('id desconhecido ou vazio volta para Brasília', () => {
    definirFusoConta('America/Manaus')
    definirFusoConta('Marte/Olimpo')
    expect(fusoDaConta()).toBe(FUSO_PADRAO)
    definirFusoConta('America/Manaus')
    definirFusoConta(null)
    expect(fusoDaConta()).toBe(FUSO_PADRAO)
  })

  it('o dia de calendário segue o fuso da conta', () => {
    // O mesmo instante cai em dias diferentes conforme o fuso.
    const agora = new Date('2026-12-19T12:00:00Z')
    const iso = '2026-12-19T02:30:00Z'
    expect(haQuantosDias(iso, agora)).toBe('ontem') // 18/12 em Brasília, hoje é 19/12
    definirFusoConta('Pacific/Auckland') // UTC+13: 19/12 15:30 e agora 20/12 01:00
    expect(haQuantosDias(iso, agora)).toBe('ontem')
    definirFusoConta('Asia/Tokyo') // UTC+9: ambos em 19/12
    expect(haQuantosDias(iso, agora)).toBe('hoje')
  })
})
