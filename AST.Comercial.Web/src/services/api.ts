const BASE = ''

function headers(): Record<string, string> {
  const token = localStorage.getItem('token')
  const h: Record<string, string> = { 'Content-Type': 'application/json' }
  if (token) h['Authorization'] = `Bearer ${token}`
  return h
}

let refreshPromise: Promise<boolean> | null = null

async function tentarRefresh(): Promise<boolean> {
  const refreshToken = localStorage.getItem('refreshToken')
  if (!refreshToken) return false
  try {
    const res = await fetch(`${BASE}/api/autenticacao/refresh`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ refreshToken })
    })
    if (!res.ok) return false
    const data = await res.json()
    localStorage.setItem('token', data.token)
    if (data.refreshToken) localStorage.setItem('refreshToken', data.refreshToken)
    definirRestricao(data.restricao)
    return true
  } catch { return false }
}

/** Renova o token agora (ex.: depois de resolver a pendência de segurança, para o servidor reavaliar a sessão). */
export function renovarSessao(): Promise<boolean> {
  if (!refreshPromise) refreshPromise = tentarRefresh().finally(() => { refreshPromise = null })
  return refreshPromise
}

/** Pendência de segurança da sessão ("senha_expirada" ou "mfa_obrigatorio"); o servidor só libera o que a resolve. */
export const CHAVE_RESTRICAO = 'restricao'

export function definirRestricao(restricao?: string | null) {
  if (restricao) localStorage.setItem(CHAVE_RESTRICAO, restricao)
  else localStorage.removeItem(CHAVE_RESTRICAO)
}

/** 403 com { codigo } de restrição: guarda a pendência e leva à tela de resolução (o servidor já bloqueou o resto). */
function tratarRestricao(status: number, corpo: unknown) {
  if (status !== 403 || !corpo || typeof corpo !== 'object') return
  const codigo = (corpo as Record<string, unknown>).codigo
  if (codigo !== 'senha_expirada' && codigo !== 'mfa_obrigatorio') return
  definirRestricao(codigo)
  if (window.location.pathname !== '/acesso-restrito') window.location.assign('/acesso-restrito')
}

/**
 * Prazo de cada requisição. Sem ele, uma requisição que perde a conexão no meio (Wi-Fi que cai e volta)
 * podia ficar pendente para sempre e a tela parava em "Carregando...". Com o prazo, vira erro e a tela segue.
 */
export const PRAZO_REQUISICAO_MS = 30_000

function comPrazo(options: RequestInit): RequestInit {
  if (options.signal || typeof AbortSignal === 'undefined' || typeof AbortSignal.timeout !== 'function') return options
  return { ...options, signal: AbortSignal.timeout(PRAZO_REQUISICAO_MS) }
}

async function fetchComRefresh(url: string, opcoes: RequestInit): Promise<Response> {
  const options = comPrazo(opcoes)
  let res = await fetch(url, options)
  if (res.status === 401) {
    if (!refreshPromise) refreshPromise = tentarRefresh().finally(() => { refreshPromise = null })
    const sucesso = await refreshPromise
    if (sucesso) {
      const novoHeaders = { ...options.headers as Record<string, string>, 'Authorization': `Bearer ${localStorage.getItem('token')}` }
      res = await fetch(url, { ...options, headers: novoHeaders })
    }
  }
  return res
}

/**
 * Lança ApiError com a mensagem que o servidor enviou ({ erro, status }). Sem corpo legível,
 * cai no texto genérico "NNN em url".
 */
async function tratarErro(res: Response, url: string): Promise<never> {
  if (res.status === 401) {
    localStorage.removeItem('token')
    localStorage.removeItem('refreshToken')
    window.location.href = '/login'
  }
  const corpo = await lerCorpo(res).catch(() => null)
  tratarRestricao(res.status, corpo)
  throw new ApiError(res.status, mensagemDoCorpo(corpo, `${res.status} em ${url}`), corpo)
}

export interface ODataResponse<T> {
  value: T[]
  '@odata.count'?: number
}

export interface ODataParams {
  top?: number
  skip?: number
  filter?: string
  orderby?: string
  select?: string
  expand?: string
  count?: boolean
  /** Parâmetros que não são do OData (ex.: `campo=12:5`), já no formato chave=valor. */
  extras?: string[]
}

