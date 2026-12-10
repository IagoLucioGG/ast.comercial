import { describe, expect, it } from 'vitest'
import { chaveDia, iniciais, intervaloCalendario, nomeCurto, normalizar, paraInputHora } from '../atividades/atividades'
import { intervaloDoPeriodo } from '../dashboard/dashboardDados'

describe('atividades', () => {
  it('normaliza tipo numérico ou texto e datas sem fuso como UTC', () => {
    const a = normalizar({ Id: 1, Titulo: 'Ligar', Tipo: 1, DataVencimento: '2026-03-01T12:00:00', Concluida: 0, Cliente: { Nome: 'ACME' } })
    expect(a.Tipo).toBe('Ligacao')
    expect(a.DataVencimento?.toISOString()).toBe('2026-03-01T12:00:00.000Z')
    expect(a.Concluida).toBe(false)
    expect(a.ClienteNome).toBe('ACME')
    expect(normalizar({ Id: 2, Tipo: 'Inexistente' }).Tipo).toBe('Tarefa')
  })

  it('calendário do mês começa no domingo e fecha semanas inteiras', () => {
    const { dias, inicio } = intervaloCalendario('mes', new Date(2026, 11, 15)) // dezembro/2026 começa numa terça
    expect(inicio.getDay()).toBe(0)
    expect(chaveDia(inicio)).toBe('2026-11-29')
    expect(dias.length % 7).toBe(0)
    expect(dias.some((d) => chaveDia(d) === '2026-12-31')).toBe(true)
  })

  it('semana tem 7 dias a partir de domingo', () => {
    const { dias } = intervaloCalendario('semana', new Date(2026, 11, 4))
    expect(dias).toHaveLength(7)
    expect(chaveDia(dias[0]!)).toBe('2026-11-29')
  })

  it('textos curtos', () => {
    expect(iniciais('[Demo] Rafael Costa')).toBe('RC')
    expect(nomeCurto('[Demo] Rafael')).toBe('Rafael')
    expect(paraInputHora(new Date(2026, 0, 1, 9, 5))).toBe('09:05')
  })
})

describe('períodos do resumo', () => {
  const agora = new Date(2026, 11, 4, 15, 30)

  it('este mês e mês anterior', () => {
    expect(intervaloDoPeriodo('mes', agora)).toEqual({ ini: new Date(2026, 11, 1), fim: new Date(2027, 0, 1) })
    expect(intervaloDoPeriodo('mesAnterior', agora)).toEqual({ ini: new Date(2026, 10, 1), fim: new Date(2026, 11, 1) })
  })

  it('últimos 30 dias incluem hoje', () => {
    const { ini, fim } = intervaloDoPeriodo('30dias', agora)
    expect(ini).toEqual(new Date(2026, 10, 5))
    expect(fim).toEqual(new Date(2026, 11, 5))
  })

  it('ano', () => {
    expect(intervaloDoPeriodo('ano', agora)).toEqual({ ini: new Date(2026, 0, 1), fim: new Date(2027, 0, 1) })
  })
})
