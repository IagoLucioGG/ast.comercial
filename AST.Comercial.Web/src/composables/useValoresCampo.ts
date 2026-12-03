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
  Opcoes?: OpcaoCampoDef[]
}

/** Valor simples de um campo personalizado: texto, número, data (yyyy-MM-dd), booleano ou id da opção. */
export type ValorSimples = string | number | boolean | null

/** Campos da entidade (nativos e personalizados) ativos, com as opções das listas. */
export function listarCamposDaEntidade(entidade: string): Promise<CampoDef[]> {
  const q = montarQuery({
    $filter: `EntidadeAlvo eq '${entidade}'`,
    $select: 'Id,Nome,Chave,Tipo,Nativo,Obrigatorio,TamanhoMaximo',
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
    $select: 'Id,Nome,Chave,Tipo,Nativo,Obrigatorio,TamanhoMaximo',
    $expand: 'Opcoes($select=Id,Rotulo,Ordem;$orderby=Ordem)',
    $orderby: 'Id',
  })}`)
  return Object.fromEntries(todos.map((c) => [c.Id, c]))
}

export function lerValores(entidade: string, registroId: number): Promise<Record<string, ValorSimples>> {
  return apiRequest<Record<string, ValorSimples>>('GET', `/api/valores-campo/${entidade}/${registroId}`)
}

export async function salvarValores(entidade: string, registroId: number, valores: Record<string, ValorSimples>): Promise<void> {
  await apiRequest('PUT', `/api/valores-campo/${entidade}/${registroId}`, { valores })
}
