import { computed, ref } from 'vue'
import { ApiError, apiRequest } from '@/services/api'
import { usePermissoes } from '@/composables/usePermissoes'

export interface StatusAst { habilitado: boolean; configurado: boolean; modelo: string | null }

export interface ReferenciaAst { tipo: 'negocio' | 'proposta' | string; id: number; titulo: string }

export interface MensagemAst {
  papel: 'user' | 'assistant'
  texto: string
  referencias?: ReferenciaAst[]
  erro?: boolean
}

export interface ContagensBriefing {
  negociosAbertos: number; valorAberto: number; atividadesHoje: number; atividadesAtrasadas: number
  propostasVencendo: number; negociosEmRisco: number
}
/** atividadeId vem nas atividades (atrasadas e de hoje), para concluir ou reagendar direto do radar. */
export interface ItemRadar { tipo: string; titulo: string; detalhe: string | null; rota: string; nivel: 'risco' | 'atencao' | 'info'; quando: string | null; atividadeId?: number | null }
export interface ClienteDestaque { clienteId: number; nome: string; valorAberto: number; negocios: number; saude: number; resumo: string }
export interface Briefing {
  geradoEm: string; escopo: string; contagens: ContagensBriefing; frases: string[]
  radar: ItemRadar[]; clientes: ClienteDestaque[]
}

export type EscopoBriefing = 'meus' | 'equipe' | 'todos'

// Estado de módulo: header, painel do Ast, sidebar e Resumo compartilham a mesma conversa e o mesmo briefing.
const status = ref<StatusAst | null>(null)
const conversa = ref<MensagemAst[]>([])
const pensando = ref(false)
const painelAberto = ref(false)
const briefing = ref<Briefing | null>(null)
const briefingEscopo = ref<EscopoBriefing>('meus')
const carregandoBriefing = ref(false)
const erroBriefing = ref('')
let statusEmAndamento: Promise<void> | null = null

export const SUGESTOES_AST = [
  'Quais propostas vencem essa semana?',
  'Quais negócios estão em risco e por quê?',
  'Qual o melhor negócio para fechar este mês?',
  'Como está meu funil hoje?',
]

/** Módulo Ast ligado para o usuário (empresa e perfil). Desligado, nenhuma chamada a /api/ast é feita. */
const astLigado = () => usePermissoes().moduloAtivo('ast')
function carregarStatus(forcar = false): Promise<void> {
  if (!astLigado()) return Promise.resolve()
  if (status.value && !forcar) return Promise.resolve()
  if (statusEmAndamento) return statusEmAndamento
  statusEmAndamento = apiRequest<StatusAst>('GET', '/api/ast/status')
    .then((s) => { status.value = s })
    .catch(() => { status.value = { habilitado: false, configurado: false, modelo: null } })
    .finally(() => { statusEmAndamento = null })
  return statusEmAndamento
}

async function carregarBriefing(escopo: EscopoBriefing = briefingEscopo.value) {
  if (!astLigado()) return
  briefingEscopo.value = escopo
  carregandoBriefing.value = true
  erroBriefing.value = ''
  try {
    briefing.value = await apiRequest<Briefing>('GET', `/api/ast/briefing?escopo=${escopo}`)
  } catch (e) {
    erroBriefing.value = e instanceof Error ? e.message : 'Não foi possível montar o briefing.'
  } finally {
    carregandoBriefing.value = false
  }
}

/** Envia a pergunta ao Ast com o histórico da conversa e abre o painel. */
async function perguntar(texto: string) {
  const pergunta = texto.trim()
  if (!pergunta || pensando.value || !astLigado()) return
  painelAberto.value = true
  await carregarStatus()
  // Ast desligado: o painel mostra só o aviso, sem bolha de erro repetindo o mesmo texto.
  if (status.value && !(status.value.habilitado && status.value.configurado)) return
  const historico = conversa.value.filter((m) => !m.erro).slice(-10).map((m) => ({ papel: m.papel, texto: m.texto }))
  conversa.value.push({ papel: 'user', texto: pergunta })
  pensando.value = true
  try {
    const r = await apiRequest<{ resposta: string; referencias: ReferenciaAst[] }>('POST', '/api/ast/perguntar', { pergunta, historico })
    conversa.value.push({ papel: 'assistant', texto: r.resposta, referencias: r.referencias })
  } catch (e) {
    const msg = e instanceof ApiError || e instanceof Error ? e.message : 'O Ast não conseguiu responder agora.'
    conversa.value.push({ papel: 'assistant', texto: msg, erro: true })
  } finally {
    pensando.value = false
  }
}

function limparConversa() { conversa.value = [] }

export function useAst() {
  const moduloAtivo = computed(() => astLigado())
  const disponivel = computed(() => moduloAtivo.value && status.value?.habilitado === true && status.value.configurado)
  return {
    status, disponivel, moduloAtivo, conversa, pensando, painelAberto,
    briefing, briefingEscopo, carregandoBriefing, erroBriefing,
    carregarStatus, carregarBriefing, perguntar, limparConversa,
  }
}

/** Rota da tela de um registro citado pelo Ast. */
export function rotaReferencia(r: ReferenciaAst): string {
  return r.tipo === 'proposta' ? `/propostas/${r.id}` : `/negocios/${r.id}`
}
