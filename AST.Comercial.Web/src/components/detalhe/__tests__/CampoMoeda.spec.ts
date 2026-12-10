import { describe, expect, it } from 'vitest'
import { mount } from '@vue/test-utils'
import CampoMoeda from '../CampoMoeda.vue'

describe('CampoMoeda', () => {
  it('mostra o valor em pt-BR com o símbolo', () => {
    const w = mount(CampoMoeda, { props: { modelValue: 72700, simbolo: 'R$' } })
    expect((w.find('input').element as HTMLInputElement).value).toBe('72.700,00')
    expect(w.text()).toContain('R$')
  })

  it('dígitos entram pelos centavos', async () => {
    const w = mount(CampoMoeda, { props: { modelValue: '' } })
    const input = w.find('input')
    await input.setValue('2500000')
    expect(w.emitted('update:modelValue')?.at(-1)).toEqual([25000])
    expect((input.element as HTMLInputElement).value).toBe('25.000,00')
  })

  it('ignora letras e símbolos digitados', async () => {
    const w = mount(CampoMoeda, { props: { modelValue: '' } })
    await w.find('input').setValue('R$ 1.2a3,4')
    expect(w.emitted('update:modelValue')?.at(-1)).toEqual([12.34])
  })

  it('apagar tudo deixa vazio', async () => {
    const w = mount(CampoMoeda, { props: { modelValue: 10 } })
    await w.find('input').setValue('')
    expect(w.emitted('update:modelValue')?.at(-1)).toEqual([''])
  })

  it('limita a 15 dígitos', async () => {
    const w = mount(CampoMoeda, { props: { modelValue: '' } })
    await w.find('input').setValue('99999999999999999999')
    expect(w.emitted('update:modelValue')?.at(-1)).toEqual([9999999999999.99])
  })

  it('repassa id e rótulo acessível', () => {
    const w = mount(CampoMoeda, { props: { modelValue: null, id: 'valor', ariaLabel: 'Valor do negócio' } })
    expect(w.find('input#valor').attributes('aria-label')).toBe('Valor do negócio')
  })
})
