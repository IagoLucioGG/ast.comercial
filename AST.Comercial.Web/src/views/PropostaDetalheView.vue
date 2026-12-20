<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import UiTabs, { type AbaConfig } from '@/components/ui/UiTabs.vue'
import UiBadge from '@/components/ui/UiBadge.vue'
import UiMenu from '@/components/ui/UiMenu.vue'
import PropostaItensTab from '@/components/propostas/PropostaItensTab.vue'
import PropostaParcelasTab from '@/components/propostas/PropostaParcelasTab.vue'
import PropostaDocumentoTab from '@/components/propostas/PropostaDocumentoTab.vue'
import PropostaRevisoesTab from '@/components/propostas/PropostaRevisoesTab.vue'
import PropostaEnviosTab from '@/components/propostas/PropostaEnviosTab.vue'
import EnviarPropostaModal from '@/components/propostas/EnviarPropostaModal.vue'
import PropostaAssinaturaTab from '@/components/propostas/PropostaAssinaturaTab.vue'
import EnviarAssinaturaModal from '@/components/propostas/EnviarAssinaturaModal.vue'
import CamposExtrasFormulario from '@/components/shared/CamposExtrasFormulario.vue'
import GerarPedidoBotao from '@/components/pedidos/GerarPedidoBotao.vue'
import PropostaAprovacaoBloco from '@/components/aprovacoes/PropostaAprovacaoBloco.vue'
import DecisaoModal from '@/components/aprovacoes/DecisaoModal.vue'
import { apiAprov, type Solicitacao } from '@/components/aprovacoes/aprovacaoApi'
import { ApiError, odataAction, odataRequest, montarQuery } from '@/services/api'
import { useToast } from '@/composables/useToast'
import { obterAssinatura, statusAssinatura, type AssinaturaProposta } from '@/composables/useAssinaturaApi'
import { useAuthStore } from '@/stores/auth'
import { useFunisStore } from '@/stores/funis'
import {
  listarTodos, numeroDaProposta, vencimentoProposta, haQuantosDias, statusAprovacaoNome, statusAprovacaoVisual, paraInputData, deInputData,
  type Proposta, type ItemProposta, type ParcelaProposta, type Moeda,
} from '@/composables/usePropostaApi'
import { usePropostaTotais, formatarMoeda, arredondar, registrarSimbolos } from '@/composables/usePropostaTotais'

const route = useRoute()
const router = useRouter()
const toast = useToast()

const id = computed(() => Number(route.params.id))
// Funil do negócio com "Abrir propostas em tela cheia": a proposta ocupa a tela, sem o menu, com botão de sair.
const funis = useFunisStore()
const telaCheia = ref(false)
async function verificarTelaCheia(p: Proposta) {
  telaCheia.value = false
  if (!p.NegocioId) return
  try {
    const [n] = await Promise.all([
      odataRequest<{ FunilId?: number }>('GET', `Negocios(${p.NegocioId})${montarQuery({ $select: 'Id,FunilId' })}`),
      funis.carregar(),
    ])
    telaCheia.value = funis.funilPorId(Number(n.FunilId))?.abrirPropostasEmTelaCheia === true
  } catch { telaCheia.value = false }
}
function sairDaTelaCheia() { router.push(proposta.value?.NegocioId ? `/negocios/${proposta.value.NegocioId}` : '/propostas') }
const proposta = ref<Proposta | null>(null)
const itens = ref<ItemProposta[]>([])
const parcelas = ref<ParcelaProposta[]>([])
const clienteNome = ref('')
const moeda = ref('')
const carregando = ref(true)
const erro = ref('')
const aba = ref('itens')
const versaoDoc = ref(0)
const modeloInicial = ref<number | null>(Number(route.query.modelo) || null)

// Campos monetários editáveis das condições (separados para cálculo em tempo real)
const desconto = ref<number>(0)
const frete = ref<number>(0)
const totais = usePropostaTotais(itens, desconto, frete)

const abas = computed<AbaConfig[]>(() => [
  // Itens e parcelas na mesma aba: o vendedor monta o preço e o pagamento juntos.
  { chave: 'itens', rotulo: 'Itens e pagamento', icone: 'mdi-format-list-bulleted', contador: itens.value.length },
  { chave: 'condicoes', rotulo: 'Resumo / Condições', icone: 'mdi-clipboard-text-outline' },
  { chave: 'documento', rotulo: 'Documento', icone: 'mdi-file-document-outline' },
  { chave: 'envios', rotulo: 'Envios', icone: 'mdi-send-outline' },
  ...(assinatura.value?.disponivel || assinatura.value?.atual ? [{ chave: 'assinatura', rotulo: 'Assinatura', icone: 'mdi-draw-pen' }] : []),
  { chave: 'revisoes', rotulo: 'Revisões', icone: 'mdi-history' },
])

// Revisão antiga: só consulta (o servidor também barra qualquer gravação).
const somenteLeitura = computed(() => proposta.value?.UltimaRevisao === false)
const codigoAtual = ref('')
async function carregarCodigoAtual(p: Proposta) {
  codigoAtual.value = ''
  if (p.UltimaRevisao !== false || !p.UltimaRevisaoId) return
  try {
    const a = await odataRequest<Proposta>('GET', `Propostas(${p.UltimaRevisaoId})${montarQuery({ $select: 'Id,Numero,Prefixo,Revisao,Tipo' })}`)
    codigoAtual.value = numeroDaProposta(a)
  } catch { codigoAtual.value = '' }
}

// Sem status gravado = nenhum fluxo de aprovação exige aprovação desta proposta.
const statusNome = computed(() => {
  const v = proposta.value?.StatusAprovacao
  return v === null || v === undefined || v === '' ? null : statusAprovacaoNome(v)
})
const status = computed(() => statusNome.value === null
  ? { rotulo: 'Sem aprovação necessária', tom: 'neutro' as const }
  : statusAprovacaoVisual(proposta.value?.StatusAprovacao))
const linkPublico = computed(() =>
  proposta.value?.Chave ? `${window.location.origin}/p/${proposta.value.Chave}` : '')

