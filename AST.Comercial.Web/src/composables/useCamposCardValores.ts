import { ref, type Ref } from 'vue'
import { apiRequest, montarQuery, odataRequest } from '@/services/api'
import { extrairLista, lerCampo } from '@/composables/useFunilFormato'
import { idsCamposPersonalizados } from '@/composables/camposCard'

/** Valores dos campos personalizados do card, já em texto: negócio → campo → texto. */
export type ValoresCampoCard = Record<number, Record<number, string>>

/**
 * Campos personalizados escolhidos para o card do kanban: nomes (uma consulta) e valores dos negócios visíveis
 * (uma consulta por lote de 200). Sem campo personalizado na configuração, não faz nenhuma chamada.
 */
export function useCamposCardValores(chaves: Ref<string[]>) {
  const valores = ref<ValoresCampoCard>({})
  const nomes = ref<Record<number, string>>({})
  let geracao = 0

  /** Zera tudo e busca os nomes dos campos da configuração atual. */
  async function reiniciar() {
    geracao++
    valores.value = {}
    const campos = idsCamposPersonalizados(chaves.value)
    if (!campos.length) { nomes.value = {}; return }
    const minha = geracao
    try {
      const filtro = campos.map((id) => `Id eq ${id}`).join(' or ')
      const r = await odataRequest<unknown>('GET', `Campos${montarQuery({ $filter: filtro, $select: 'Id,Nome', $top: 20 })}`)
      if (minha !== geracao) return
      nomes.value = Object.fromEntries(extrairLista(r).map((c) => [Number(lerCampo(c, 'Id')), String(lerCampo(c, 'Nome') ?? '')]))
    } catch { nomes.value = {} }
  }

  /** Busca os valores dos negócios que ainda não vieram. */
  async function carregar(negocioIds: number[]) {
    const campos = idsCamposPersonalizados(chaves.value)
    if (!campos.length) return
    const faltam = [...new Set(negocioIds)].filter((id) => !(id in valores.value))
    const minha = geracao
    for (let i = 0; i < faltam.length; i += 200) {
      const lote = faltam.slice(i, i + 200)
      try {
        const r = await apiRequest<Record<string, Record<string, string>>>('GET', `/api/negocios/campos-card?ids=${lote.join(',')}&campos=${campos.join(',')}`)
        if (minha !== geracao) return
        const novo = { ...valores.value }
        // Negócio sem valor também entra (vazio), para não ser buscado de novo.
        for (const id of lote) novo[id] = {}
        for (const [neg, porCampo] of Object.entries(r ?? {})) {
          novo[Number(neg)] = Object.fromEntries(Object.entries(porCampo).map(([c, t]) => [Number(c), t]))
        }
        valores.value = novo
      } catch { /* o card segue sem esses campos */ }
    }
  }

  /** Busca de novo os valores destes negócios (depois de editar). */
  async function recarregar(negocioIds: number[]) {
    const novo = { ...valores.value }
    for (const id of negocioIds) delete novo[id]
    valores.value = novo
    await carregar(negocioIds)
  }

  return { valores, nomes, reiniciar, carregar, recarregar }
}
