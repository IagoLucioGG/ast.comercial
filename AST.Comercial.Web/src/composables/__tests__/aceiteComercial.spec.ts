// Aceite do cliente (área comercial): lógica pura das telas de negócios e atividades.
import { describe, expect, it } from 'vitest'
import { chaveDia } from '@/components/atividades/atividades'
import { intervaloVisao, tituloDia } from '@/components/atividades/modoVisao'
import { MAX_IDS_FILTRO, filtroPorIds } from '../useNegociosNaoLidos'
import { filtroResponsaveis, inicioDoMesIso } from '../useFunilKanban'
import { valorCurto } from '../resumoClientes'

describe('filtro "Com novidades" (negócios não lidos)', () => {
  it('filtra pelos ids marcados', () => {
    expect(filtroPorIds([4, 9, 12])).toBe('Id in (4,9,12)')
  })
  it('sem nenhum negócio não lido o filtro não devolve nada (e não lista tudo)', () => {
    expect(filtroPorIds([])).toBe('Id eq -1')
  })
  it('limita o filtro para a URL não estourar', () => {
    const muitos = Array.from({ length: MAX_IDS_FILTRO + 50 }, (_, i) => i + 1)
    const ids = filtroPorIds(muitos).replace('Id in (', '').replace(')', '').split(',')
    expect(ids).toHaveLength(MAX_IDS_FILTRO)
  })
})

describe('recorte do quadro de negócios', () => {
  it('"Todos" não filtra por responsável', () => {
    expect(filtroResponsaveis(null)).toBe('')
  })
  it('"Meus" e "Minha equipe" listam só os responsáveis do recorte', () => {
    expect(filtroResponsaveis([7])).toBe('(ResponsavelId eq 7)')
    expect(filtroResponsaveis([7, 8])).toBe('(ResponsavelId eq 7 or ResponsavelId eq 8)')
  })
  it('recorte sem ninguém não mostra negócio nenhum', () => {
    expect(filtroResponsaveis([])).toBe('ResponsavelId eq -1')
  })
  it('"Ganhos do mês" começa no primeiro dia do mês local', () => {
    const inicio = new Date(inicioDoMesIso(new Date(2026, 11, 20, 15, 30)))
    expect([inicio.getFullYear(), inicio.getMonth(), inicio.getDate(), inicio.getHours()]).toEqual([2026, 11, 1, 0])
  })
})

describe('calendário de atividades: visão Dia', () => {
  it('mostra um único dia, do início ao início do dia seguinte', () => {
    const { inicio, fim, dias } = intervaloVisao('dia', new Date(2026, 11, 15, 17, 45))
    expect(dias).toHaveLength(1)
    expect(chaveDia(inicio)).toBe('2026-12-15')
    expect(inicio.getHours()).toBe(0)
    expect(chaveDia(fim)).toBe('2026-12-16')
  })
  it('atravessa a virada de mês e de ano', () => {
    const { fim } = intervaloVisao('dia', new Date(2026, 11, 31, 9, 0))
    expect(chaveDia(fim)).toBe('2027-01-01')
  })
  it('Semana e Mês continuam com as semanas inteiras', () => {
    expect(intervaloVisao('semana', new Date(2026, 11, 4)).dias).toHaveLength(7)
    expect(intervaloVisao('mes', new Date(2026, 11, 4)).dias.length % 7).toBe(0)
  })
  it('título do dia começa com maiúscula e traz dia da semana e ano', () => {
    const t = tituloDia(new Date(2026, 4, 15))
    expect(t.charAt(0)).toBe(t.charAt(0).toUpperCase())
    expect(t).toContain('2026')
    expect(t).toContain('15')
    expect(t.toLowerCase()).toContain('sexta')
  })
})

describe('resumo do cliente', () => {
  it('valor em aberto aparece em reais, sem centavos', () => {
    const texto = valorCurto(12500.4).replace(/\s/g, ' ')
    expect(texto).toContain('R$')
    expect(texto).toContain('12.500')
    expect(texto).not.toContain(',4')
  })
})