// ---------- carregamento ----------
async function carregar() {
  carregando.value = true
  erro.value = ''
  try {
    const p = await odataRequest<Proposta>('GET', `Propostas(${id.value})`)
    proposta.value = p
    await verificarTelaCheia(p)
    preencherForm(p)
    desconto.value = Number(p.Desconto ?? 0)
    frete.value = Number(p.CustoFrete ?? 0)
    const [its, pcs] = await Promise.all([
      listarTodos<ItemProposta>(`Propostas@Produtos${montarQuery({ $filter: `PropostaId eq ${id.value}`, $orderby: 'Ordem,Id' })}`),
      listarTodos<ParcelaProposta>(`Propostas@Parcelas${montarQuery({ $filter: `PropostaId eq ${id.value}`, $orderby: 'Numero,Id' })}`),
    ])
    itens.value = its
    parcelas.value = pcs
    carregarComplementos(p)
    carregarCodigoAtual(p)
    carregarAprovacao()
    carregarResumoEnvios()
    carregarAssinatura()
  } catch (e) {
    erro.value = e instanceof ApiError && e.status === 404 ? 'Proposta não encontrada.' : (e instanceof Error ? e.message : 'Falha ao carregar a proposta.')
  } finally {
    carregando.value = false
  }
}

async function carregarComplementos(p: Proposta) {
  clienteNome.value = ''
  if (p.ClienteId) {
    try {
      const c = await odataRequest<{ Nome: string }>('GET', `Clientes(${p.ClienteId})${montarQuery({ $select: 'Nome' })}`)
      clienteNome.value = c.Nome
    } catch { /* o cabeçalho funciona sem o nome */ }
  }
  try {
    // Moeda da proposta (ou a padrão da empresa); os símbolos vêm do cadastro de moedas
    const moedas = await listarTodos<Moeda>(`Moedas${montarQuery({ $orderby: 'Id' })}`)
    registrarSimbolos(moedas)
    const m = moedas.find((x) => x.Id === p.MoedaId) ?? (p.MoedaId ? undefined : moedas.find((x) => x.Padrao))
    moeda.value = m?.Codigo ?? ''
  } catch { moeda.value = '' /* sem moeda conhecida mostra só o número */ }
}

// ---------- sincronização de totais ----------
const servidorRecalcula = ref<boolean | null>(null)
const divergencia = ref(false)
let temporizador: ReturnType<typeof setTimeout> | null = null

function agendarSincronia() {
  versaoDoc.value++
  if (somenteLeitura.value) return
  if (temporizador) clearTimeout(temporizador)
  temporizador = setTimeout(sincronizar, 600)
}

/** Salva o total calculado no cliente e pede ao servidor o recálculo final (se existir). */
async function sincronizar() {
  if (!proposta.value) return
  try {
    const r = await odataAction<Proposta | null>('Propostas', id.value, 'Recalcular')
    servidorRecalcula.value = true
    if (r && typeof r.Valor === 'number') {
      proposta.value.Valor = r.Valor
      divergencia.value = Math.abs(arredondar(r.Valor) - totais.total.value) > 0.005
    }
    await recarregarAprovacao(true)
  } catch (e) {
    if (e instanceof ApiError && [404, 405, 501].includes(e.status)) {
      // Recalcular ainda não existe no servidor: grava o total do navegador
      servidorRecalcula.value = false
      try {
        await odataRequest('PATCH', `Propostas(${id.value})`, { Valor: totais.total.value })
        proposta.value.Valor = totais.total.value
      } catch (e2) {
        toast.error(e2 instanceof Error ? e2.message : 'Não foi possível gravar o valor total.')
      }
    } else {
      toast.error(e instanceof Error ? e.message : 'Não foi possível recalcular a proposta.')
    }
  }
}

onBeforeUnmount(() => { if (temporizador) clearTimeout(temporizador) })

// ---------- aprovação (fluxos) ----------
const solicitacoes = ref<Solicitacao[]>([])
const carregandoAprov = ref(false)
const erroAprov = ref('')
const emFluxo = computed(() => solicitacoes.value[0]?.situacao === 'EmAndamento')

async function carregarAprovacao() {
  carregandoAprov.value = true
  erroAprov.value = ''
  try {
    solicitacoes.value = await apiAprov<Solicitacao[]>('GET', `/api/aprovacoes/historico?entidade=Proposta&id=${id.value}`)
  } catch (e) {
    erroAprov.value = e instanceof Error ? e.message : 'Não foi possível carregar a aprovação.'
  } finally {
    carregandoAprov.value = false
  }
}

/** Relê status/compartilhamento da proposta e a trilha (o servidor reavalia os fluxos ao salvar). */
async function recarregarAprovacao(avisar = false) {
  if (!proposta.value) return
  const antes = statusNome.value
  try {
    const p = await odataRequest<Proposta>('GET', `Propostas(${id.value})${montarQuery({ $select: 'StatusAprovacao,AprovadorId,Compartilhada,Chave,Valor,StatusResposta' })}`)
    Object.assign(proposta.value, p)
  } catch { /* o bloco mostra o estado carregado por último */ }
  await carregarAprovacao()
  if (avisar && antes !== 'Pendente' && statusNome.value === 'Pendente')
    toast.info('Esta proposta se enquadra em um fluxo de aprovação e foi enviada para aprovação.')
}

const bloqueioCompartilhar = computed(() => {
  if (statusNome.value === 'Pendente')
    return 'Esta proposta está aguardando aprovação e só pode ser compartilhada depois de aprovada.'
  if (statusNome.value === 'Rejeitada' && respostaNome.value !== 'Recusada')
    return 'Esta proposta foi rejeitada na aprovação. Ajuste-a e solicite uma nova aprovação para poder compartilhar.'
  return ''
})

const solicitando = ref(false)
async function solicitarAprovacao() {
  solicitando.value = true
  try {
    await odataAction('Propostas', id.value, 'SolicitarAprovacao', {})
    toast.success('Aprovação solicitada.')
    await recarregarAprovacao()
  } catch (e) {
    toast.error(e instanceof Error ? e.message : 'Não foi possível solicitar a aprovação.')
  } finally {
    solicitando.value = false
  }
}

