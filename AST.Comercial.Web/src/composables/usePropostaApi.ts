import { odataRequest, montarQuery } from '@/services/api'
import type { OpcaoBusca } from '@/components/propostas/BuscaAssincrona.vue'
import { fusoDaConta } from './fusoConta'

/** Campos da entidade Proposta (nomes reais do backend). */
export interface Proposta {
  Id: number
  Titulo?: string | null
  Descricao?: string | null
  Observacoes?: string | null
  /** Proposta ou Documento (contrato, termo...). */
  Tipo?: 'Proposta' | 'Documento' | string | null
  /** Prefixo gravado na criação (PRO, DOC...). */
  Prefixo?: string | null
  Numero?: number | null
  Revisao?: number | null
  /** false = revisão antiga (só consulta); a que vale é UltimaRevisaoId. */
  UltimaRevisao?: boolean
  UltimaRevisaoId?: number | null
  /** Quando o documento foi gerado do modelo e salvo na proposta. */
  DocumentoGeradoEm?: string | null
  /** Destinatário: contato do cliente. */
  PessoaContatoId?: number | null
  /** Modelo de documento usado. */
  ModeloDocumentoId?: number | null
  Data?: string | null
  DataExpiracao?: string | null
  Valor?: number | null
  Desconto?: number | null
  CustoFrete?: number | null
  ModalFrete?: string | null
  NumeroParcelas?: number | null
  PrazoEntrega?: string | null
  FormaPagamento?: string | null
  MoedaId?: number | null
  StatusAprovacao?: string | number | null
  ClienteId?: number | null
  NegocioId?: number | null
  Chave?: string | null
  Compartilhada?: boolean
  AceitaExternamente?: boolean
  StatusResposta?: string | number | null
  RespondidaEm?: string | null
  RespondidaPorNome?: string | null
  RespondidaPorEmail?: string | null
  MotivoRecusa?: string | null
  RespondidaIp?: string | null
  /** Aceite pelo link: assinatura (PNG) e SHA-256 do documento aceito. */
  AssinaturaAceite?: string | null
  AceiteDocumentoHash?: string | null
}

export interface ItemProposta {
  Id: number
  PropostaId: number
  ProdutoId?: number | null
  ProdutoNome?: string | null
  ProdutoCodigo?: string | null
  Quantidade?: number | null
  PrecoUnitario?: number | null
  Desconto?: number | null
  Total?: number | null
  Ordem: number
}

export interface ParcelaProposta {
  Id: number
  PropostaId: number
  Numero: number
  DataVencimento?: string | null
  Valor?: number | null
  Percentual?: number | null
  Descricao?: string | null
}

const NOMES_STATUS = ['Pendente', 'Aprovada', 'Rejeitada', 'EmRevisao']

/** O backend pode serializar o enum como texto ou número; normaliza para o nome. */
export function statusAprovacaoNome(v: string | number | null | undefined): string {
  // Nulo = nenhum fluxo exige aprovação (neutro), não "Pendente".
  if (v === null || v === undefined || v === '') return 'SemAprovacao'
  if (typeof v === 'number') return NOMES_STATUS[v] ?? 'SemAprovacao'
  return /^\d+$/.test(v) ? (NOMES_STATUS[Number(v)] ?? 'SemAprovacao') : v
}

export function statusAprovacaoVisual(v: string | number | null | undefined): { rotulo: string; tom: 'neutro' | 'sucesso' | 'perigo' | 'aviso' | 'info' } {
  switch (statusAprovacaoNome(v)) {
    case 'Aprovada': return { rotulo: 'Aprovada', tom: 'sucesso' }
    case 'Rejeitada': return { rotulo: 'Rejeitada', tom: 'perigo' }
    case 'EmRevisao': return { rotulo: 'Em revisão', tom: 'info' }
    case 'Pendente': return { rotulo: 'Pendente', tom: 'aviso' }
    default: return { rotulo: 'Sem aprovação', tom: 'neutro' }
  }
}

