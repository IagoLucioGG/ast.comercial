// Integrações prontas: RD Station, chaves de API, REST hooks (Zapier, Make, n8n) e agenda .ics.
// Tipos, chamadas ao servidor e funções puras (endereços, mapeamento, exemplos de uso).
import { apiRequest } from '@/services/api'

export interface MapeamentoRd { origem: string; destino: string }
export interface ConexaoRd {
  id: number
  nome: string
  habilitado: boolean
  token: string
  caminho: string
  funilId: number
  etapaId: number
  responsavelId: number | null
  usuariosRodizio: number[]
  etiquetaId: number | null
  duplicados: 'UsarExistente' | 'CriarNovo'
  mapeamento: MapeamentoRd[]
  totalRecebidos: number
  ultimoRecebimentoEm: string | null
  ultimoErro: string | null
  ultimoErroEm: string | null
  criadoEm: string
}
export interface EntradaConexaoRd {
  nome: string
  funilId: number
  etapaId: number
  responsavelId: number | null
  usuariosRodizio: number[]
  etiquetaId: number | null
  duplicados: string
  mapeamento: MapeamentoRd[]
}
export interface OpcaoRd { valor: string; rotulo: string }
export interface CamposRd { origens: OpcaoRd[]; destinos: OpcaoRd[]; padrao: MapeamentoRd[] }

export interface ChaveApi {
  id: number
  nome: string
  prefixo: string
  usuarioId: number
  usuarioNome: string | null
  criadaEm: string
  ultimoUsoEm: string | null
  revogadaEm: string | null
}
export interface AssinaturaHook {
  id: number
  evento: string
  entidade: string
  url: string
  criadaEm: string
  usuarioId: number
  falhasSeguidas: number
  ultimaEntregaEm: string | null
}
export interface EntregaHook {
  id: number
  identificador: string
  evento: string
  entidade: string
  registroId: number
  status: 'Pendente' | 'Enviada' | 'Falhou'
  tentativas: number
  ultimoStatusHttp: number | null
  ultimoErro: string | null
  criadoEm: string
  enviadaEm: string | null
  proximaTentativaEm: string
}
export interface LinkAgenda { ativo: boolean; caminho: string | null; token: string | null }

const BASE = '/api/integracoes-prontas'
export const integracoesProntasApi = {
  rd: {
    listar: () => apiRequest<{ urlBase: string | null; conexoes: ConexaoRd[] }>('GET', `${BASE}/rd-station`),
    campos: () => apiRequest<CamposRd>('GET', `${BASE}/rd-station/campos`),
    criar: (d: EntradaConexaoRd) => apiRequest<ConexaoRd>('POST', `${BASE}/rd-station`, d),
    atualizar: (id: number, d: EntradaConexaoRd) => apiRequest<ConexaoRd>('PUT', `${BASE}/rd-station/${id}`, d),
    definirHabilitada: (id: number, ligada: boolean) => apiRequest<ConexaoRd>('POST', `${BASE}/rd-station/${id}/${ligada ? 'ativar' : 'desativar'}`),
    regenerarToken: (id: number) => apiRequest<ConexaoRd>('POST', `${BASE}/rd-station/${id}/regenerar-token`),
    remover: (id: number) => apiRequest<void>('DELETE', `${BASE}/rd-station/${id}`),
  },
  chaves: {
    listar: () => apiRequest<ChaveApi[]>('GET', `${BASE}/chaves-api`),
    criar: (nome: string, usuarioId: number) => apiRequest<{ chave: ChaveApi; valor: string }>('POST', `${BASE}/chaves-api`, { nome, usuarioId }),
    revogar: (id: number) => apiRequest<void>('DELETE', `${BASE}/chaves-api/${id}`),
  },
  hooks: {
    listar: () => apiRequest<AssinaturaHook[]>('GET', `${BASE}/hooks`),
    entregas: (id: number) => apiRequest<EntregaHook[]>('GET', `${BASE}/hooks/${id}/entregas?top=30`),
    cancelar: (id: number) => apiRequest<void>('DELETE', `${BASE}/hooks/${id}`),
  },
}
export const agendaApi = {
  obter: () => apiRequest<LinkAgenda>('GET', '/api/minha-agenda'),
  gerar: () => apiRequest<LinkAgenda>('POST', '/api/minha-agenda'),
  revogar: () => apiRequest<void>('DELETE', '/api/minha-agenda'),
}

/** Endereço público (webhook do RD, feed .ics): usa o endereço configurado no servidor (App:UrlPublica) ou o do navegador. */
export function urlPublica(caminho: string, urlBase?: string | null, origem = typeof window !== 'undefined' ? window.location.origin : ''): string {
  return `${(urlBase || origem).replace(/\/+$/, '')}${caminho}`
}

/** Mesmo endereço no esquema webcal://, que abre direto no aplicativo de calendário. */
export function paraWebcal(url: string): string {
  return url.replace(/^https?:\/\//i, 'webcal://')
}

/** Mostra só o começo e o fim do token, para a lista não expor o segredo inteiro. */
export function tokenResumido(token: string): string {
  return token.length <= 12 ? token : `${token.slice(0, 6)}…${token.slice(-4)}`
}

/** Linhas do mapeamento sem origem ou destino em branco e sem destino repetido (vale a última). */
export function limparMapeamento(linhas: MapeamentoRd[]): MapeamentoRd[] {
  const porDestino = new Map<string, MapeamentoRd>()
  for (const l of linhas) {
    const origem = l.origem.trim()
    const destino = l.destino.trim()
    if (origem && destino) porDestino.set(destino, { origem, destino })
  }
  return [...porDestino.values()]
}

/** Exemplo de configuração de um gatilho (REST hook) para colar no Zapier, Make ou n8n. */
export function exemploCurl(urlBase: string): string {
  const base = urlBase.replace(/\/+$/, '')
  return [
    `curl -X POST ${base}/api/hooks \\`,
    `  -H "X-Api-Key: SUA_CHAVE" -H "Content-Type: application/json" \\`,
    `  -d '{"entidade":"Negocio","evento":"Criado","url":"https://hooks.zapier.com/..."}'`,
  ].join('\n')
}

export const ROTULO_STATUS_ENTREGA: Record<EntregaHook['status'], string> = { Pendente: 'Aguardando', Enviada: 'Enviada', Falhou: 'Falhou' }

export const ROTULO_ENTIDADE_HOOK: Record<string, string> = {
  Cliente: 'Cliente', PessoaContato: 'Contato', Negocio: 'Negócio', Atividade: 'Atividade', Proposta: 'Proposta',
}