// ---------- ações ----------
const executando = ref(false)
const modalDecisao = ref(false)
const modoDecisao = ref<'aprovar' | 'rejeitar'>('aprovar')

function pedirDecisao(modo: 'aprovar' | 'rejeitar') {
  // Aprovar sem fluxo em andamento mantém o clique único; rejeitar sempre pede o motivo.
  if (modo === 'aprovar' && !emFluxo.value) { decidir('aprovar', ''); return }
  modoDecisao.value = modo
  modalDecisao.value = true
}

async function decidir(modo: 'aprovar' | 'rejeitar', comentario: string) {
  if (!proposta.value) return
  executando.value = true
  try {
    await odataAction('Propostas', id.value, modo === 'aprovar' ? 'Aprovar' : 'Rejeitar', comentario ? { comentario } : {})
    modalDecisao.value = false
    await recarregarAprovacao()
    toast.success(modo === 'aprovar'
      ? (statusNome.value === 'Aprovada' ? 'Proposta aprovada.' : 'Nível aprovado. A proposta segue para o próximo nível.')
      : 'Proposta rejeitada.')
  } catch (e) {
    // 403 (não é aprovador do nível) e 422 (comentário obrigatório etc.) trazem mensagem legível
    modalDecisao.value = false
    toast.error(e instanceof Error ? e.message : 'Não foi possível registrar a decisão.')
    await recarregarAprovacao()
  } finally {
    executando.value = false
  }
}

const compartilhando = ref(false)
async function compartilhar() {
  if (!proposta.value) return
  compartilhando.value = true
  try {
    const r = await odataAction<{ chave?: string; url?: string }>('Propostas', id.value, 'Compartilhar')
    if (!r?.chave) throw new Error('O servidor não devolveu a chave de compartilhamento.')
    proposta.value.Chave = r.chave
    proposta.value.Compartilhada = true
    toast.success('Link gerado.')
  } catch (e) {
    if (e instanceof ApiError && [404, 405, 501].includes(e.status)) {
      toast.error('O compartilhamento ainda não está disponível no servidor.')
    } else {
      toast.error(e instanceof Error ? e.message : 'Não foi possível gerar o link.')
    }
  } finally {
    compartilhando.value = false
  }
}

async function copiarLink() {
  try {
    await navigator.clipboard.writeText(linkPublico.value)
    toast.success('Link copiado.')
  } catch {
    toast.warning('Não foi possível copiar automaticamente. Selecione o link e copie.')
  }
}

// ---------- condições ----------
const form = ref({
  FormaPagamento: '', PrazoEntrega: '', ModalFrete: '', Observacoes: '', Validade: '', NumeroParcelas: '' as string | number,
  PessoaContatoId: null as number | null,
})
/** Contatos do cliente da proposta (destinatário). */
const contatos = ref<{ Id: number; Nome: string }[]>([])
async function carregarContatos(clienteId?: number | null) {
  contatos.value = []
  if (!clienteId) return
  try {
    contatos.value = await listarTodos<{ Id: number; Nome: string }>(`PessoasContato${montarQuery({ $filter: `ClienteId eq ${clienteId}`, $select: 'Id,Nome', $orderby: 'Nome,Id' })}`)
  } catch { contatos.value = [] }
}
function preencherForm(p: Proposta) {
  carregarContatos(p.ClienteId)
  form.value = {
    PessoaContatoId: p.PessoaContatoId ?? null,
    FormaPagamento: p.FormaPagamento ?? '',
    PrazoEntrega: p.PrazoEntrega ?? '',
    ModalFrete: p.ModalFrete ?? '',
    Observacoes: p.Observacoes ?? '',
    Validade: paraInputData(p.DataExpiracao),
    NumeroParcelas: p.NumeroParcelas ?? '',
  }
}

const salvandoCondicoes = ref(false)
// A aba Condições edita os campos do sistema da proposta; do formulário vêm os personalizados.
const FIXOS_PROPOSTA = ['Titulo', 'ClienteId', 'NegocioId', 'Data', 'Numero', 'Valor', 'Desconto', 'CustoFrete', 'FormaPagamento', 'PrazoEntrega', 'ModalFrete', 'Observacoes', 'DataExpiracao', 'NumeroParcelas', 'Tipo', 'Prefixo', 'Revisao', 'PessoaContatoId', 'ModeloDocumentoId']
const extrasRef = ref<InstanceType<typeof CamposExtrasFormulario> | null>(null)
// Formulário do modelo da proposta (vazio = o padrão): campos, seções e obrigatórios dele valem aqui.
const formularioDoModelo = ref<number | null>(null)
watch(() => proposta.value?.ModeloDocumentoId ?? null, async (modeloId) => {
  formularioDoModelo.value = null
  if (!modeloId) return
  try {
    const m = await odataRequest<{ FormularioId?: number | null }>('GET', `ModelosDocumento(${modeloId})${montarQuery({ $select: 'Id,FormularioId' })}`)
    if (proposta.value?.ModeloDocumentoId === modeloId) formularioDoModelo.value = m.FormularioId ?? null
  } catch { formularioDoModelo.value = null }
}, { immediate: true })
// Campos do sistema (da aba Condições) que o formulário marca como obrigatórios.
const obrigatoriosFixos = ref<string[]>([])
const ROTULO_FIXO: Record<string, string> = { Observacoes: 'Observações', FormaPagamento: 'Forma de pagamento', PrazoEntrega: 'Prazo de entrega', ModalFrete: 'Modalidade do frete', DataExpiracao: 'Validade', NumeroParcelas: 'Número de parcelas' }
async function salvarCondicoes() {
  if (!proposta.value) return
  if (extrasRef.value && !extrasRef.value.validar()) { toast.error(`Preencha o campo \"${extrasRef.value.primeiroFaltando()}\".`); return }
  const f0 = form.value as unknown as Record<string, unknown>
  const faltaFixo = obrigatoriosFixos.value.find((p) => ROTULO_FIXO[p] && !String(f0[p === 'DataExpiracao' ? 'Validade' : p] ?? '').trim())
  if (faltaFixo) { toast.error(`Preencha o campo \"${ROTULO_FIXO[faltaFixo]}\".`); return }
  salvandoCondicoes.value = true
  try {
    const f = form.value
    const corpo = {
      Desconto: arredondar(Number(desconto.value) || 0),
      CustoFrete: arredondar(Number(frete.value) || 0),
      FormaPagamento: f.FormaPagamento.trim() || null,
      PrazoEntrega: f.PrazoEntrega.trim() || null,
      ModalFrete: f.ModalFrete.trim() || null,
      Observacoes: f.Observacoes.trim() || null,
      DataExpiracao: deInputData(f.Validade),
      NumeroParcelas: f.NumeroParcelas === '' ? null : Number(f.NumeroParcelas),
      PessoaContatoId: f.PessoaContatoId,
    }
    await odataRequest('PATCH', `Propostas(${id.value})`, corpo)
    await extrasRef.value?.salvar(id.value)
    Object.assign(proposta.value, corpo)
    toast.success('Condições salvas.')
    await recarregarAprovacao(true)
    agendarSincronia()
  } catch (e) {
    toast.error(e instanceof Error ? e.message : 'Não foi possível salvar as condições.')
  } finally {
    salvandoCondicoes.value = false
  }
}