/** Os GET das rotas Entidade@Sub saem em camelCase (fora do OData); o front usa PascalCase. */
function paraPascal<T>(linha: unknown): T {
  if (!linha || typeof linha !== 'object' || Array.isArray(linha)) return linha as T
  const saida: Record<string, unknown> = {}
  for (const [k, v] of Object.entries(linha as Record<string, unknown>)) {
    saida[k.charAt(0).toUpperCase() + k.slice(1)] = v
  }
  return saida as T
}

/** Lista de uma rota; as rotas Entidade@Sub devolvem array puro (camelCase) e as demais { value: [] }. */
export async function listar<T>(path: string): Promise<T[]> {
  const r = await odataRequest<{ value?: T[] } | T[] | null>('GET', path)
  if (Array.isArray(r)) return r.map((x) => paraPascal<T>(x))
  return r?.value ?? []
}

/**
 * Lista TODAS as linhas de uma rota paginando de 100 em 100 (o servidor limita $top a 100).
 * `path` não pode ter $top/$skip e precisa de $orderby estável.
 */
export async function listarTodos<T>(path: string, maximo = 5000): Promise<T[]> {
  const sep = path.includes('?') ? '&' : '?'
  const todas: T[] = []
  for (let skip = 0; skip < maximo; skip += 100) {
    const pagina = await listar<T>(`${path}${sep}$top=100&$skip=${skip}`)
    todas.push(...pagina)
    if (pagina.length < 100) break
  }
  return todas
}

export interface Moeda { Id: number; Codigo: string; Simbolo?: string | null; Padrao?: boolean }

/** Prefixo padrão do tipo (o da empresa vem gravado na proposta). */
export function prefixoPadrao(tipo?: string | null): string {
  return tipo === 'Documento' ? 'DOC' : 'PRO'
}

/** Código exibido: PRO-252-1 (prefixo, número sequencial por empresa e revisão), igual ao do servidor. */
export function numeroDaProposta(p: { Id: number; Numero?: number | null; Prefixo?: string | null; Revisao?: number | null; Tipo?: string | null }): string {
  return `${p.Prefixo || prefixoPadrao(p.Tipo)}-${p.Numero ?? p.Id}-${p.Revisao ?? 1}`
}

function aspas(termo: string): string {
  return encodeURIComponent(termo.replace(/'/g, "''"))
}

export async function buscarClientes(termo: string): Promise<OpcaoBusca[]> {
  const filtro = termo ? `&$filter=contains(tolower(Nome),'${aspas(termo.toLowerCase())}')` : ''
  const r = await listar<{ Id: number; Nome: string }>(`Clientes${montarQuery({ $top: 15, $select: 'Id,Nome', $orderby: 'Nome' })}${filtro}`)
  return r.map((c) => ({ id: c.Id, texto: c.Nome }))
}

/** `filtrosCampo`: filtros dos campos de produto marcados "Usar como filtro" (campoId:valor). */
export async function buscarProdutos(termo: string, filtrosCampo: string[] = []): Promise<OpcaoBusca[]> {
  const filtro = termo ? `&$filter=contains(tolower(Nome),'${aspas(termo.toLowerCase())}')` : ''
  const extra = filtrosCampo.map((f) => `&campo=${encodeURIComponent(f)}`).join('')
  const r = await listar<{ Id: number; Nome: string; Codigo?: string | null; Preco: number; EhKit?: boolean }>(
    `Produtos${montarQuery({ $top: 15, $select: 'Id,Nome,Codigo,Preco,EhKit', $orderby: 'Nome' })}${filtro}${extra}`,
  )
  return r.map((p) => ({ id: p.Id, texto: p.Nome, extra: p }))
}

export async function buscarNegocios(termo: string): Promise<OpcaoBusca[]> {
  const filtro = termo ? `&$filter=contains(tolower(Titulo),'${aspas(termo.toLowerCase())}')` : ''
  const r = await listar<{ Id: number; Titulo: string; ClienteId: number }>(
    `Negocios${montarQuery({ $top: 15, $select: 'Id,Titulo,ClienteId', $orderby: 'Titulo' })}${filtro}`,
  )
  return r.map((n) => ({ id: n.Id, texto: n.Titulo, extra: n }))
}

/** Converte uma data ISO (ou null) para o valor de <input type="date">. */
export function paraInputData(iso: string | null | undefined): string {
  return iso ? iso.slice(0, 10) : ''
}

/** Converte o valor de <input type="date"> para ISO UTC (ou null). */
export function deInputData(v: string): string | null {
  return v ? `${v}T12:00:00Z` : null
}

/** Nome do arquivo no Content-Disposition (filename*=UTF-8'' tem preferência). */
function nomeDoArquivo(cabecalho: string | null, padrao: string): string {
  if (!cabecalho) return padrao
  const utf8 = /filename\*=UTF-8''([^;]+)/i.exec(cabecalho)
  if (utf8?.[1]) { try { return decodeURIComponent(utf8[1]) } catch { /* usa o simples */ } }
  const simples = /filename="?([^";]+)"?/i.exec(cabecalho)
  return simples?.[1] ?? padrao
}

