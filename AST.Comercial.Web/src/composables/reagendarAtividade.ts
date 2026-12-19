import { odataAction, odataRequest } from '@/services/api'

/** Atalhos de reagendamento: amanhã ou daqui a uma semana, mantendo a hora (ou 9h se não tinha hora). */
export type AtalhoReagendar = 'amanha' | 'semana'
export const ATALHOS_REAGENDAR: { chave: AtalhoReagendar; rotulo: string }[] = [
  { chave: 'amanha', rotulo: 'Amanhã' },
  { chave: 'semana', rotulo: 'Próxima semana' },
]

/** Nova data no fuso local, a partir de hoje (não da data vencida): amanhã ou +7 dias, na mesma hora. */
export function novaData(atalho: AtalhoReagendar, venciaEm: string | null | undefined, agora = new Date()): Date {
  const antes = venciaEm ? new Date(venciaEm) : null
  const temHora = antes && !Number.isNaN(antes.getTime()) && (antes.getHours() !== 0 || antes.getMinutes() !== 0)
  const [h, m] = temHora ? [antes!.getHours(), antes!.getMinutes()] : [9, 0]
  const dias = atalho === 'amanha' ? 1 : 7
  return new Date(agora.getFullYear(), agora.getMonth(), agora.getDate() + dias, h, m)
}

export function rotuloData(d: Date): string {
  return d.toLocaleDateString('pt-BR', { weekday: 'short', day: '2-digit', month: '2-digit' })
}

export async function reagendarAtividade(id: number, quando: Date): Promise<void> {
  await odataRequest('PATCH', `Atividades(${id})`, { DataVencimento: quando.toISOString() })
}

export async function concluirAtividadeId(id: number): Promise<void> {
  await odataAction('Atividades', id, 'Concluir')
}