function numeroDe(ev: Event): number {
  const v = Number((ev.target as HTMLInputElement).value)
  return Number.isFinite(v) && v >= 0 ? v : 0
}

// Código PRO-252-1 (a revisão já vem depois do hífen).
const numeroExibido = computed(() => (proposta.value ? numeroDaProposta(proposta.value) : ''))
const ehDocumento = computed(() => proposta.value?.Tipo === 'Documento')

// ---------- duplicar ----------
const duplicando = ref(false)
async function duplicar() {
  if (!proposta.value || duplicando.value) return
  duplicando.value = true
  try {
    const r = await odataRequest<{ id?: number; Id?: number; codigo?: string; Codigo?: string }>('POST', `Propostas(${id.value})/Duplicar`, {})
    const novo = r.id ?? r.Id
    toast.success(`Cópia criada: ${r.codigo ?? r.Codigo ?? ''}`.trim())
    if (novo) router.push(`/propostas/${novo}`)
  } catch (e) {
    toast.error(e instanceof Error ? e.message : 'Não foi possível duplicar.')
  } finally {
    duplicando.value = false
  }
}

// ---------- vencimento ----------
/** "Vence em 2 dias" (até 3 dias) ou "Venceu em 10/03" enquanto o cliente não respondeu. */
const vencimento = computed(() => (respostaNome.value === 'Aguardando' && !somenteLeitura.value ? vencimentoProposta(proposta.value?.DataExpiracao) : null))

// ---------- enviar ----------
const modalEnviar = ref(false)
const versaoEnvios = ref(0)
// Assinatura da mensagem: quem está enviando.
const responsavelNome = computed(() => useAuthStore().nome || null)
async function aoEnviar() {
  versaoEnvios.value++
  carregarResumoEnvios()
  versaoDoc.value++
  await recarregarAprovacao()
}

// ---------- assinatura eletrônica ----------
const assinatura = ref<AssinaturaProposta | null>(null)
const modalAssinatura = ref(false)
async function carregarAssinatura() {
  try { assinatura.value = await obterAssinatura(id.value) } catch { assinatura.value = null }
}
function aoMudarAssinatura(a: AssinaturaProposta) { assinatura.value = a; recarregarAprovacao() }
const bloqueioAssinatura = computed(() => {
  if (bloqueioCompartilhar.value) return bloqueioCompartilhar.value
  if (respostaNome.value !== 'Aguardando') return 'Esta proposta já foi respondida.'
  if (assinatura.value?.atual?.status === 'Aguardando') return 'Já há um envio para assinatura em andamento.'
  return ''
})

// ---------- revisar ----------
const revisando = ref(false)
const versaoRevisoes = ref(0)
async function revisar() {
  if (!proposta.value || revisando.value) return
  revisando.value = true
  try {
    const r = await odataRequest<{ id?: number; Id?: number; codigo?: string; Codigo?: string }>('POST', `Propostas(${id.value})/Revisar`, {})
    const nova = r.id ?? r.Id
    toast.success(`Revisão criada: ${r.codigo ?? r.Codigo ?? ''}`.trim())
    versaoRevisoes.value++
    if (nova) router.push(`/propostas/${nova}`)
  } catch (e) {
    toast.error(e instanceof Error ? e.message : 'Não foi possível criar a revisão.')
  } finally {
    revisando.value = false
  }
}

// ---------- resposta do cliente (aceite/recusa pela página pública) ----------
const respostaNome = computed(() => {
  const v = proposta.value?.StatusResposta
  const nomes = ['Aguardando', 'Aceita', 'Recusada']
  if (typeof v === 'number') return nomes[v] ?? 'Aguardando'
  return v || 'Aguardando'
})
const respostaVisual = computed(() => {
  switch (respostaNome.value) {
    case 'Aceita': return { rotulo: 'Aceita pelo cliente', tom: 'sucesso' as const }
    case 'Recusada': return { rotulo: 'Recusada pelo cliente', tom: 'perigo' as const }
    default: return { rotulo: 'Aguardando resposta', tom: 'neutro' as const }
  }
})
// ---------- faixa de situação ----------
interface ResumoEnvios { envios: { criadoEm: string; situacao: string }[]; aberturas: number; ultimaAbertura: string | null }
const resumoEnvios = ref<ResumoEnvios | null>(null)
async function carregarResumoEnvios() {
  try { resumoEnvios.value = await odataRequest<ResumoEnvios>('GET', `Propostas(${id.value})/Envios`) } catch { resumoEnvios.value = null }
}
/** "Enviada há 2 dias · aberta 3 vezes"; sem envio, diz se o link já existe. */
const situacaoEnvio = computed(() => {
  const r = resumoEnvios.value
  const ultimo = r?.envios.map((e) => e.criadoEm).sort().at(-1)
  const partes: string[] = []
  if (ultimo) partes.push(`Enviada ${haQuantosDias(ultimo)}`)
  else partes.push(proposta.value?.Compartilhada ? 'Link gerado, não enviada' : 'Não enviada')
  if (r && r.aberturas > 0) partes.push(`aberta ${r.aberturas === 1 ? '1 vez' : `${r.aberturas} vezes`}`)
  else if (ultimo) partes.push('ainda não aberta')
  return partes.join(' · ')
})
/** O bloco de aprovação só aparece quando há aprovação (status, solicitação ou erro ao carregar). */
const mostrarAprovacao = computed(() => !somenteLeitura.value && (statusNome.value !== null || solicitacoes.value.length > 0 || !!erroAprov.value))
const pedidoLiberado = computed(() => !ehDocumento.value && (statusNome.value === 'Aprovada' || respostaNome.value === 'Aceita'))