function buildQuery(params?: ODataParams): string {
  if (!params) return ''
  const parts: string[] = []
  if (params.top) parts.push(`$top=${params.top}`)
  if (params.skip) parts.push(`$skip=${params.skip}`)
  if (params.filter) parts.push(`$filter=${encodeURIComponent(params.filter)}`)
  if (params.orderby) parts.push(`$orderby=${params.orderby}`)
  if (params.select) parts.push(`$select=${params.select}`)
  if (params.expand) parts.push(`$expand=${params.expand}`)
  if (params.count) parts.push('$count=true')
  if (params.extras?.length) parts.push(...params.extras)
  return parts.length ? '?' + parts.join('&') : ''
}

export async function odataGet<T>(endpoint: string, params?: ODataParams): Promise<ODataResponse<T>> {
  const url = `${BASE}/odata/${endpoint}${buildQuery(params)}`
  const res = await fetchComRefresh(url, { headers: headers() })
  if (!res.ok) await tratarErro(res, url)
  return res.json()
}

export async function odataGetOne<T>(endpoint: string, id: number): Promise<T> {
  const url = `${BASE}/odata/${endpoint}(${id})`
  const res = await fetchComRefresh(url, { headers: headers() })
  if (!res.ok) await tratarErro(res, url)
  return res.json()
}

export async function odataPost<T>(endpoint: string, data: Partial<T>): Promise<T> {
  const url = `${BASE}/odata/${endpoint}`
  const res = await fetchComRefresh(url, { method: 'POST', headers: headers(), body: JSON.stringify(data) })
  if (!res.ok) await tratarErro(res, url)
  return res.json()
}

export async function odataPatch<T>(endpoint: string, id: number, data: Partial<T>): Promise<T> {
  const url = `${BASE}/odata/${endpoint}(${id})`
  const res = await fetchComRefresh(url, { method: 'PATCH', headers: headers(), body: JSON.stringify(data) })
  if (!res.ok) await tratarErro(res, url)
  return res.json()
}

export async function odataDelete(endpoint: string, id: number): Promise<void> {
  const url = `${BASE}/odata/${endpoint}(${id})`
  const res = await fetchComRefresh(url, { method: 'DELETE', headers: headers() })
  if (!res.ok) await tratarErro(res, url)
}

// ---------------------------------------------------------------------------
// API v2 (usada pelas telas novas): erro tipado, corpo vazio tolerado, consulta
// com query bruta ($apply, $expand aninhado) e ações OData.
// As funções acima continuam valendo para o código existente.
// ---------------------------------------------------------------------------

export class ApiError extends Error {
  status: number
  body: unknown
  constructor(status: number, message: string, body?: unknown) {
    super(message)
    this.name = 'ApiError'
    this.status = status
    this.body = body
  }
}

async function lerCorpo(res: Response): Promise<unknown> {
  const txt = await res.text()
  if (!txt) return null
  try { return JSON.parse(txt) } catch { return txt }
}

function mensagemDoCorpo(corpo: unknown, fallback: string): string {
  if (corpo && typeof corpo === 'object') {
    const o = corpo as Record<string, unknown>
    if (typeof o.erro === 'string') return o.erro
    if (typeof o.message === 'string') return o.message
    const err = o.error as Record<string, unknown> | undefined
    if (err && typeof err.message === 'string') return err.message
  }
  return fallback
}

/**
 * Requisição OData com erro tipado (ApiError). `path` é relativo a /odata/,
 * ex.: "Negocios(5)" ou "Negocios?$top=15&$filter=...". Já deve vir com a query codificada.
 */
type Metodo = 'GET' | 'POST' | 'PATCH' | 'PUT' | 'DELETE'

export function odataRequest<T>(method: Metodo, path: string, body?: unknown, cabecalhos?: Record<string, string>): Promise<T> {
  return requisitar<T>(method, `${BASE}/odata/${path}`, body, cabecalhos)
}

/** Requisição para rotas api/* (JSON em camelCase) com o mesmo tratamento de erro. `path` começa com "/api/". */
export function apiRequest<T>(method: Metodo, path: string, body?: unknown): Promise<T> {
  return requisitar<T>(method, `${BASE}${path}`, body)
}

async function requisitar<T>(method: Metodo, url: string, body?: unknown, cabecalhos?: Record<string, string>): Promise<T> {
  const res = await fetchComRefresh(url, {
    method,
    headers: { ...headers(), ...cabecalhos },
    body: body === undefined ? undefined : JSON.stringify(body),
  })
  if (res.status === 401) {
    localStorage.removeItem('token')
    localStorage.removeItem('refreshToken')
    window.location.href = '/login'
    throw new ApiError(401, 'Sessão expirada')
  }
  const corpo = await lerCorpo(res)
  if (!res.ok) {
    tratarRestricao(res.status, corpo)
    throw new ApiError(res.status, mensagemDoCorpo(corpo, `${res.status} em ${url}`), corpo)
  }
  return corpo as T
}

