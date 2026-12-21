// Tipos de registro de interação da empresa (Nota, Ligação feita, Visita...). Carregados uma vez por sessão e
// compartilhados pelas telas; o admin chama recarregarTiposInteracao() depois de alterar o cadastro.
import { computed, ref } from 'vue'
import { odataRequest } from '@/services/api'
import { extrairLista, lerCampo } from './useFunilFormato'

export interface TipoInteracaoInfo {
  id: number
  nome: string
  icone: string
  cor: string
  ordem: number
  padrao: boolean
}

export const ICONE_INTERACAO_PADRAO = 'mdi-note-text-outline'
export const COR_INTERACAO_PADRAO = '#64748b'

const tipos = ref<TipoInteracaoInfo[]>([])
let carga: Promise<TipoInteracaoInfo[]> | null = null

function normalizar(r: unknown): TipoInteracaoInfo {
  return {
    id: Number(lerCampo(r, 'Id')),
    nome: String(lerCampo(r, 'Nome') ?? ''),
    icone: String(lerCampo(r, 'Icone') || ICONE_INTERACAO_PADRAO),
    cor: String(lerCampo(r, 'Cor') || COR_INTERACAO_PADRAO),
    ordem: Number(lerCampo(r, 'Ordem') ?? 0),
    padrao: lerCampo(r, 'Padrao') === true,
  }
}

/** Lista ordenada (Ordem, Nome). Uma requisição por sessão; falha não fica em cache. */
export function carregarTiposInteracao(): Promise<TipoInteracaoInfo[]> {
  carga ??= odataRequest<unknown>('GET', 'TiposInteracao')
    .then((r) => {
      tipos.value = extrairLista(r).map(normalizar)
        .sort((a, b) => a.ordem - b.ordem || a.nome.localeCompare(b.nome, 'pt-BR'))
      return tipos.value
    })
    .catch((e) => { carga = null; throw e })
  return carga
}

/** Ao sair: o próximo login pode ser de outra empresa. */
export function limparTiposInteracao(): void {
  carga = null
  tipos.value = []
}

export function recarregarTiposInteracao(): Promise<TipoInteracaoInfo[]> {
  carga = null
  return carregarTiposInteracao()
}

/** Rótulo, ícone e cor de um tipo pelo id. Tipo desconhecido (ou ainda carregando) usa o ícone neutro. */
export function metaInteracao(id: number | null | undefined): { rotulo: string; icone: string; cor: string } {
  const t = id == null ? undefined : tipos.value.find((x) => x.id === Number(id))
  return t ? { rotulo: t.nome, icone: t.icone, cor: t.cor } : { rotulo: '', icone: ICONE_INTERACAO_PADRAO, cor: COR_INTERACAO_PADRAO }
}

/** Composable para telas: dispara a carga (sem esperar) e expõe a lista reativa. */
export function useTiposInteracao() {
  carregarTiposInteracao().catch(() => { /* telas mostram o ícone neutro até a próxima tentativa */ })
  const padrao = computed(() => tipos.value.find((t) => t.padrao) ?? tipos.value[0] ?? null)
  return { tipos, padrao, meta: metaInteracao, carregar: carregarTiposInteracao }
}