function dataHoraBR(iso?: string | null): string {
  if (!iso) return '-'
  const d = new Date(iso)
  return Number.isNaN(d.getTime()) ? '-' : d.toLocaleString('pt-BR')
}

onMounted(carregar)
watch(id, carregar)
</script>

<template>
  <div class="detalhe" :class="{ 'tela-cheia': telaCheia }">
    <button v-if="telaCheia" type="button" class="sair-tela-cheia" @click="sairDaTelaCheia"><i aria-hidden="true" class="mdi mdi-close"></i> Sair</button>
    <button v-else type="button" class="voltar" @click="router.push('/propostas')"><i aria-hidden="true" class="mdi mdi-arrow-left"></i> Propostas</button>

    <p v-if="carregando" class="estado">Carregando proposta...</p>
    <div v-else-if="erro" class="estado erro" role="alert">
      <p>{{ erro }}</p>
      <button type="button" class="btn" @click="carregar">Tentar novamente</button>
    </div>

    <template v-else-if="proposta">
      <div v-if="somenteLeitura" class="aviso-revisao" role="note">
        <i aria-hidden="true" class="mdi mdi-history"></i>
        <span>Esta é uma revisão antiga, guardada como histórico, e não pode ser alterada.<template v-if="codigoAtual"> A revisão que vale é a <strong>{{ codigoAtual }}</strong>.</template></span>
        <RouterLink v-if="proposta.UltimaRevisaoId" :to="`/propostas/${proposta.UltimaRevisaoId}`" class="btn">Abrir a revisão atual</RouterLink>
      </div>
      <header class="cabecalho">
        <div class="titulos">
          <span class="numero">{{ numeroExibido }}<template v-if="ehDocumento"> · Documento</template><template v-if="somenteLeitura"> · revisão antiga</template></span>
          <h1>{{ proposta.Titulo || 'Sem título' }}</h1>
          <div class="meta">
            <span v-if="clienteNome"><i class="mdi mdi-domain" aria-hidden="true"></i> {{ clienteNome }}</span>
          </div>
          <!-- Faixa de situação: aprovação (só se houver), envio e aberturas, resposta e validade. -->
          <div class="situacao" role="group" aria-label="Situação da proposta">
            <UiBadge v-if="statusNome !== null" :tom="status.tom">{{ status.rotulo }}</UiBadge>
            <span v-if="!somenteLeitura" class="envio"><i class="mdi mdi-send-outline" aria-hidden="true"></i> {{ situacaoEnvio }}</span>
            <UiBadge :tom="respostaVisual.tom">{{ respostaVisual.rotulo }}</UiBadge>
            <UiBadge v-if="assinatura?.atual" :tom="statusAssinatura(assinatura.atual.status).tom" :title="`Assinatura eletrônica (${assinatura.atual.provedor})`"><i class="mdi mdi-draw-pen" aria-hidden="true"></i> Assinatura: {{ statusAssinatura(assinatura.atual.status).rotulo.toLowerCase() }}</UiBadge>
            <span v-if="vencimento" class="vence" :class="vencimento.tom" role="note">{{ vencimento.texto }}</span>
          </div>
        </div>
        <div class="valor">
          <small>Valor total</small>
          <strong>{{ formatarMoeda(totais.total.value, moeda) }}</strong>
        </div>
        <div v-if="!somenteLeitura" class="acoes">
          <button
            type="button" class="btn primario" :disabled="!!bloqueioCompartilhar" :title="bloqueioCompartilhar || 'Enviar por e-mail, WhatsApp ou link'"
            @click="modalEnviar = true"
          ><i class="mdi" :class="bloqueioCompartilhar ? 'mdi-lock-outline' : 'mdi-send-outline'" aria-hidden="true"></i> Enviar</button>
          <button type="button" class="btn" :disabled="revisando" title="Cria a próxima revisão com o mesmo número; esta fica como histórico" @click="revisar"><i class="mdi mdi-file-replace-outline" aria-hidden="true"></i> Revisar</button>
          <GerarPedidoBotao v-if="pedidoLiberado" :proposta-id="id" :liberada="true" />
          <!-- Aprovar e rejeitar à vista só com aprovação pendente; fora disso ficam no menu. -->
          <template v-if="statusNome === 'Pendente'">
            <button type="button" class="btn sucesso" :disabled="executando" @click="pedirDecisao('aprovar')"><i class="mdi mdi-check" aria-hidden="true"></i> Aprovar</button>
            <button type="button" class="btn perigo" :disabled="executando" @click="pedirDecisao('rejeitar')"><i class="mdi mdi-close" aria-hidden="true"></i> Rejeitar</button>
          </template>
          <UiMenu v-slot="{ escolher }" rotulo="Mais" rotulo-acessivel="Mais ações">
            <button
              v-if="!linkPublico" type="button" role="menuitem" :disabled="compartilhando || !!bloqueioCompartilhar" :title="bloqueioCompartilhar"
              @click="escolher(compartilhar)"
            ><i class="mdi" :class="bloqueioCompartilhar ? 'mdi-lock-outline' : 'mdi-share-variant'" aria-hidden="true"></i> Compartilhar</button>
            <button v-else type="button" role="menuitem" @click="escolher(copiarLink)"><i class="mdi mdi-link-variant" aria-hidden="true"></i> Copiar link</button>
            <button v-if="assinatura?.disponivel" type="button" role="menuitem" :disabled="!!bloqueioAssinatura" :title="bloqueioAssinatura" @click="escolher(() => { modalAssinatura = true })"><i class="mdi mdi-draw-pen" aria-hidden="true"></i> Enviar para assinatura</button>
            <button type="button" role="menuitem" :disabled="duplicando" @click="escolher(duplicar)"><i class="mdi mdi-content-copy" aria-hidden="true"></i> Duplicar</button>
            <hr />
            <button type="button" role="menuitem" :disabled="solicitando || emFluxo" @click="escolher(solicitarAprovacao)"><i class="mdi mdi-send-check-outline" aria-hidden="true"></i> Solicitar aprovação</button>
            <template v-if="statusNome !== 'Pendente'">
              <button type="button" role="menuitem" :disabled="executando || statusNome === 'Aprovada'" @click="escolher(() => pedirDecisao('aprovar'))"><i class="mdi mdi-check" aria-hidden="true"></i> Aprovar</button>
              <button type="button" role="menuitem" :disabled="executando || statusNome === 'Rejeitada'" @click="escolher(() => pedirDecisao('rejeitar'))"><i class="mdi mdi-close" aria-hidden="true"></i> Rejeitar</button>
            </template>
            <p v-if="!ehDocumento && !pedidoLiberado" class="ui-menu-nota">Gerar pedido aparece depois de aprovada ou aceita pelo cliente.</p>
          </UiMenu>
        </div>
        <div v-else class="acoes">
          <button type="button" class="btn" :disabled="duplicando" title="Começa uma proposta nova a partir desta revisão" @click="duplicar"><i aria-hidden="true" class="mdi mdi-content-copy"></i> Duplicar</button>
        </div>
      </header>

      <PropostaAprovacaoBloco
        v-if="mostrarAprovacao"
        :solicitacoes="solicitacoes" :carregando="carregandoAprov" :erro="erroAprov" :ocupado="executando || solicitando"
        :bloqueio="bloqueioCompartilhar" @solicitar="solicitarAprovacao" @aprovar="pedirDecisao('aprovar')"
        @rejeitar="pedirDecisao('rejeitar')" @recarregar="carregarAprovacao"
      />

      <!-- Detalhe da resposta só depois que o cliente respondeu; antes, a faixa de situação já diz "Aguardando resposta". -->
      <section v-if="respostaNome !== 'Aguardando'" class="resposta" aria-label="Resposta do cliente">
        <h2>Resposta do cliente</h2>
        <div class="resposta-corpo">
          <UiBadge :tom="respostaVisual.tom">{{ respostaVisual.rotulo }}</UiBadge>
          <template v-if="respostaNome !== 'Aguardando'">
            <span><small>Respondida em</small> {{ dataHoraBR(proposta.RespondidaEm) }}</span>
            <span v-if="proposta.RespondidaPorNome"><small>Por</small> {{ proposta.RespondidaPorNome }}</span>
            <span v-if="proposta.RespondidaPorEmail"><small>E-mail</small> {{ proposta.RespondidaPorEmail }}</span>
            <span v-if="proposta.RespondidaIp"><small>Origem</small> {{ proposta.RespondidaIp }}</span>
            <span v-if="proposta.AceiteDocumentoHash" class="hash" :title="`Documento aceito (SHA-256): ${proposta.AceiteDocumentoHash}`"><small>Documento</small> {{ proposta.AceiteDocumentoHash.slice(0, 12) }}…</span>
            <img v-if="proposta.AssinaturaAceite" class="assinatura" :src="proposta.AssinaturaAceite" :alt="`Assinatura de ${proposta.RespondidaPorNome ?? 'cliente'}`" />
            <span v-if="respostaNome === 'Recusada'" class="motivo"><small>Motivo</small> {{ proposta.MotivoRecusa || 'Não informado' }}</span>
          </template>
        </div>
      </section>

      <div v-if="linkPublico" class="link">
        <i class="mdi mdi-link-variant" aria-hidden="true"></i>
        <span class="link-rotulo">Link do cliente</span>
        <input :value="linkPublico" readonly aria-label="Link público da proposta" @focus="($event.target as HTMLInputElement).select()" />
        <button type="button" class="btn pequeno" @click="copiarLink"><i class="mdi mdi-content-copy" aria-hidden="true"></i> Copiar</button>
      </div>

      <UiTabs v-model="aba" :abas="abas" />

      <section class="painel">
        <div v-if="aba === 'itens'" class="itens-pagamento">
          <PropostaItensTab v-model="itens" :proposta-id="id" :moeda="moeda" :somente-leitura="somenteLeitura" @mudou="agendarSincronia" />
          <div class="totais" aria-live="polite">
            <div><span>Subtotal</span><b>{{ formatarMoeda(totais.subtotal.value, moeda) }}</b></div>
            <div><span>Desconto</span><b>− {{ formatarMoeda(totais.desconto.value, moeda) }}</b></div>
            <div><span>Frete</span><b>{{ formatarMoeda(totais.frete.value, moeda) }}</b></div>
            <div class="total"><span>Total</span><b>{{ formatarMoeda(totais.total.value, moeda) }}</b></div>
            <p v-if="servidorRecalcula === false" class="nota">Total calculado no navegador; o servidor ainda não oferece recálculo.</p>
            <p v-if="divergencia" class="nota aviso">O servidor calculou um valor diferente: {{ formatarMoeda(proposta.Valor, moeda) }}.</p>
          </div>
          <section aria-label="Parcelas" class="bloco-parcelas">
            <h2>Parcelas <small v-if="parcelas.length">({{ parcelas.length }})</small></h2>
            <PropostaParcelasTab v-model="parcelas" :proposta-id="id" :moeda="moeda" :somente-leitura="somenteLeitura" :total="totais.total.value" @mudou="versaoDoc++" />
          </section>
        </div>

        <fieldset v-else-if="aba === 'condicoes'" class="condicoes" :disabled="somenteLeitura">
          <div class="grade">
            <label class="campo"><span>Desconto geral ({{ moeda }})</span>
              <input type="number" min="0" step="0.01" :value="desconto" @input="desconto = numeroDe($event)" /></label>
            <label class="campo"><span>Frete ({{ moeda }})</span>
              <input type="number" min="0" step="0.01" :value="frete" @input="frete = numeroDe($event)" /></label>
            <label class="campo"><span>Modalidade do frete</span>
              <input v-model="form.ModalFrete" type="text" maxlength="60" /></label>
            <label class="campo"><span>Forma de pagamento</span>
              <input v-model="form.FormaPagamento" type="text" maxlength="120" /></label>
            <label class="campo"><span>Nº de parcelas</span>
              <input v-model="form.NumeroParcelas" type="number" min="1" max="120" step="1" /></label>
            <label class="campo"><span>Prazo de entrega</span>
              <input v-model="form.PrazoEntrega" type="text" maxlength="120" /></label>
            <label class="campo"><span>Validade da proposta</span>
              <input v-model="form.Validade" type="date" /></label>
            <label class="campo"><span>Destinatário (contato)</span>
              <select v-model="form.PessoaContatoId">
                <option :value="null">{{ contatos.length ? 'Nenhum' : 'O cliente não tem contatos' }}</option>
                <option v-for="c in contatos" :key="c.Id" :value="c.Id">{{ c.Nome }}</option>
              </select></label>
          </div>
          <label class="campo"><span>Observações</span>
            <textarea v-model="form.Observacoes" rows="4" maxlength="4000"></textarea></label>
          <CamposExtrasFormulario ref="extrasRef" entidade="Proposta" :fixos="FIXOS_PROPOSTA" :formulario-id="formularioDoModelo" :colunas="2" @obrigatorios-fixos="obrigatoriosFixos = $event" :registro-id="id" :registro="(proposta as unknown as Record<string, unknown>)" :somente-leitura="somenteLeitura" />

          <dl class="resumo">
            <div><dt>Subtotal</dt><dd>{{ formatarMoeda(totais.subtotal.value, moeda) }}</dd></div>
            <div><dt>Desconto</dt><dd>− {{ formatarMoeda(totais.desconto.value, moeda) }}</dd></div>
            <div><dt>Frete</dt><dd>{{ formatarMoeda(totais.frete.value, moeda) }}</dd></div>
            <div class="total"><dt>Total</dt><dd>{{ formatarMoeda(totais.total.value, moeda) }}</dd></div>
          </dl>
          <div v-if="!somenteLeitura"><button type="button" class="btn primario" :disabled="salvandoCondicoes" @click="salvarCondicoes">{{ salvandoCondicoes ? 'Salvando...' : 'Salvar condições' }}</button></div>
        </fieldset>

        <PropostaEnviosTab v-else-if="aba === 'envios'" :proposta-id="id" :versao="versaoEnvios" @reenviado="carregarResumoEnvios" />
        <PropostaAssinaturaTab
          v-else-if="aba === 'assinatura'" :proposta-id="id" :assinatura="assinatura" :pode-enviar="!bloqueioAssinatura" :bloqueio="bloqueioAssinatura"
          :somente-leitura="somenteLeitura" @mudou="aoMudarAssinatura" @enviar="modalAssinatura = true"
        />
        <PropostaRevisoesTab v-else-if="aba === 'revisoes'" :proposta-id="id" :moeda="moeda" :versao="versaoRevisoes" />

        <PropostaDocumentoTab
          v-else :proposta-id="id" :modelo-inicial="modeloInicial ?? proposta.ModeloDocumentoId ?? null" :versao="versaoDoc"
          :somente-leitura="somenteLeitura" :respondida="respostaNome !== 'Aguardando'" @gerado="(modelo) => { proposta!.DocumentoGeradoEm = new Date().toISOString(); if (modelo) proposta!.ModeloDocumentoId = modelo }"
        />
      </section>

    </template>

    <EnviarPropostaModal
      v-if="proposta" v-model="modalEnviar" :proposta-id="id" :codigo="numeroExibido" :titulo="proposta.Titulo ?? ''"
      :contato-id="proposta.PessoaContatoId ?? null" :cliente-id="proposta.ClienteId ?? null" :responsavel="responsavelNome" @enviado="aoEnviar"
    />
    <EnviarAssinaturaModal
      v-if="proposta && assinatura" v-model="modalAssinatura" :proposta-id="id" :codigo="numeroExibido" :cliente-id="proposta.ClienteId ?? null"
      :provedor="assinatura.provedor" :contato="assinatura.sugestoes.contato" :responsavel="assinatura.sugestoes.responsavel"
      @enviado="(a) => { aoMudarAssinatura(a); aba = 'assinatura' }"
    />
    <DecisaoModal
      v-model="modalDecisao" :modo="modoDecisao" :obrigatorio="modoDecisao === 'rejeitar' && emFluxo" :enviando="executando"
      :contexto="proposta?.Titulo ?? ''" @confirmar="decidir(modoDecisao, $event)"
    />
  </div>
