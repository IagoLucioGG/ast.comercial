import { afterEach, describe, expect, it } from 'vitest'
import {
  PAISES, aplicarMascaraTelefone, definirRegiaoConta, formatarData, formatarMoeda, formatarNumero, idiomaDaConta, localeConta,
  mascaraTelefone, paisDaConta, paisDoTexto, telefoneComDdi,
} from '../formatosRegionais'
import { confereMascara } from '../mascaraCampo'

afterEach(() => definirRegiaoConta(null, null))

describe('formatos regionais da conta', () => {
  it('começa em pt-BR / Brasil e volta ao padrão com valor desconhecido', () => {
    expect([idiomaDaConta(), paisDaConta(), localeConta()]).toEqual(['pt-BR', 'BR', 'pt-BR'])
    definirRegiaoConta('en-US', 'US')
    expect([idiomaDaConta(), paisDaConta(), localeConta()]).toEqual(['en-US', 'US', 'en-US'])
    definirRegiaoConta('fr-FR', 'ZZ')
    expect([idiomaDaConta(), paisDaConta()]).toEqual(['pt-BR', 'BR'])
  })

  it('formata número, moeda e data pelo idioma', () => {
    const data = new Date(2026, 0, 31, 15, 5)
    expect(formatarMoeda(1234567.891)).toBe('R$ 1.234.567,89')
    expect(formatarData(data)).toBe('31/01/2026')
    definirRegiaoConta('en-US', 'US')
    expect(formatarMoeda(1234567.891, 'US$')).toBe('US$ 1,234,567.89')
    expect(formatarNumero(0.5, { style: 'percent' })).toBe('50%')
    expect(formatarData(data)).toBe('1/31/2026')
    definirRegiaoConta('es', 'ES')
    expect(localeConta()).toBe('es-ES')
    expect(formatarMoeda(1234567.891, '€')).toBe('€ 1.234.567,89')
    expect(formatarData('texto inválido')).toBe('-')
  })
})

describe('telefone por país', () => {
  it('todo país tem máscara só de dígitos e literais, e o exemplo bate com ela', () => {
    for (const p of PAISES) {
      expect(p.mascara).toMatch(/^[9() -]+$/)
      expect(confereMascara(p.mascara, p.mascara.replace(/9/g, '1'))).toBe(true)
    }
  })

  it('aplica a máscara do país da conta ao digitar', () => {
    expect(aplicarMascaraTelefone('11987654321')).toBe('(11) 98765-4321')
    expect(aplicarMascaraTelefone('1133334444')).toBe('(11) 3333-4444') // fixo do Brasil: 10 dígitos
    expect(aplicarMascaraTelefone('(11) 98765-4321 99999')).toBe('(11) 98765-4321') // não passa do tamanho
    expect(aplicarMascaraTelefone('912345678', 'PT')).toBe('912 345 678')
    expect(aplicarMascaraTelefone('5551234567', 'US')).toBe('(555) 123-4567')
    definirRegiaoConta('pt-BR', 'MX')
    expect(mascaraTelefone()).toBe('(99) 9999 9999')
    expect(aplicarMascaraTelefone('5512345678')).toBe('(55) 1234 5678')
  })

  it('reconhece o país do cliente pelo código ou pelo nome', () => {
    expect(paisDoTexto('PT')?.codigo).toBe('PT')
    expect(paisDoTexto('Portugal')?.codigo).toBe('PT')
    expect(paisDoTexto('méxico')?.codigo).toBe('MX')
    expect(paisDoTexto('Estados Unidos')?.codigo).toBe('US')
    expect(paisDoTexto('Atlântida')).toBeUndefined()
    expect(paisDoTexto('')).toBeUndefined()
  })

  it('mostra o DDI só quando o país do cliente não é o da conta', () => {
    expect(telefoneComDdi('(11) 98765-4321', 'Brasil', 'BR')).toBe('(11) 98765-4321')
    expect(telefoneComDdi('(11) 98765-4321', null, 'BR')).toBe('(11) 98765-4321') // sem país: vale o da conta
    expect(telefoneComDdi('912 345 678', 'Portugal', 'BR')).toBe('+351 912 345 678')
    expect(telefoneComDdi('351912345678', 'PT', 'BR')).toBe('+351 912345678')
    expect(telefoneComDdi('+1 555 123 4567', 'US', 'BR')).toBe('+1 555 123 4567') // já tem "+"
    expect(telefoneComDdi('', 'PT', 'BR')).toBe('')
    expect(telefoneComDdi('912 345 678', 'Atlântida', 'BR')).toBe('912 345 678') // país desconhecido: sem mexer
  })
})
