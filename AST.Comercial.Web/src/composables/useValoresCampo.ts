// Campos personalizados (não nativos): definições, leitura e gravação dos valores de um registro.
import { apiEnviarArquivo, apiRequest, odataTodos, montarQuery } from '@/services/api'
import { ehAssinaturaPendente, type AssinaturaPendente, type AssinaturaValor, type ConsentimentoValor } from './camposRaros'

/** Inativa: opção retirada (não pode ser escolhida de novo; quem já tinha continua vendo). */
export interface OpcaoCampoDef { Id: number; Rotulo: string; Ordem: number; Inativa?: boolean }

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
  /** Vários valores no mesmo campo (texto, e-mail, telefone, número e anexo). MultiLista é sempre verdadeiro. */
  PermiteMultiplosValores?: boolean
  /** Anexo: tamanho máximo de cada arquivo (MB; vazio = 10) e extensões aceitas (vazio = as conhecidas). */
  ArquivoTamanhoMaximoMb?: number | null
  ArquivoTiposPermitidos?: string[]
  /** Limitar itens (Lista, MultiLista, Referência): com filtro, as opções vêm do servidor. */
  FiltroItens?: string | null
  FormulaFiltroItens?: string | null
  /** Campo de Produto: só vale para estes grupos de produto (vazio = todos). */
  ValeParaGruposProduto?: number[]
  /** Título em outros idiomas (en-US e es); o pt-BR (Nome) é a reserva. */
  RotuloEnUs?: string | null
  RotuloEs?: string | null
  /** Consentimento: texto do termo e versão atual. */
  ConsentimentoTexto?: string | null
  ConsentimentoVersao?: number
  /** Data relativa: de onde conta (criacao ou apelido de outro campo de data), quantidade e unidade. Calculada pelo servidor. */
  DataRelativaBase?: string | null
  DataRelativaQuantidade?: number | null
  DataRelativaUnidade?: string | null
  /** Duração: limites em minutos. */
  ValorMinimo?: number | null
  ValorMaximo?: number | null
}

/** O campo de produto vale para o grupo? Sem lista de grupos vale para todos; produto sem grupo só tem os campos de todos os grupos. */
export function campoValeParaGrupo(c: Pick<CampoDef, 'ValeParaGruposProduto'> | undefined, grupoId: number | null | undefined): boolean {
  const grupos = c?.ValeParaGruposProduto ?? []
  return grupos.length === 0 || (grupoId != null && grupos.includes(grupoId))
}

/** Campo com filtro de itens: as opções são buscadas no servidor (api/valores-campo/.../opcoes). */
export function temFiltroItens(c: CampoDef | undefined): boolean {
  return !!c && (!!c.FormulaFiltroItens?.trim() || (!!c.FiltroItens && c.FiltroItens !== '[]'))
}

/** Vários valores (lista com adicionar/remover) nos tipos que aceitam. */
export function ehMultiplo(c: CampoDef | undefined): boolean {
  return !!c?.PermiteMultiplosValores && ['Texto', 'Email', 'Telefone', 'Numero'].includes(c.Tipo)
}

/** Arquivo de um campo Anexo, como o servidor devolve. */
export interface ArquivoValor {
  id: number; nome: string; tamanho: number; tipo: string
  /** Cadastro novo: arquivo escolhido que só é enviado depois de criar o registro (id negativo, não existe no servidor). */
  pendente?: File
}

export function ehArquivos(v: unknown): v is ArquivoValor[] {
  return Array.isArray(v) && v.length > 0 && v.every((x) => !!x && typeof x === 'object' && typeof (x as ArquivoValor).nome === 'string')
}

/** Rota dos arquivos de um campo Anexo (envio sem arquivoId; download e exclusão com). */
export function rotaArquivos(entidade: string, registroId: number, campoId: number, arquivoId?: number): string {
  const base = `/api/valores-campo/${entidade}/${registroId}/${campoId}/arquivos`
  return arquivoId ? `${base}/${arquivoId}` : base
}

/**
 * Cadastro novo: envia os arquivos escolhidos de um campo Anexo, logo depois de o registro ser criado.
 * Devolve o valor como o servidor ficou (só o que subiu) e, se algum envio falhar, a mensagem para a tela
 * (os que não subiram são descartados e o envio para no primeiro erro).
 */
export async function enviarArquivosPendentes(entidade: string, registroId: number, def: CampoDef, valor: unknown, rotulo?: string):
  Promise<{ valor: ArquivoValor[]; erro: string | null }> {
  const itens = ehArquivos(valor) ? valor : []
  const resultado: ArquivoValor[] = itens.filter((a) => !a.pendente)
  for (const a of itens) {
    if (!a.pendente) continue
    try {
      resultado.push(await apiEnviarArquivo<ArquivoValor>(rotaArquivos(entidade, registroId, def.Id), a.pendente))
    } catch (e) {
      const motivo = e instanceof Error && e.message ? e.message : 'erro ao enviar'
      return { valor: resultado, erro: `o arquivo "${a.nome}" do campo "${rotulo || def.Nome}" não foi enviado (${motivo})` }
    }
  }
  return { valor: resultado, erro: null }
}

