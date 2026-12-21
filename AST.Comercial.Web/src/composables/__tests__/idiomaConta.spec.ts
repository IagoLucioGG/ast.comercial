import { describe, expect, it } from 'vitest'
import { rotuloNoIdioma } from '../useIdiomaConta'

describe('título do campo por idioma', () => {
  const campo = { Nome: 'Telefone', RotuloEnUs: 'Phone', RotuloEs: null }
  it('usa o título traduzido', () => {
    expect(rotuloNoIdioma(campo, 'en-US')).toBe('Phone')
  })
  it('cai no pt-BR quando não há tradução ou o idioma é o português', () => {
    expect(rotuloNoIdioma(campo, 'es')).toBe('Telefone')
    expect(rotuloNoIdioma(campo, 'pt-BR')).toBe('Telefone')
    expect(rotuloNoIdioma({ Nome: 'Telefone', RotuloEnUs: '  ' }, 'en-US')).toBe('Telefone')
    expect(rotuloNoIdioma(null, 'en-US')).toBe('')
  })
})
