import { describe, expect, it } from 'vitest'
import {
  BASE_CRIACAO, calcularDataRelativa, corDoTextoSobre, descreverDataRelativa, ehAssinatura, ehAssinaturaPendente, ehConsentimento, formatarDuracao,
  lerDuracao, normalizarCor, resumirConsentimento, somarDuracoes, MAXIMO_MINUTOS,
} from '../camposRaros'

describe('duração', () => {
  it('lê os formatos aceitos', () => {
    expect(lerDuracao('90')).toBe(90)
    expect(lerDuracao('1:30')).toBe(90)
    expect(lerDuracao('1h30')).toBe(90)
    expect(lerDuracao('1h 30min')).toBe(90)
    expect(lerDuracao('2h')).toBe(120)
    expect(lerDuracao('45min')).toBe(45)
    expect(lerDuracao('0')).toBe(0)
    expect(lerDuracao(75)).toBe(75)
  })
  it('recusa o que não é duração', () => {
    expect(lerDuracao('')).toBeNull()
    expect(lerDuracao('abc')).toBeNull()
    expect(lerDuracao('1h75')).toBeNull()
    expect(lerDuracao('-5')).toBeNull()
    expect(lerDuracao(1.5)).toBeNull()
    expect(lerDuracao(MAXIMO_MINUTOS + 1)).toBeNull()
    expect(lerDuracao(null)).toBeNull()
  })
  it('formata e soma', () => {
    expect(formatarDuracao(90)).toBe('1h30')
    expect(formatarDuracao(125)).toBe('2h05')
    expect(formatarDuracao(120)).toBe('2h')
    expect(formatarDuracao(45)).toBe('45min')
    expect(formatarDuracao(0)).toBe('0min')
    expect(formatarDuracao(null)).toBe('')
    expect(somarDuracoes([30, 90, null, undefined])).toBe(120)
  })
})

describe('cor', () => {
  it('normaliza para #RRGGBB em maiúsculas', () => {
    expect(normalizarCor('#ff0000')).toBe('#FF0000')
    expect(normalizarCor('#abc')).toBe('#AABBCC')
    expect(normalizarCor(' #1a2B3c ')).toBe('#1A2B3C')
  })
  it('recusa formatos inválidos', () => {
    expect(normalizarCor('ff0000')).toBeNull()
    expect(normalizarCor('#ff00')).toBeNull()
    expect(normalizarCor('#gg0000')).toBeNull()
    expect(normalizarCor(null)).toBeNull()
  })
  it('escolhe texto legível sobre o fundo', () => {
    expect(corDoTextoSobre('#FFFFFF')).toBe('#000000')
    expect(corDoTextoSobre('#000000')).toBe('#FFFFFF')
    expect(corDoTextoSobre('#0B3D91')).toBe('#FFFFFF')
    expect(corDoTextoSobre('invalida')).toBe('#000000')
  })
})

describe('data relativa', () => {
  it('soma dias e semanas', () => {
    const base = new Date(2026, 0, 15)
    expect(calcularDataRelativa(base, 30, 'dias')).toEqual(new Date(2026, 1, 14))
    expect(calcularDataRelativa(base, 2, 'semanas')).toEqual(new Date(2026, 0, 29))
    expect(calcularDataRelativa(base, -15, 'dias')).toEqual(new Date(2025, 11, 31))
  })
  it('soma meses sem estourar o mês curto', () => {
    expect(calcularDataRelativa(new Date(2026, 0, 31), 1, 'meses')).toEqual(new Date(2026, 1, 28))
    expect(calcularDataRelativa(new Date(2024, 0, 31), 1, 'meses')).toEqual(new Date(2024, 1, 29))
    expect(calcularDataRelativa(new Date(2026, 10, 30), 3, 'meses')).toEqual(new Date(2027, 1, 28))
    expect(calcularDataRelativa(new Date(2026, 2, 15), -3, 'meses')).toEqual(new Date(2025, 11, 15))
  })
  it('descreve a configuração', () => {
    expect(descreverDataRelativa({ base: BASE_CRIACAO, quantidade: 30, unidade: 'dias' })).toBe('30 dias depois da criação do registro')
    expect(descreverDataRelativa({ base: 'DataContrato', quantidade: -1, unidade: 'meses' }, 'Data do contrato')).toBe('1 mês antes de Data do contrato')
    expect(descreverDataRelativa({ base: BASE_CRIACAO, quantidade: 0, unidade: 'dias' })).toBe('Igual à criação do registro')
  })
})

describe('consentimento e assinatura', () => {
  const formatar = (iso: string) => iso.slice(0, 10)
  it('reconhece os valores do servidor', () => {
    expect(ehConsentimento({ aceito: true, revogado: false, em: null, versao: 1, origem: 'Tela', usuarioId: 1, usuarioNome: 'Ana' })).toBe(true)
    expect(ehConsentimento(true)).toBe(false)
    expect(ehAssinatura({ arquivoId: 3, assinadaEm: '2026-01-01', usuarioId: null, usuarioNome: null })).toBe(true)
    expect(ehAssinatura({ id: 3 })).toBe(false)
    expect(ehAssinaturaPendente({ pendente: 'data:image/png;base64,AAA' })).toBe(true)
    expect(ehAssinaturaPendente(null)).toBe(false)
  })
  it('resume o estado', () => {
    expect(resumirConsentimento(null, formatar)).toBe('Não aceito')
    expect(resumirConsentimento({ aceito: true, revogado: false, em: '2026-03-01T10:00:00Z', versao: 2, origem: 'Tela', usuarioId: 1, usuarioNome: 'Ana' }, formatar))
      .toBe('Aceito em 2026-03-01 por Ana (termo v2)')
    expect(resumirConsentimento({ aceito: false, revogado: true, em: '2026-04-01T10:00:00Z', versao: 2, origem: 'Tela', usuarioId: 1, usuarioNome: null }, formatar))
      .toBe('Revogado em 2026-04-01')
  })
})