/** Rota da assinatura de um campo Assinatura (POST assina, GET baixa a imagem, DELETE remove). */
export function rotaAssinatura(entidade: string, registroId: number, campoId: number): string {
  return `/api/valores-campo/${entidade}/${registroId}/${campoId}/assinatura`
}
/** Rota do consentimento: GET histórico, POST .../revogar. */
export function rotaConsentimento(entidade: string, registroId: number, campoId: number): string {
  return `/api/valores-campo/${entidade}/${registroId}/${campoId}/consentimento`
}
/** Cadastro novo: assina logo depois de o registro ser criado (a imagem desenhada ficou na tela). Devolve o erro, se houver. */
export async function enviarAssinaturaPendente(entidade: string, registroId: number, def: CampoDef, valor: unknown, rotulo?: string): Promise<string | null> {
  if (!ehAssinaturaPendente(valor)) return null
  try {
    await apiRequest('POST', rotaAssinatura(entidade, registroId, def.Id), { imagem: valor.pendente })
    return null
  } catch (e) {
    return `a assinatura do campo "${rotulo || def.Nome}" não foi enviada (${e instanceof Error && e.message ? e.message : 'erro ao enviar'})`
  }
}
export function formatarTamanho(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`
  if (bytes < 1024 * 1024) return `${Math.round(bytes / 1024)} KB`
  return `${(bytes / (1024 * 1024)).toLocaleString('pt-BR', { maximumFractionDigits: 1 })} MB`
}

/** Itens que o campo oferece agora (com o filtro de itens aplicado pelo servidor). registroId 0 = registro novo. */
export function buscarOpcoesCampo(entidade: string, registroId: number, campoId: number, busca = '',
  edicao?: { nativos?: Record<string, unknown>; personalizados?: Record<string, unknown> }): Promise<{ id: number; nome: string }[]> {
  return apiRequest('POST', `/api/valores-campo/${entidade}/${registroId}/${campoId}/opcoes`,
    { busca, nativos: edicao?.nativos, personalizados: edicao?.personalizados })
}

const SELECT_CAMPO = 'Id,Nome,Chave,Tipo,Nativo,Obrigatorio,TamanhoMaximo,EntidadeReferencia,Descricao,Mascara,ExibirComoInterruptor,PermiteMultiplosValores,ArquivoTamanhoMaximoMb,ArquivoTiposPermitidos,FiltroItens,FormulaFiltroItens,ValeParaGruposProduto,RotuloEnUs,RotuloEs,ConsentimentoTexto,ConsentimentoVersao,DataRelativaBase,DataRelativaQuantidade,DataRelativaUnidade,ValorMinimo,ValorMaximo'
/** Opções das listas (com as inativas: o valor antigo ainda precisa do nome). */
export const EXPAND_OPCOES = 'Opcoes($select=Id,Rotulo,Ordem,Inativa;$orderby=Ordem)'

/** Valor de um campo de referência como o servidor devolve. */
export interface ReferenciaValor { id: number; nome: string }

/**
 * Valor de um campo personalizado: texto, número, data (yyyy-MM-dd), booleano, id da opção (Lista),
 * ids das opções (MultiLista) ou { id, nome } do registro apontado (Referencia).
 */
export type ValorSimples = string | number | boolean | null | number[] | string[] | ReferenciaValor | ArquivoValor[] | ConsentimentoValor | AssinaturaValor | AssinaturaPendente

export function ehReferencia(v: unknown): v is ReferenciaValor {
  return !!v && typeof v === 'object' && !Array.isArray(v) && typeof (v as ReferenciaValor).id === 'number'
}

/** Valor no formato que o servidor recebe: referência vai só com o id. */
export function paraEnvio(v: ValorSimples): string | number | boolean | null | number[] | string[] {
  if (ehArquivos(v)) return v.map((a) => a.id)
  if (ehReferencia(v)) return v.id
  // Consentimento (estado do servidor) e assinatura só mudam pelo próprio campo; o que vai é o aceite marcado (boolean).
  if (v && typeof v === 'object' && !Array.isArray(v)) return null
  return v
}

/** Compara dois valores de campo (listas sem considerar a ordem; referência pelo id). */
export function mesmoValor(a: ValorSimples | undefined, b: ValorSimples | undefined): boolean {
  const vazio = (v: ValorSimples | undefined) => v === null || v === undefined || v === '' || (Array.isArray(v) && v.length === 0)
  if (vazio(a) || vazio(b)) return vazio(a) && vazio(b)
  if (Array.isArray(a) || Array.isArray(b)) {
    if (!Array.isArray(a) || !Array.isArray(b) || a.length !== b.length) return false
    const chave = (x: unknown) => (x && typeof x === 'object' ? (x as { id: number }).id : x)
    const s = new Set((a as unknown[]).map(chave))
    return (b as unknown[]).every((x) => s.has(chave(x)))
  }
  if (ehReferencia(a) || ehReferencia(b)) return paraEnvio(a!) === paraEnvio(b!)
  return String(a) === String(b)
}

/** Campos da entidade (nativos e personalizados) ativos, com as opções das listas. */
export function listarCamposDaEntidade(entidade: string): Promise<CampoDef[]> {
  const q = montarQuery({
    $filter: `EntidadeAlvo eq '${entidade}'`,
    $select: SELECT_CAMPO,
    $expand: EXPAND_OPCOES,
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
    $expand: EXPAND_OPCOES,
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
