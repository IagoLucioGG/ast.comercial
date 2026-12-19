// Modos do calendário de atividades: Mês e Semana (atividades.ts) mais a agenda de um único Dia.
import { inicioDoDia, intervaloCalendario, somarDias, type ModoCalendario } from './atividades'

export type ModoVisao = ModoCalendario | 'dia'

/** Intervalo carregado e dias exibidos para o modo escolhido. */
export function intervaloVisao(modo: ModoVisao, ref: Date): { inicio: Date; fim: Date; dias: Date[] } {
  if (modo === 'dia') {
    const inicio = inicioDoDia(ref)
    return { inicio, fim: somarDias(inicio, 1), dias: [inicio] }
  }
  return intervaloCalendario(modo, ref)
}

/** Título completo do dia, ex.: "Quinta-feira, 15 de maio de 2025". */
export function tituloDia(d: Date): string {
  const t = d.toLocaleDateString('pt-BR', { weekday: 'long', day: 'numeric', month: 'long', year: 'numeric' })
  return t.charAt(0).toUpperCase() + t.slice(1)
}
