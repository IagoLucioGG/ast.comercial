// Formulários externos: tipos, chamadas ao servidor e funções puras (link, iframe, montagem do envio).
import { apiRequest } from '@/services/api'

export interface CampoFormularioExterno {
  chave: string
  entidade: string
  nome: string
  rotulo: string
  tipo: string
  obrigatorio: boolean
  obrigatorioNoSistema: boolean
}

export interface FormularioExterno {
  id: number
  nome: string
  token: string
  habilitado: boolean
  titulo: string
  introducao: string | null
  mensagemAgradecimento: string | null
  urlRedirecionamento: string | null
  funilId: number
  etapaId: number
  responsavelId: number | null
  usuariosRodizio: number[]
  etiquetaId: number | null
  duplicados: 'UsarExistente' | 'CriarNovo'
  campos: CampoFormularioExterno[]
  totalEnvios: number
  ultimoEnvioEm: string | null
  criadoEm: string
}

export interface CampoDisponivel {
  chave: string
  entidade: string
  nome: string
  tipo: string
  personalizado: boolean
  obrigatorioNoSistema: boolean
  fixo: boolean
}

export interface EnvioFormularioExterno {
  id: number
  em: string
  clienteId: number
  clienteNome: string
  clienteNovo: boolean
  pessoaContatoId: number | null
  negocioId: number
  negocioTitulo: string
}

export interface EntradaFormularioExterno {
  nome: string
  titulo: string
  introducao: string | null
  mensagemAgradecimento: string | null
  urlRedirecionamento: string | null
  funilId: number
  etapaId: number
  responsavelId: number | null
  usuariosRodizio: number[]
  etiquetaId: number | null
  duplicados: string
  campos: { chave: string; rotulo: string; obrigatorio: boolean }[]
}

const BASE = '/api/formularios-externos'

export const formulariosExternosApi = {
  listar: () => apiRequest<{ urlBase: string | null; itens: FormularioExterno[] }>('GET', BASE),
  camposDisponiveis: () => apiRequest<CampoDisponivel[]>('GET', `${BASE}/campos-disponiveis`),
  criar: (dados: EntradaFormularioExterno) => apiRequest<FormularioExterno>('POST', BASE, dados),
  atualizar: (id: number, dados: EntradaFormularioExterno) => apiRequest<FormularioExterno>('PUT', `${BASE}/${id}`, dados),
  definirHabilitado: (id: number, habilitado: boolean) =>
    apiRequest<FormularioExterno>('POST', `${BASE}/${id}/${habilitado ? 'ativar' : 'desativar'}`),
  remover: (id: number) => apiRequest<void>('DELETE', `${BASE}/${id}`),
  envios: (id: number) => apiRequest<EnvioFormularioExterno[]>('GET', `${BASE}/${id}/envios?top=100`),
}

/** Endereço da página pública: usa o endereço configurado no servidor (App:UrlPublica) ou o do navegador. */
export function linkPublico(token: string, urlBase?: string | null, origem = typeof window !== 'undefined' ? window.location.origin : ''): string {
  const base = (urlBase || origem).replace(/\/+$/, '')
  return `${base}/f/${encodeURIComponent(token)}`
}

/** Código para colar no site do cliente. */
export function codigoIframe(link: string, titulo: string, altura = 720): string {
  const t = titulo.replace(/[&<>"]/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' })[c]!)
  return `<iframe src="${link}" title="${t}" width="100%" height="${altura}" style="border:0;max-width:640px" loading="lazy"></iframe>`
}

export const ROTULO_ENTIDADE: Record<string, string> = { Cliente: 'Cliente', PessoaContato: 'Contato', Negocio: 'Negócio' }

/** Resposta de um campo vazia (não entra no envio). */
export function respostaVazia(v: unknown): boolean {
  return v === undefined || v === null || (typeof v === 'string' && v.trim() === '') || (Array.isArray(v) && v.length === 0)
}

/** Só o que foi respondido vai ao servidor; booleano falso conta como resposta. */
export function montarValores(respostas: Record<string, unknown>): Record<string, unknown> {
  const saida: Record<string, unknown> = {}
  for (const [chave, v] of Object.entries(respostas)) {
    if (respostaVazia(v)) continue
    saida[chave] = typeof v === 'string' ? v.trim() : v
  }
  return saida
}

/** Troca de posição na lista (para os botões subir/descer). */
export function mover<T>(lista: T[], de: number, para: number): T[] {
  if (de < 0 || de >= lista.length || para < 0 || para >= lista.length) return lista
  const copia = [...lista]
  const [item] = copia.splice(de, 1)
  copia.splice(para, 0, item!)
  return copia
}

/** Só aceita redirecionar para http/https. */
export function urlRedirecionamentoSegura(url: string | null | undefined): string | null {
  if (!url) return null
  try {
    const u = new URL(url)
    return u.protocol === 'http:' || u.protocol === 'https:' ? u.toString() : null
  } catch { return null }
}
