import { ApiError } from '@/services/api'

export type EscopoChave = 'Todos' | 'Equipe' | 'Proprios'

export interface EntidadeCatalogo {
  chave: string
  rotulo: string
  grupo: string
  /** Escopo (próprios/equipe/todos) aplicado pelo servidor nesta entidade. */
  suportaEscopo: boolean
  /** Negócio: tem as ações próprias Ganhar/Perder e Reabrir. */
  acoesNegocio: boolean
  /** Cliente, Contato e Negócio: tem a ação Mesclar (duplicados). */
  acaoMesclar?: boolean
}

/** Permissões gerais do perfil (valem em qualquer entidade). */
export interface PermissoesGerais {
  exportar: boolean
  importar: boolean
  verAtividadesDeTodos: boolean
  configurarEtiquetas: boolean
  configurarGrades: boolean
  /** Escopos Equipe e Próprios de clientes e contatos incluem os ligados a negócios do escopo. Desligada por padrão. */
  clientesDeNegociosDaEquipe?: boolean
}

export interface PerfilAcesso {
  id: number
  nome: string
  descricao: string | null
  administrador: boolean
  padrao: boolean
  base: string
  ordem: number
  usuarios: number
  gerais: PermissoesGerais
  /** Módulos desligados no perfil (chaves de ModuloChave). */
  modulosDesativados: string[]
}

export type ModuloChave = 'atividades' | 'propostas' | 'pedidos' | 'produtos' | 'metas' | 'relatorios' | 'aprovacoes' | 'ast'

/** Módulo do sistema e se está ligado para a empresa toda. */
export interface ModuloEmpresa {
  chave: ModuloChave
  rotulo: string
  ativo: boolean
  /** Pedidos desligado porque as vendas são integradas ao ERP (não é escolha da tela). */
  bloqueadoPeloErp: boolean
}

export interface LinhaPermissao {
  perfilId: number
  entidade: string
  podeVer: boolean
  podeCriar: boolean
  podeEditar: boolean
  podeExcluir: boolean
  escopo: EscopoChave
  escopoEditar: EscopoChave
  escopoExcluir: EscopoChave
  podeGanharPerder: boolean
  podeReabrir: boolean
  /** Negócio: pode mover para outro funil. */
  podeRemanejar: boolean
  /** Cliente, Contato e Negócio: pode mesclar duplicados. */
  podeMesclar: boolean
}

export const ESCOPOS: { chave: EscopoChave; rotulo: string }[] = [
  { chave: 'Todos', rotulo: 'Todos' },
  { chave: 'Equipe', rotulo: 'Da equipe' },
  { chave: 'Proprios', rotulo: 'Próprios' },
]

/** Todos > Equipe > Próprios (mesma regra do servidor). */
export const amplitude = (e: EscopoChave) => (e === 'Todos' ? 3 : e === 'Equipe' ? 2 : 1)

async function chamar<T>(metodo: 'GET' | 'PUT' | 'POST' | 'DELETE', url: string, corpo?: unknown): Promise<T> {
  const token = localStorage.getItem('token')
  const res = await fetch(url, {
    method: metodo,
    headers: {
      'Content-Type': 'application/json',
      ...(token ? { Authorization: `Bearer ${token}` } : {}),
    },
    body: corpo === undefined ? undefined : JSON.stringify(corpo),
  })
  const texto = await res.text()
  let dados: unknown = null
  try { dados = texto ? JSON.parse(texto) : null } catch { dados = texto }
  if (!res.ok) {
    const msg = dados && typeof dados === 'object' && typeof (dados as { erro?: unknown }).erro === 'string'
      ? (dados as { erro: string }).erro
      : `Erro ${res.status} ao acessar as permissões.`
    throw new ApiError(res.status, msg, dados)
  }
  return dados as T
}

export const carregarCatalogo = () => chamar<EntidadeCatalogo[]>('GET', '/api/permissoes/catalogo')

export const listarPerfis = () => chamar<PerfilAcesso[]>('GET', '/api/permissoes/perfis')

export const criarPerfil = (nome: string, descricao: string | null, copiarDeId: number | null) =>
  chamar<PerfilAcesso>('POST', '/api/permissoes/perfis', { nome, descricao, copiarDeId })

export const atualizarPerfil = (id: number, nome: string, descricao: string | null) =>
  chamar<PerfilAcesso>('PUT', `/api/permissoes/perfis/${id}`, { nome, descricao })

export const excluirPerfil = (id: number, transferirPara: number | null) =>
  chamar<void>('DELETE', `/api/permissoes/perfis/${id}${transferirPara ? `?transferirPara=${transferirPara}` : ''}`)

export const salvarGerais = (id: number, gerais: PermissoesGerais) =>
  chamar<PerfilAcesso>('PUT', `/api/permissoes/perfis/${id}/gerais`, gerais)

export const salvarModulosDoPerfil = (id: number, desativados: string[]) =>
  chamar<PerfilAcesso>('PUT', `/api/permissoes/perfis/${id}/modulos`, { desativados })
export const carregarModulosEmpresa = () => chamar<{ modulos: ModuloEmpresa[]; nomeErp: string | null }>('GET', '/api/permissoes/modulos')
export const salvarModulosEmpresa = (desativados: string[]) =>
  chamar<{ modulos: ModuloEmpresa[]; nomeErp: string | null }>('PUT', '/api/permissoes/modulos', { desativados })

export async function carregarMatriz(perfilId: number): Promise<LinhaPermissao[]> {
  const r = await chamar<{ permissoes: LinhaPermissao[] }>('GET', `/api/permissoes?perfilId=${perfilId}`)
  return r.permissoes
}

export async function salvarMatriz(linhas: LinhaPermissao[]): Promise<LinhaPermissao[]> {
  const r = await chamar<{ permissoes: LinhaPermissao[] }>('PUT', '/api/permissoes', { permissoes: linhas })
  return r.permissoes
}
