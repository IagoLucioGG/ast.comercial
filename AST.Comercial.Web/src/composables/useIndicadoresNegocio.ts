import { ref } from 'vue'
import { apiRequest } from '@/services/api'

export interface EtiquetaResumo { id: number; nome: string; cor: string | null }
export interface ProximaAtividade { id: number; titulo: string; dataVencimento: string | null; tipo: string }

/** Indicadores do negócio calculados pelo servidor (api/negocios/indicadores). */
export interface IndicadorNegocio {
  id: number
  situacao: 'Aberto' | 'Ganho' | 'Perdido' | string
  saude: number
  nivel: 'Bom' | 'Atencao' | 'Risco' | string
  motivos: string[]
  diasParado: number
  atividadesAtrasadas: number
  proximaAtividade: ProximaAtividade | null
  etiquetas: EtiquetaResumo[]
  /** Dias desde a entrada na etapa atual, prazo da etapa (dias; vazio = sem prazo) e se já passou do prazo. */
  diasNaEtapa?: number
  prazoEtapaDias?: number | null
  prazoEtapaVencido?: boolean
}

/** Estilo suave de uma etiqueta a partir da cor cadastrada (fundo translúcido + texto na cor). */
export function corEtiqueta(cor: string | null | undefined): Record<string, string> {
  const c = (cor ?? '').trim()
  if (!/^#([0-9a-f]{6})$/i.test(c)) return {}
  return { background: `${c}1f`, color: c }
}

/**
 * Cache de indicadores por id de negócio. `carregar(ids)` busca só os que faltam (em lotes de 200);
 * `recarregar(ids)` força a atualização (após mover, ganhar etc.). Falhas não quebram a tela.
 */
export function useIndicadoresNegocio() {
  const porId = ref<Record<number, IndicadorNegocio>>({})

  async function buscar(ids: number[]) {
    for (let i = 0; i < ids.length; i += 200) {
      const lote = ids.slice(i, i + 200)
      try {
        const r = await apiRequest<IndicadorNegocio[]>('GET', `/api/negocios/indicadores?ids=${lote.join(',')}`)
        const novo = { ...porId.value }
        for (const x of r ?? []) novo[x.id] = x
        porId.value = novo
      } catch { /* indicadores são complemento: sem eles o card continua funcionando */ }
    }
  }

  const carregar = (ids: number[]) => buscar([...new Set(ids)].filter((id) => !porId.value[id]))
  const recarregar = (ids: number[]) => buscar([...new Set(ids)])

  return { porId, carregar, recarregar }
}
