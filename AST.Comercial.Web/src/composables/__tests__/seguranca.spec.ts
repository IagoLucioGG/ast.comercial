import { describe, expect, it } from 'vitest'
import { descreverPolitica, formatarChave } from '../seguranca'

describe('seguranca', () => {
  it('política padrão só pede o tamanho mínimo', () => {
    expect(descreverPolitica({
      tamanhoMinimo: 8, exigeMaiuscula: false, exigeMinuscula: false, exigeNumero: false, exigeSimbolo: false,
      expiracaoDias: 0, avisoDias: 7, historicoQtd: 0,
    })).toEqual(['Ao menos 8 caracteres'])
  })

  it('lista todas as exigências ligadas', () => {
    expect(descreverPolitica({
      tamanhoMinimo: 12, exigeMaiuscula: true, exigeMinuscula: true, exigeNumero: true, exigeSimbolo: true,
      expiracaoDias: 90, avisoDias: 7, historicoQtd: 3,
    })).toEqual([
      'Ao menos 12 caracteres', 'Uma letra maiúscula', 'Uma letra minúscula', 'Um número',
      'Um símbolo (como ! @ # $)', 'Diferente das últimas 3 senhas',
    ])
  })

  it('formata a chave em grupos de 4', () => {
    expect(formatarChave('ABCDEFGHIJKLMNOPQR')).toBe('ABCD EFGH IJKL MNOP QR')
  })
})