/**
 * Baixa o PDF do documento (equipe: /odata/Propostas(id)/Pdf; cliente: /api/publico/propostas/{chave}/pdf)
 * e abre o "salvar como" do navegador.
 */
export async function baixarPdf(url: string, nomePadrao = 'proposta.pdf'): Promise<void> {
  const token = localStorage.getItem('token')
  const res = await fetch(url, { headers: token ? { Authorization: `Bearer ${token}` } : {} })
  if (!res.ok) {
    let mensagem = 'Não foi possível gerar o PDF.'
    try { const corpo = await res.json(); mensagem = corpo?.erro ?? corpo?.mensagem ?? corpo?.error?.message ?? mensagem } catch { /* sem corpo */ }
    throw new Error(mensagem)
  }
  const blob = await res.blob()
  const objeto = URL.createObjectURL(blob)
  const link = document.createElement('a')
  link.href = objeto
  link.download = nomeDoArquivo(res.headers.get('Content-Disposition'), nomePadrao)
  document.body.appendChild(link)
  link.click()
  link.remove()
  setTimeout(() => URL.revokeObjectURL(objeto), 5000)
}

/** Data (ano, mês, dia) no fuso da conta (Brasília por padrão), como número de dias desde 1970 (para contar dias de calendário). */
function diaNoFuso(d: Date): number {
  const partes = new Intl.DateTimeFormat('en-CA', { timeZone: fusoDaConta(), year: 'numeric', month: '2-digit', day: '2-digit' }).format(d)
  const [a, m, dia] = partes.split('-').map(Number)
  return Math.round(Date.UTC(a!, m! - 1, dia!) / 86_400_000)
}

/** "hoje", "ontem" ou "há N dias", em dias de calendário do fuso da conta. */
export function haQuantosDias(iso: string | null | undefined, agora = new Date()): string {
  if (!iso) return ''
  const d = new Date(iso)
  if (Number.isNaN(d.getTime())) return ''
  const dias = diaNoFuso(agora) - diaNoFuso(d)
  return dias <= 0 ? 'hoje' : dias === 1 ? 'ontem' : `há ${dias} dias`
}
/**
 * Aviso de validade enquanto o cliente não respondeu, em dias de calendário (fuso da conta):
 * "Vence hoje", "Vence amanhã", "Vence em N dias" (até 3 dias) e "Venceu em dd/mm".
 */
export function vencimentoProposta(dataExpiracao: string | null | undefined, agora = new Date()): { texto: string; tom: 'aviso' | 'perigo' } | null {
  if (!dataExpiracao) return null
  const fim = new Date(dataExpiracao)
  if (Number.isNaN(fim.getTime())) return null
  if (fim.getTime() <= agora.getTime())
    return { texto: `Venceu em ${fim.toLocaleDateString('pt-BR', { timeZone: fusoDaConta(), day: '2-digit', month: '2-digit' })}`, tom: 'perigo' }
  const dias = diaNoFuso(fim) - diaNoFuso(agora)
  if (dias > 3) return null
  return { texto: dias <= 0 ? 'Vence hoje' : dias === 1 ? 'Vence amanhã' : `Vence em ${dias} dias`, tom: 'aviso' }
}