/** GET de coleção com query montada à mão (use encodeURIComponent nos valores). */
export function odataQuery<T>(path: string): Promise<ODataResponse<T>> {
  return odataRequest<ODataResponse<T>>('GET', path)
}

/** POST de ação OData: odata/Entidade(id)/Acao */
export function odataAction<T = unknown>(endpoint: string, id: number, acao: string, body?: unknown): Promise<T> {
  return odataRequest<T>('POST', `${endpoint}(${id})/${acao}`, body ?? {})
}

/** Monta "?$a=1&$b=2" codificando só os valores; ignora undefined/vazio. */
export function montarQuery(opcoes: Record<string, string | number | boolean | undefined | null>): string {
  const partes: string[] = []
  for (const [k, v] of Object.entries(opcoes)) {
    if (v === undefined || v === null || v === '') continue
    partes.push(`${k}=${encodeURIComponent(String(v))}`)
  }
  return partes.length ? '?' + partes.join('&') : ''
}

/**
 * Busca TODOS os itens de uma coleção paginando de 100 em 100 (o servidor limita $top a 100).
 * `path` NÃO deve conter $top nem $skip e DEVE ter $orderby estável (senão a paginação pode repetir ou perder itens).
 * Aceita tanto a resposta OData ({ value: [...] }) quanto as rotas "@" que devolvem array puro.
 * `maximo` limita o total de itens (padrão 2000) para evitar carregar tabelas enormes por engano.
 */
export async function odataTodos<T>(path: string, maximo = 2000, cabecalhos?: Record<string, string>): Promise<T[]> {
  const sep = path.includes('?') ? '&' : '?'
  const itens: T[] = []
  for (let skip = 0; skip < maximo; skip += 100) {
    const r = await odataRequest<unknown>('GET', `${path}${sep}$top=100&$skip=${skip}`, undefined, cabecalhos)
    const pagina: T[] = Array.isArray(r) ? (r as T[]) : (((r as { value?: T[] } | null)?.value) ?? [])
    itens.push(...pagina)
    if (pagina.length < 100) break
  }
  return itens
}

/** Cabeçalho só com o token (multipart: o navegador define o Content-Type com o boundary). */
function cabecalhoToken(): Record<string, string> {
  const token = localStorage.getItem('token')
  return token ? { Authorization: `Bearer ${token}` } : {}
}

/** Envia um arquivo (multipart, parte "arquivo") para uma rota api/*; devolve o JSON da resposta. */
export async function apiEnviarArquivo<T>(path: string, arquivo: File): Promise<T> {
  const corpo = new FormData()
  corpo.append('arquivo', arquivo, arquivo.name)
  const url = `${BASE}${path}`
  // Sem prazo curto: um arquivo grande numa conexão lenta passa de 30 s.
  const res = await fetchComRefresh(url, { method: 'POST', headers: cabecalhoToken(), body: corpo, signal: new AbortController().signal })
  if (!res.ok) await tratarErro(res, url)
  return (await lerCorpo(res)) as T
}

/** Busca uma imagem (ou arquivo) protegido por token e devolve um endereço local para <img src>. Quem chama libera com URL.revokeObjectURL. */
export async function apiUrlDoArquivo(path: string): Promise<string> {
  const url = `${BASE}${path}`
  const res = await fetchComRefresh(url, { headers: cabecalhoToken(), signal: new AbortController().signal })
  if (!res.ok) await tratarErro(res, url)
  return URL.createObjectURL(await res.blob())
}
/** Baixa um arquivo protegido por token e dispara o "salvar como" com o nome informado. */
export async function apiBaixarArquivo(path: string, nome: string): Promise<void> {
  const url = `${BASE}${path}`
  const res = await fetchComRefresh(url, { headers: cabecalhoToken(), signal: new AbortController().signal })
  if (!res.ok) await tratarErro(res, url)
  const objeto = URL.createObjectURL(await res.blob())
  const link = document.createElement('a')
  link.href = objeto
  link.download = nome
  document.body.appendChild(link)
  link.click()
  link.remove()
  setTimeout(() => URL.revokeObjectURL(objeto), 2000)
}
