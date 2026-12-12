// Tipos de atividade da empresa (cadastro em Configurações > Tipos de atividade). Carregados uma vez por sessão
// e compartilhados por todas as telas; o admin chama recarregarTiposAtividade() depois de alterar o cadastro.
import { computed, ref } from 'vue'
import { odataRequest } from '@/services/api'
import { extrairLista, lerCampo } from './useFunilFormato'

export interface TipoAtividadeInfo {
  id: number
  nome: string
  icone: string
  cor: string
  ordem: number
  padrao: boolean
}

export const ICONE_TIPO_PADRAO = 'mdi-checkbox-marked-circle-outline'
export const COR_TIPO_PADRAO = '#64748b'

const tipos = ref<TipoAtividadeInfo[]>([])
let carga: Promise<TipoAtividadeInfo[]> | null = null

function normalizar(r: unknown): TipoAtividadeInfo {
  return {
    id: Number(lerCampo(r, 'Id')),
    nome: String(lerCampo(r, 'Nome') ?? ''),
    icone: String(lerCampo(r, 'Icone') || ICONE_TIPO_PADRAO),
    cor: String(lerCampo(r, 'Cor') || COR_TIPO_PADRAO),
    ordem: Number(lerCampo(r, 'Ordem') ?? 0),
    padrao: lerCampo(r, 'Padrao') === true,
  }
}

/** Lista ordenada (Ordem, Nome). Uma requisição por sessão; falha não fica em cache. */
export function carregarTiposAtividade(): Promise<TipoAtividadeInfo[]> {
  carga ??= odataRequest<unknown>('GET', 'Atividades@Tipos')
    .then((r) => {
      tipos.value = extrairLista(r).map(normalizar)
        .sort((a, b) => a.ordem - b.ordem || a.nome.localeCompare(b.nome, 'pt-BR'))
      return tipos.value
    })
    .catch((e) => { carga = null; throw e })
  return carga
}

/** Ao sair: o próximo login pode ser de outra empresa. */
export function limparTiposAtividade(): void {
  carga = null
  tipos.value = []
}

export function recarregarTiposAtividade(): Promise<TipoAtividadeInfo[]> {
  carga = null
  return carregarTiposAtividade()
}

/** Rótulo, ícone e cor de um tipo pelo id. Tipo desconhecido (ou ainda carregando) usa o ícone neutro. */
export function metaTipo(id: number | null | undefined): { rotulo: string; icone: string; cor: string } {
  const t = id == null ? undefined : tipos.value.find((x) => x.id === Number(id))
  return t ? { rotulo: t.nome, icone: t.icone, cor: t.cor } : { rotulo: 'Atividade', icone: ICONE_TIPO_PADRAO, cor: COR_TIPO_PADRAO }
}

/** Composable para telas: dispara a carga (sem esperar) e expõe a lista reativa. */
export function useTiposAtividade() {
  carregarTiposAtividade().catch(() => { /* telas mostram o ícone neutro até a próxima tentativa */ })
  const padrao = computed(() => tipos.value.find((t) => t.padrao) ?? tipos.value[0] ?? null)
  return { tipos, padrao, meta: metaTipo, carregar: carregarTiposAtividade }
}
