import { computed, ref } from 'vue'
import { definirFusoConta } from './fusoConta'
import { definirRegiaoConta } from './formatosRegionais'
import { aplicarMarca, limparMarca } from './useMarca'
import type { MarcaConta } from './marca'

/** ganharPerder, reabrir e remanejar valem só para Negócio; mesclar, para Cliente, Contato e Negócio. */
export type AcaoPermissao = 'ver' | 'criar' | 'editar' | 'excluir' | 'ganharPerder' | 'reabrir' | 'remanejar' | 'mesclar'
export type EscopoVisibilidade = 'Todos' | 'Equipe' | 'Proprios'

/** Chaves do catálogo de entidades do servidor (Domain/Autorizacao/CatalogoEntidades.cs). */
export type EntidadeChave =
  | 'Cliente' | 'PessoaContato' | 'Negocio' | 'Atividade' | 'Proposta' | 'Produto' | 'ListaPreco' | 'Meta'
  | 'PainelRelatorio' | 'Importacao' | 'Etiqueta' | 'Funil' | 'Automacao' | 'Integracao' | 'Usuario' | 'Equipe'
  | 'Departamento' | 'Cargo' | 'Campo' | 'Formulario' | 'ModeloDocumento' | 'FluxoAprovacao' | 'Empresa'
  | 'CadastroAuxiliar'

export interface PermissaoEntidade {
  entidade: string
  podeVer: boolean
  podeCriar: boolean
  podeEditar: boolean
  podeExcluir: boolean
  escopo: EscopoVisibilidade
  escopoEditar?: EscopoVisibilidade
  escopoExcluir?: EscopoVisibilidade
  podeGanharPerder?: boolean
  podeReabrir?: boolean
  podeRemanejar?: boolean
  podeMesclar?: boolean
}

/** Permissões gerais do perfil (valem em qualquer tela). O Administrador tem todas. */
export interface PermissoesGeraisPerfil {
  exportar: boolean
  importar: boolean
  verAtividadesDeTodos: boolean
  configurarEtiquetas: boolean
  configurarGrades: boolean
  clientesDeNegociosDaEquipe?: boolean
}
export type PermissaoGeralChave = keyof PermissoesGeraisPerfil

/** Módulos da empresa. Com as vendas integradas ao ERP, Pedidos fica desativado para todos os perfis. */
interface ModulosEmpresa {
  pedidos: boolean
  vendasIntegradasErp: boolean
  nomeErp: string | null
  /** Ligado na empresa e no perfil do usuário. Ausente (servidor antigo) = ligado. */
  atividades?: boolean
  propostas?: boolean
  produtos?: boolean
  metas?: boolean
  relatorios?: boolean
  aprovacoes?: boolean
  ast?: boolean
}

export type ModuloSistema = 'atividades' | 'propostas' | 'pedidos' | 'produtos' | 'metas' | 'relatorios' | 'aprovacoes' | 'ast'

/** Módulo a que cada entidade do catálogo pertence (módulo desligado esconde a entidade para todos, inclusive o Administrador). */
const MODULO_DA_ENTIDADE: Record<string, ModuloSistema> = {
  Atividade: 'atividades', Proposta: 'propostas', Pedido: 'pedidos', Produto: 'produtos', ListaPreco: 'produtos',
  Meta: 'metas', PainelRelatorio: 'relatorios', FluxoAprovacao: 'aprovacoes',
}

/** Módulo a que a entidade pertence, se pertencer a algum. */
export function moduloDaEntidade(entidade: string): ModuloSistema | undefined {
  return MODULO_DA_ENTIDADE[entidade]
}

interface MinhasPermissoes {
  usuarioId: number | null
  /** Tipo base (Administrador/Gerente/Vendedor/Visualizador). */
  perfil: string
  perfilId?: number | null
  /** Nome do perfil de acesso do usuário. */
  perfilNome?: string
  administrador: boolean
  permissoes: PermissaoEntidade[]
  modulos?: ModulosEmpresa
  gerais?: PermissoesGeraisPerfil
  /** Fuso da conta (id IANA). */
  fusoHorario?: string
  /** Idioma/região da conta (formatos de número, moeda, data) e país do telefone. */
  idioma?: string
  pais?: string
  /** Marca da empresa (nome, cores, logo, favicon). */
  marca?: MarcaConta | null
  /** Presente quando a sessão é do suporte da plataforma. */
  suporte?: { modo: string; expiraEm: string | null } | null
  /** Usuários que dividem alguma equipe com o usuário logado (inclui ele). */
  equipe?: number[]
}

// Estado único (módulo): todas as telas compartilham a mesma cópia das permissões do usuário logado.
const dados = ref<MinhasPermissoes | null>(null)
const carregando = ref(false)
const falhou = ref(false)
let emAndamento: Promise<void> | null = null

function cabecalho(): Record<string, string> {
  const token = localStorage.getItem('token')
  return token ? { Authorization: `Bearer ${token}` } : {}
}

async function renovarToken(): Promise<boolean> {
  const refreshToken = localStorage.getItem('refreshToken')
  if (!refreshToken) return false
  try {
    const res = await fetch('/api/autenticacao/refresh', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ refreshToken }),
    })
    if (!res.ok) return false
    const corpo = await res.json()
    localStorage.setItem('token', corpo.token)
    if (corpo.refreshToken) localStorage.setItem('refreshToken', corpo.refreshToken)
    return true
  } catch {
    return false
  }
}