</template>

<style scoped>
.detalhe { display: flex; flex-direction: column; gap: 14px; padding: 4px; color: var(--text-primary); }
.voltar { align-self: flex-start; background: none; border: 0; color: var(--text-secondary); font-size: 13px; cursor: pointer; padding: 0; }
.voltar:hover { color: var(--accent); }
.detalhe.tela-cheia { position: fixed; inset: 0; z-index: 1500; overflow: auto; padding: 16px 24px; background: var(--bg-primary); }
.sair-tela-cheia { align-self: flex-end; display: inline-flex; align-items: center; gap: 6px; padding: 6px 12px; border: 1px solid var(--border); border-radius: 8px; background: var(--bg-surface); color: var(--text-primary); font-size: 13px; cursor: pointer; }
.sair-tela-cheia:hover { border-color: var(--accent); color: var(--accent); }
.estado { color: var(--text-secondary); font-size: 14px; }
.estado.erro { color: var(--danger); }
.cabecalho { display: flex; align-items: flex-start; gap: 18px; flex-wrap: wrap; padding: 16px; background: var(--bg-surface); border: 1px solid var(--border); border-radius: 10px; }
.titulos { flex: 1 1 280px; min-width: 0; }
.numero { font-size: 12px; color: var(--text-muted); }
h1 { margin: 2px 0 8px; font-size: 20px; font-weight: 600; overflow-wrap: anywhere; }
.meta { display: flex; align-items: center; gap: 10px; flex-wrap: wrap; font-size: 13px; color: var(--text-secondary); }
.valor { text-align: right; }
.valor small { display: block; font-size: 11px; color: var(--text-muted); text-transform: uppercase; letter-spacing: .04em; }
.valor strong { font-size: 22px; color: var(--accent); font-variant-numeric: tabular-nums; }
.acoes { display: flex; gap: 8px; flex-wrap: wrap; width: 100%; }
.resposta { padding: 12px 16px; background: var(--bg-surface); border: 1px solid var(--border); border-radius: 10px; }
.resposta h2 { margin: 0 0 8px; font-size: 13px; font-weight: 600; color: var(--text-secondary); }
.resposta-corpo { display: flex; flex-wrap: wrap; align-items: center; gap: 8px 18px; font-size: 13px; }
.resposta-corpo small { color: var(--text-muted); margin-right: 4px; text-transform: uppercase; font-size: 10px; letter-spacing: .04em; }
.resposta-corpo .motivo { flex-basis: 100%; overflow-wrap: anywhere; }
.resposta-corpo .mudo { color: var(--text-muted); }
.resposta-corpo .assinatura { flex-basis: 100%; max-width: 260px; max-height: 110px; background: #fff; border-radius: 6px; padding: 4px; }
.resposta-corpo .hash { font-family: monospace; }
.situacao { display: flex; align-items: center; gap: 8px 12px; flex-wrap: wrap; margin-top: 8px; font-size: 12px; color: var(--text-secondary); }
.situacao .envio { display: inline-flex; align-items: center; gap: 4px; }
.link-rotulo { font-size: 12px; color: var(--text-muted); white-space: nowrap; }
.btn.pequeno { padding: 4px 10px; font-size: 12px; }
.vence { font-size: 12px; font-weight: 600; }
.vence.aviso { color: #f59e0b; }
.vence.perigo { color: var(--danger); }
.link { display: flex; align-items: center; gap: 8px; padding: 8px 12px; background: var(--bg-surface); border: 1px solid var(--border); border-radius: 8px; }
.link input { flex: 1; min-width: 0; background: transparent; border: 0; color: var(--text-primary); font-size: 13px; }
.link input:focus { outline: none; }
.painel { background: var(--bg-surface); border: 1px solid var(--border); border-radius: 10px; padding: 16px; }
.condicoes { display: flex; flex-direction: column; gap: 14px; border: 0; margin: 0; padding: 0; min-width: 0; }
.aviso-revisao { display: flex; align-items: center; gap: 10px; flex-wrap: wrap; padding: 10px 14px; border: 1px solid #f59e0b; border-radius: 10px; background: color-mix(in srgb, #f59e0b 10%, transparent); font-size: 13px; }
.aviso-revisao .mdi { color: #f59e0b; font-size: 18px; }
.aviso-revisao span { flex: 1 1 260px; }
.aviso-revisao .btn { text-decoration: none; }
.grade { display: grid; grid-template-columns: repeat(auto-fill, minmax(220px, 1fr)); gap: 14px; }
.campo { display: flex; flex-direction: column; gap: 5px; }
.campo > span { font-size: 12px; color: var(--text-secondary); }
.campo input, .campo textarea, .campo select { padding: 7px 10px; background: var(--bg-primary); border: 1px solid var(--border); border-radius: 6px; color: var(--text-primary); font-size: 13px; font-family: inherit; }
.campo select { height: 34px; }
.campo input:focus, .campo textarea:focus, .campo select:focus { outline: none; border-color: var(--accent); }
.resumo { display: grid; grid-template-columns: repeat(auto-fit, minmax(150px, 1fr)); gap: 10px; margin: 0; }
.resumo div { padding: 10px 12px; background: var(--bg-elevated); border-radius: 8px; }
.resumo dt { font-size: 11px; color: var(--text-muted); text-transform: uppercase; }
.resumo dd { margin: 2px 0 0; font-size: 15px; font-variant-numeric: tabular-nums; }
.resumo .total dd { color: var(--accent); font-weight: 700; }
.itens-pagamento { display: flex; flex-direction: column; gap: 16px; }
.bloco-parcelas { border-top: 1px solid var(--border); padding-top: 14px; }
.bloco-parcelas h2 { margin: 0 0 10px; font-size: 14px; font-weight: 600; }
.bloco-parcelas h2 small { color: var(--text-muted); font-weight: 400; }
.totais { display: flex; flex-wrap: wrap; gap: 18px; justify-content: flex-end; align-items: baseline; padding: 10px 16px; background: var(--bg-surface); border: 1px solid var(--border); border-radius: 10px; font-size: 13px; }
.totais span { color: var(--text-secondary); margin-right: 6px; }
.totais b { font-variant-numeric: tabular-nums; }
.totais .total b { color: var(--accent); font-size: 16px; }
.nota { flex-basis: 100%; margin: 0; text-align: right; font-size: 11px; color: var(--text-muted); }
.nota.aviso { color: #f59e0b; }
.btn { display: inline-flex; align-items: center; gap: 6px; padding: 7px 14px; border-radius: 6px; border: 1px solid var(--border); background: var(--bg-elevated); color: var(--text-primary); font-size: 13px; cursor: pointer; }
.btn:hover:not(:disabled) { border-color: var(--accent); }
.btn:disabled { opacity: .5; cursor: default; }
.btn.primario { background: var(--accent); border-color: var(--accent); color: #000; font-weight: 600; }
.btn.sucesso { color: #22c55e; }
.btn.perigo { color: var(--danger); }
@media (max-width: 640px) { .valor { text-align: left; width: 100%; } }
</style>

