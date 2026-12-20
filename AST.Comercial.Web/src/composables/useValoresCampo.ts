// Campos personalizados (não nativos): definições, leitura e gravação dos valores de um registro.
import { apiRequest, odataTodos, montarQuery } from '@/services/api'

export interface OpcaoCampoDef { Id: number; Rotulo: string; Ordem: number }

export interface CampoDef {
  Id: number
  Nome: string
  Chave: string
  Tipo: string
  Nativo: boolean
  Obrigatorio: boolean
  TamanhoMaximo?: number | null
  /** Campo do tipo Referencia: cadastro apontado (Cliente, PessoaContato, Negocio, Produto, Usuario). */
  EntidadeReferencia?: string | null
  Opcoes?: OpcaoCampoDef[]
  /** Texto informativo do campo (mostrado como dica abaixo do controle). */
  Descricao?: string | null
  /** Campo Texto: máscara de preenchimento (9 dígito, A letra, * qualquer). */
  Mascara?: string | null
  /** Campo Booleano: mostra um interruptor em vez de caixa de seleção. */
  ExibirComoInterruptor?: boolean
}

const SELECT_CAMPO = 'Id,Nome,Chave,Tipo,Nativo,Obrigatorio,TamanhoMaximo,EntidadeReferencia,Descricao,Mascara,ExibirComoInterruptor'

/** Valor de um campo de referência como o servidor devolve. */
export interface ReferenciaValor { id: number; nome: string }

/**
 * Valor de um campo personalizado: texto, número, data (yyyy-MM-dd), booleano, id da opção (Lista),
 * ids das opções (MultiLista) ou { id, nome } do registro apontado (Referencia).
 */
export type ValorSimples = string | number | boolean | null | number[] | ReferenciaValor

export function ehReferencia(v: unknown): v is ReferenciaValor {
  return !!v && typeof v === 'object' && !Array.isArray(v) && typeof (v as ReferenciaValor).id === 'number'
}

/** Valor no formato que o servidor recebe: referência vai só com o id. */
export function paraEnvio(v: ValorSimples): string | number | boolean | null | number[] {
  return ehReferencia(v) ? v.id : v
}

/** Compara dois valores de campo (listas sem considerar a ordem; referência pelo id). */
export function mesmoValor(a: ValorSimples | undefined, b: ValorSimples | undefined): boolean {
  const vazio = (v: ValorSimples | undefined) => v === null || v === undefined || v === '' || (Array.isArray(v) && v.length === 0)
  if (vazio(a) || vazio(b)) return vazio(a) && vazio(b)
  if (Array.isArray(a) || Array.isArray(b)) {
    if (!Array.isArray(a) || !Array.isArray(b) || a.length !== b.length) return false
    const s = new Set(a)
    return b.every((x) => s.has(x))
  }
  if (ehReferencia(a) || ehReferencia(b)) return paraEnvio(a!) === paraEnvio(b!)
  return String(a) === String(b)
}

/** Campos da entidade (nativos e personalizados) ativos, com as opções das listas. */
export function listarCamposDaEntidade(entidade: string): Promise<CampoDef[]> {
  const q = montarQuery({
    $filter: `EntidadeAlvo eq '${entidade}'`,
    $select: SELECT_CAMPO,
    $expand: 'Opcoes($select=Id,Rotulo,Ordem;$orderby=Ordem)',
    $orderby: 'Id',
  })
  return odataTodos<CampoDef>(`Campos${q}`)
}

/** Definições (com opções) dos campos personalizados informados. */
export async function carregarDefinicoes(ids: number[]): Promise<Record<number, CampoDef>> {
  if (!ids.length) return {}
  const todos = await odataTodos<CampoDef>(`Campos${montarQuery({
    $filter: ids.map((i) => `Id eq ${i}`).join(' or '),
    $select: SELECT_CAMPO,
    $expand: 'Opcoes($select=Id,Rotulo,Ordem;$orderby=Ordem)',
    $orderby: 'Id',
  })}`)
  return Object.fromEntries(todos.map((c) => [c.Id, c]))
}

export function lerValores(entidade: string, registroId: number): Promise<Record<string, ValorSimples>> {
  return apiRequest<Record<string, ValorSimples>>('GET', `/api/valores-campo/${entidade}/${registroId}`)
}

export async function salvarValores(entidade: string, registroId: number, valores: Record<string, ValorSimples>): Promise<void> {
  const corpo = Object.fromEntries(Object.entries(valores).map(([k, v]) => [k, paraEnvio(v)]))
  await apiRequest('PUT', `/api/valores-campo/${entidade}/${registroId}`, { valores: corpo })
}
