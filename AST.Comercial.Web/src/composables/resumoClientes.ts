import { odataRequest } from '@/services/api'
import { localeConta } from './formatosRegionais'

/** Resumo comercial do cliente (odata/Clientes@Resumo): negócios abertos, valor em aberto, última e próxima atividade. */
export interface ResumoCliente {
  Id: number
  NegociosAbertos: number
  ValorAberto: number
  UltimaAtividade: string | null
  ProximaAtividade: string | null
}

export async function carregarResumoClientes(ids: number[]): Promise<Map<number, ResumoCliente>> {
  if (!ids.length) return new Map()
  const lista = await odataRequest<ResumoCliente[]>('GET', `Clientes@Resumo?ids=${ids.slice(0, 100).join(',')}`)
  return new Map((lista ?? []).map((r) => [r.Id, r]))
}

/** "hoje", "ontem", "há 5 dias", "há 3 meses" (para a última atividade). */
export function haQuanto(iso: string | null | undefined, agora = new Date()): string {
  if (!iso) return ''
  const d = new Date(iso)
  if (Number.isNaN(d.getTime())) return ''
  const inicio = (x: Date) => new Date(x.getFullYear(), x.getMonth(), x.getDate()).getTime()
  const dias = Math.round((inicio(agora) - inicio(d)) / 86_400_000)
  if (dias <= 0) return 'hoje'
  if (dias === 1) return 'ontem'
  if (dias < 60) return `há ${dias} dias`
  const meses = Math.round(dias / 30)
  return meses < 24 ? `há ${meses} meses` : `há ${Math.round(dias / 365)} anos`
}

export function valorCurto(v: number): string {
  return v.toLocaleString(localeConta(), { style: 'currency', currency: 'BRL', maximumFractionDigits: 0 })
}