async function buscarMinhas(): Promise<MinhasPermissoes> {
  let res = await fetch('/api/permissoes/minhas', { headers: cabecalho() })
  if (res.status === 401 && (await renovarToken())) {
    res = await fetch('/api/permissoes/minhas', { headers: cabecalho() })
  }
  if (!res.ok) throw new Error(`${res.status} ao carregar permissões`)
  return (await res.json()) as MinhasPermissoes
}

/** Carrega (ou recarrega) as permissões do usuário logado. Chamadas simultâneas compartilham a mesma requisição. */
function carregar(forcar = false): Promise<void> {
  if (!forcar && dados.value) return Promise.resolve()
  if (emAndamento) return emAndamento
  carregando.value = true
  emAndamento = buscarMinhas()
    .then((r) => {
      dados.value = r
      definirFusoConta(r.fusoHorario)
      definirRegiaoConta(r.idioma, r.pais)
      aplicarMarca(r.marca)
      falhou.value = false
    })
    .catch(() => {
      // O servidor continua sendo a barreira real; sem as permissões a interface não esconde nada.
      falhou.value = true
    })
    .finally(() => {
      carregando.value = false
      emAndamento = null
    })
  return emAndamento
}

function limpar() {
  dados.value = null
  definirFusoConta(null)
  definirRegiaoConta(null, null)
  limparMarca()
  falhou.value = false
}

const mapaPorEntidade = computed(() => {
  const m = new Map<string, PermissaoEntidade>()
  for (const p of dados.value?.permissoes ?? []) m.set(p.entidade, p)
  return m
})

/**
 * Permissões do usuário logado.
 * - pode(entidade, acao): enquanto as permissões não carregaram (ou se falharam) devolve true,
 *   porque quem barra de verdade é o servidor (403); aqui só se evita mostrar o que o perfil não pode usar.
 */
export function usePermissoes() {
  const carregado = computed(() => dados.value !== null)
  const administrador = computed(() => dados.value?.administrador === true)
  const perfil = computed(() => dados.value?.perfil ?? '')

  const vendasIntegradas = computed(() => dados.value?.modulos?.vendasIntegradasErp === true)
  const nomeErp = computed(() => dados.value?.modulos?.nomeErp ?? null)

  /** Módulo ligado para o usuário (empresa e perfil). Sem dados carregados vale true: o servidor é quem recusa (403). */
  function moduloAtivo(modulo: ModuloSistema): boolean {
    return dados.value?.modulos?.[modulo] !== false
  }
  function pode(entidade: EntidadeChave | string, acao: AcaoPermissao = 'ver'): boolean {
    if (!dados.value) return true
    // Módulo desativado (na empresa ou no perfil) vale para todos, inclusive o Administrador na empresa
    const modulo = MODULO_DA_ENTIDADE[entidade]
    if (modulo && !moduloAtivo(modulo)) return false
    if (dados.value.administrador) return true
    const p = mapaPorEntidade.value.get(entidade)
    if (!p) return false
    switch (acao) {
      case 'ver': return p.podeVer
      case 'criar': return p.podeCriar
      case 'editar': return p.podeEditar
      case 'excluir': return p.podeExcluir
      case 'ganharPerder': return p.podeGanharPerder ?? p.podeEditar
      case 'reabrir': return p.podeReabrir ?? p.podeEditar
      case 'remanejar': return p.podeRemanejar ?? p.podeEditar
      case 'mesclar': return (p.podeMesclar ?? false) && p.podeEditar
    }
  }

  /**
   * Permissão geral do perfil (exportar, importar, etiquetas, abas e colunas). Sem dados carregados vale true:
   * o servidor é quem recusa (403).
   */
  function podeGeral(chave: PermissaoGeralChave): boolean {
    if (!dados.value || dados.value.administrador) return true
    return dados.value.gerais?.[chave] !== false
  }

  /**
   * Quais registros o perfil alcança na ação. O servidor confere o registro (403);
   * aqui serve para esconder botões quando dá para saber de antemão.
   */
  function escopo(entidade: EntidadeChave | string, acao: 'ver' | 'editar' | 'excluir' = 'ver'): EscopoVisibilidade {
    if (!dados.value || dados.value.administrador) return 'Todos'
    const p = mapaPorEntidade.value.get(entidade)
    if (!p) return 'Todos'
    if (acao === 'editar') return p.escopoEditar ?? p.escopo
    if (acao === 'excluir') return p.escopoExcluir ?? p.escopo
    return p.escopo
  }

  const perfilNome = computed(() => dados.value?.perfilNome ?? dados.value?.perfil ?? '')

  const equipe = computed<number[]>(() => dados.value?.equipe ?? (dados.value?.usuarioId ? [dados.value.usuarioId] : []))

  /** Sessão do suporte da plataforma (modo e validade do token); nulo numa sessão comum. */
  const suporte = computed(() => dados.value?.suporte ?? null)
  return { carregar, limpar, pode, podeGeral, escopo, moduloAtivo, carregado, carregando, falhou, administrador, perfil, perfilNome, vendasIntegradas, nomeErp, equipe, suporte }
}
