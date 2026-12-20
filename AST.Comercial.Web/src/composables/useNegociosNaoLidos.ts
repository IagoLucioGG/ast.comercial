import { ref } from 'vue'
import { apiRequest } from '@/services/api'

/**
 * Negócios com atualização não lida para o usuário (só nos funis com "Destacar negócios com atualização não lida").
 * O estado é um só para a tela inteira: o card, a tabela e o filtro "Com novidades" leem os mesmos ids,
 * e abrir o negócio (painel lateral ou detalhe) tira o ponto na hora.
 */
const ids = ref<number[]>([])

/** O filtro por ids no OData vai na URL: acima disso o filtro usa só os mais recentes. */
export const MAX_IDS_FILTRO = 400

export function useNegociosNaoLidos() {
  /** Busca os não lidos do funil (nulo = de todos os funis com a opção ligada). Falha silenciosa: o destaque é complemento. */
  async function carregar(funilId: number | null) {
    try {
      const r = await apiRequest<number[]>('GET', `/api/negocios/nao-lidos${funilId ? `?funilId=${funilId}` : ''}`)
      ids.value = Array.isArray(r) ? r.map(Number) : []
    } catch {
      ids.value = []
    }
  }

  /** O usuário abriu o negócio: grava a leitura e tira o destaque. */
  async function marcarLido(id: number) {
    ids.value = ids.value.filter((x) => x !== id)
    try { await apiRequest('POST', `/api/negocios/${id}/lido`) } catch { /* sem a marca, o destaque volta na próxima carga */ }
  }

  return { ids, carregar, marcarLido }
}

/** Filtro OData por ids ("Id in (1,2)"); lista vazia não encontra nada. */
export function filtroPorIds(lista: number[]): string {
  const ids = lista.slice(0, MAX_IDS_FILTRO)
  return ids.length ? `Id in (${ids.join(',')})` : 'Id eq -1'
}
