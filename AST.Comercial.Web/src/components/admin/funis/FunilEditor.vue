<script setup lang="ts">
import { computed, onMounted, ref, watch } from 'vue'
import { useRouter } from 'vue-router'
import { apiRequest, montarQuery, odataRequest } from '@/services/api'
import { campo, lista, mensagemErro, type Registro } from '@/composables/useEntidadeDetalhe'
import { useToast } from '@/composables/useToast'
import ChecklistEtapaEditor from '@/components/admin/funis/ChecklistEtapaEditor.vue'
import ListaMarcavel, { type ItemMarcavel } from '@/components/shared/ListaMarcavel.vue'
import FunilStatusNegocio from '@/components/admin/funis/FunilStatusNegocio.vue'
import { ICONES_FUNIL, textosFunil } from '@/composables/textosFunil'
import { CAMPOS_CARD_PADRAO, CAMPOS_CARD_SISTEMA, MAX_CAMPOS_CARD, PREFIXO_CAMPO_CARD, idDoCampoCard, mesmosCamposCard } from '@/composables/camposCard'

export interface FunilReg {
  id: number; nome: string; descricao: string; proibirRetorno: boolean; exigirTodas: boolean
  exigirContato: boolean; exigirItens: boolean; exigirDadosCliente: boolean; exigirMotivoPerda: boolean
  ganharUltima: boolean
  usuarios: number[]; equipes: number[]; perfis: number[]
  remanejamento: 'Todos' | 'Nenhum' | 'Lista'; funisDestino: number[]
  /** Formulário da aba Dados dos negócios e formulário rápido do "Novo negócio" (vazio = padrão / nenhum). */
  formularioId: number | null; formularioRapidoId: number | null
  /** Opções do funil: o que se pode fazer com os negócios dele e as visualizações da tela de negócios. */
  podeGanhar: boolean; podePerder: boolean; podeGerarPropostas: boolean; podeMesclarNegocios: boolean
  permiteKanban: boolean; permiteTabela: boolean
  /** Aparência e textos (vazio = padrão): nome da unidade, ícone e cor do funil, texto e cor dos botões de ganhar e perder. */
  nomeSingular: string; nomePlural: string; unidadeFeminina: boolean; icone: string; cor: string
  textoGanhar: string; textoPerder: string; corGanhar: string; corPerder: string
  /** Kanban e negócios: destaque de não lidos, automações com o usuário de automação, janela do produto, propostas em tela cheia e campos do card. */
  destacarNaoLidos: boolean; automacoesComUsuarioAutomacao: boolean; abrirJanelaProdutoAoAdicionar: boolean; abrirPropostasEmTelaCheia: boolean
  camposCard: string[]
}

/** todosFunis: os demais funis, para a escolha dos destinos do remanejamento. */
const props = defineProps<{ funil: FunilReg; todosFunis?: ItemMarcavel[] }>()
const emit = defineEmits<{ alterado: []; arquivado: [] }>()

interface Etapa { id: number; nome: string; ordem: number; dias: number | null; salvando: boolean }

const toast = useToast()
const router = useRouter()
const nome = ref('')
const descricao = ref('')
const proibirRetorno = ref(false)
const exigirTodas = ref(false)
const exigirContato = ref(false)
const exigirItens = ref(false)
const exigirDadosCliente = ref(false)
const exigirMotivoPerda = ref(false)
const ganharUltima = ref(false)
const usuarios = ref<number[]>([])
const equipes = ref<number[]>([])
const perfis = ref<number[]>([])
const remanejamento = ref<FunilReg['remanejamento']>('Todos')
const funisDestino = ref<number[]>([])
const formularioId = ref<number | null>(null)
const formularioRapidoId = ref<number | null>(null)
const podeGanhar = ref(true)
const podePerder = ref(true)
const podeGerarPropostas = ref(true)
const podeMesclarNegocios = ref(true)
const permiteKanban = ref(true)
const permiteTabela = ref(true)
const nomeSingular = ref('')
const nomePlural = ref('')
const unidadeFeminina = ref(false)
const icone = ref('')
const cor = ref('')
const textoGanhar = ref('')
const textoPerder = ref('')
const corGanhar = ref('')
const corPerder = ref('')
const destacarNaoLidos = ref(false)
const automacoesComUsuarioAutomacao = ref(false)
const abrirJanelaProdutoAoAdicionar = ref(false)
const abrirPropostasEmTelaCheia = ref(false)
const camposCard = ref<string[]>([])
/** Campos personalizados de negócio que o card pode mostrar. */
const camposNegocio = ref<{ id: number; nome: string }[]>([])
const rotuloCampoCard = (chave: string) => {
  const sistema = CAMPOS_CARD_SISTEMA.find((c) => c.chave === chave)
  if (sistema) return sistema.rotulo
  const id = idDoCampoCard(chave)
  return camposNegocio.value.find((c) => c.id === id)?.nome ?? 'Campo removido'
}
/** Campos que ainda podem ser adicionados ao card. */
const camposCardDisponiveis = computed(() => [
  ...CAMPOS_CARD_SISTEMA.map((c) => ({ chave: c.chave, rotulo: c.rotulo })),
  ...camposNegocio.value.map((c) => ({ chave: `${PREFIXO_CAMPO_CARD}${c.id}`, rotulo: c.nome })),
].filter((c) => !camposCard.value.includes(c.chave)))
const cardNoPadrao = computed(() => camposCard.value.length === 0)
const adicionarCampoCard = (chave: string) => { if (chave && camposCard.value.length < MAX_CAMPOS_CARD) camposCard.value = [...camposCard.value, chave] }
const removerCampoCard = (i: number) => { camposCard.value = camposCard.value.filter((_, j) => j !== i) }
function moverCampoCard(i: number, delta: -1 | 1) {
  const j = i + delta
  if (j < 0 || j >= camposCard.value.length) return
  const nova = [...camposCard.value]
  ;[nova[i], nova[j]] = [nova[j]!, nova[i]!]
  camposCard.value = nova
}
/** Parte do card padrão para editar a partir dele (o padrão é o que vale com a lista vazia). */
const personalizarCard = () => { camposCard.value = [...CAMPOS_CARD_PADRAO] }
async function carregarCamposNegocio() {
  try {
    const q = montarQuery({ $filter: "EntidadeAlvo eq 'Negocio' and Ativo eq true and Nativo eq false", $select: 'Id,Nome', $orderby: 'Nome asc', $top: 100 })
    camposNegocio.value = lista<Registro>(await odataRequest<unknown>('GET', `Campos${q}`)).map((x) => ({ id: Number(campo(x, 'Id')), nome: String(campo(x, 'Nome') ?? '') }))
  } catch { camposNegocio.value = [] }
}
/** Como ficam os textos e botões com o que está digitado (sem salvar). */
const previa = computed(() => textosFunil({
  nomeSingular: nomeSingular.value, nomePlural: nomePlural.value, unidadeFeminina: unidadeFeminina.value, icone: icone.value, cor: cor.value,
  textoGanhar: textoGanhar.value, textoPerder: textoPerder.value, corGanhar: corGanhar.value, corPerder: corPerder.value,
}))
const formulariosNegocio = ref<{ id: number; nome: string; padrao: boolean }[]>([])

// Opções das listas de acesso (carregadas ao abrir o editor).
const opcoesUsuarios = ref<ItemMarcavel[]>([])
const opcoesEquipes = ref<ItemMarcavel[]>([])
const opcoesPerfis = ref<ItemMarcavel[]>([])
const outrosFunis = computed(() => (props.todosFunis ?? []).filter((f) => f.id !== props.funil.id))
const restrito = computed(() => usuarios.value.length + equipes.value.length + perfis.value.length > 0)

const mesmaLista = (a: number[], b: number[]) => a.length === b.length && [...a].sort().join() === [...b].sort().join()

async function carregarOpcoesAcesso() {
  const [u, e, p] = await Promise.allSettled([
    odataRequest<unknown>('GET', `Usuarios${montarQuery({ $select: 'Id,Nome,Tipo', $orderby: 'Nome asc', $top: 100 })}`),
    odataRequest<unknown>('GET', `Equipes${montarQuery({ $select: 'Id,Nome', $orderby: 'Nome asc', $top: 100 })}`),
    apiRequest<{ id: number; nome: string }[]>('GET', '/api/permissoes/perfis'),
  ])
  if (u.status === 'fulfilled') opcoesUsuarios.value = lista<Registro>(u.value).filter((x) => campo(x, 'Tipo') !== 'Integracao').map((x) => ({ id: Number(campo(x, 'Id')), nome: String(campo(x, 'Nome') ?? '') }))
  if (e.status === 'fulfilled') opcoesEquipes.value = lista<Registro>(e.value).map((x) => ({ id: Number(campo(x, 'Id')), nome: String(campo(x, 'Nome') ?? '') }))
  if (p.status === 'fulfilled') opcoesPerfis.value = p.value.map((x) => ({ id: x.id, nome: x.nome }))
}

async function carregarFormularios() {
  try {
    const r = await odataRequest<unknown>('GET', `Formularios${montarQuery({ $filter: "EntidadeAlvo eq 'Negocio'", $select: 'Id,Nome,Padrao', $orderby: 'Nome asc', $top: 100 })}`)
    formulariosNegocio.value = lista<Registro>(r).map((x) => ({ id: Number(campo(x, 'Id')), nome: String(campo(x, 'Nome') ?? ''), padrao: campo(x, 'Padrao') === true }))
  } catch { formulariosNegocio.value = [] }
}
const nomePadrao = computed(() => formulariosNegocio.value.find((f) => f.padrao)?.nome)
const salvandoFunil = ref(false)

const etapas = ref<Etapa[]>([])
const carregando = ref(false)
const erro = ref('')
const novaEtapa = ref('')
const criando = ref(false)
const expandida = ref<number | null>(null)

const sujo = computed(() =>
  nome.value.trim() !== props.funil.nome || descricao.value.trim() !== props.funil.descricao
  || proibirRetorno.value !== props.funil.proibirRetorno || exigirTodas.value !== props.funil.exigirTodas
  || exigirContato.value !== props.funil.exigirContato || exigirItens.value !== props.funil.exigirItens
  || exigirDadosCliente.value !== props.funil.exigirDadosCliente || exigirMotivoPerda.value !== props.funil.exigirMotivoPerda
  || ganharUltima.value !== props.funil.ganharUltima || remanejamento.value !== props.funil.remanejamento
  || !mesmaLista(usuarios.value, props.funil.usuarios) || !mesmaLista(equipes.value, props.funil.equipes)
  || !mesmaLista(perfis.value, props.funil.perfis) || !mesmaLista(funisDestino.value, props.funil.funisDestino)
  || formularioId.value !== props.funil.formularioId || formularioRapidoId.value !== props.funil.formularioRapidoId
  || podeGanhar.value !== props.funil.podeGanhar || podePerder.value !== props.funil.podePerder
  || podeGerarPropostas.value !== props.funil.podeGerarPropostas || podeMesclarNegocios.value !== props.funil.podeMesclarNegocios
  || permiteKanban.value !== props.funil.permiteKanban || permiteTabela.value !== props.funil.permiteTabela
  || nomeSingular.value.trim() !== props.funil.nomeSingular || nomePlural.value.trim() !== props.funil.nomePlural
  || unidadeFeminina.value !== props.funil.unidadeFeminina || icone.value !== props.funil.icone || cor.value.toUpperCase() !== props.funil.cor.toUpperCase()
  || textoGanhar.value.trim() !== props.funil.textoGanhar || textoPerder.value.trim() !== props.funil.textoPerder
  || corGanhar.value.toUpperCase() !== props.funil.corGanhar.toUpperCase() || corPerder.value.toUpperCase() !== props.funil.corPerder.toUpperCase()
  || destacarNaoLidos.value !== props.funil.destacarNaoLidos || automacoesComUsuarioAutomacao.value !== props.funil.automacoesComUsuarioAutomacao
  || abrirJanelaProdutoAoAdicionar.value !== props.funil.abrirJanelaProdutoAoAdicionar || abrirPropostasEmTelaCheia.value !== props.funil.abrirPropostasEmTelaCheia
  || !mesmosCamposCard(camposCard.value, props.funil.camposCard))

function preencher() {
  nome.value = props.funil.nome
  descricao.value = props.funil.descricao
  proibirRetorno.value = props.funil.proibirRetorno
  exigirTodas.value = props.funil.exigirTodas
  exigirContato.value = props.funil.exigirContato
  exigirItens.value = props.funil.exigirItens
  exigirDadosCliente.value = props.funil.exigirDadosCliente
  exigirMotivoPerda.value = props.funil.exigirMotivoPerda
  ganharUltima.value = props.funil.ganharUltima
  usuarios.value = [...props.funil.usuarios]
  equipes.value = [...props.funil.equipes]
  perfis.value = [...props.funil.perfis]
  remanejamento.value = props.funil.remanejamento
  funisDestino.value = [...props.funil.funisDestino]
  formularioId.value = props.funil.formularioId
  formularioRapidoId.value = props.funil.formularioRapidoId
  podeGanhar.value = props.funil.podeGanhar
  podePerder.value = props.funil.podePerder
  podeGerarPropostas.value = props.funil.podeGerarPropostas
  podeMesclarNegocios.value = props.funil.podeMesclarNegocios
  permiteKanban.value = props.funil.permiteKanban
  permiteTabela.value = props.funil.permiteTabela
  nomeSingular.value = props.funil.nomeSingular
  nomePlural.value = props.funil.nomePlural
  unidadeFeminina.value = props.funil.unidadeFeminina
  icone.value = props.funil.icone
  cor.value = props.funil.cor
  textoGanhar.value = props.funil.textoGanhar
  textoPerder.value = props.funil.textoPerder
  corGanhar.value = props.funil.corGanhar
  corPerder.value = props.funil.corPerder
  destacarNaoLidos.value = props.funil.destacarNaoLidos
  automacoesComUsuarioAutomacao.value = props.funil.automacoesComUsuarioAutomacao
  abrirJanelaProdutoAoAdicionar.value = props.funil.abrirJanelaProdutoAoAdicionar
  abrirPropostasEmTelaCheia.value = props.funil.abrirPropostasEmTelaCheia
  camposCard.value = [...props.funil.camposCard]
}

async function carregarEtapas() {
  carregando.value = true
  erro.value = ''
  try {
    const q = montarQuery({ $orderby: 'Ordem asc,Id asc', $top: 100 })
    etapas.value = lista<Registro>(await odataRequest<unknown>('GET', `Funis(${props.funil.id})/Etapas${q}`)).map((e) => ({
      id: Number(campo(e, 'Id')), nome: String(campo(e, 'Nome') ?? ''), ordem: Number(campo(e, 'Ordem') ?? 0),
      dias: campo<number | null>(e, 'DiasParaExpirar') ?? null, salvando: false,
    }))
  } catch (e) {
    erro.value = mensagemErro(e, 'Não foi possível carregar as etapas')
  } finally {
    carregando.value = false
  }
}

async function salvarFunil() {
  const n = nome.value.trim()
  if (!n) { toast.error('Informe o nome do funil.'); return }
  if (remanejamento.value === 'Lista' && !funisDestino.value.length) { toast.error('Escolha ao menos um funil de destino para o remanejamento.'); return }
  if (!permiteKanban.value && !permiteTabela.value) { toast.error('Marque ao menos uma visualização (Kanban ou Tabela).'); return }
  if (!nomeSingular.value.trim() !== !nomePlural.value.trim()) { toast.error('Informe o nome no singular e no plural, ou deixe os dois em branco.'); return }
  salvandoFunil.value = true
  try {
    await odataRequest('PATCH', `Funis(${props.funil.id})`, {
      Nome: n, Descricao: descricao.value.trim() || null, ProibirRetornoEtapa: proibirRetorno.value, ExigirTodasEtapas: exigirTodas.value,
      ExigirContatoAoGanhar: exigirContato.value, ExigirItensAoGanhar: exigirItens.value, ExigirDadosClienteAoGanhar: exigirDadosCliente.value,
      ExigirMotivoAoPerder: exigirMotivoPerda.value, GanharSomenteUltimaEtapa: ganharUltima.value,
      UsuariosPermitidos: usuarios.value, EquipesPermitidas: equipes.value, PerfisPermitidos: perfis.value,
      Remanejamento: remanejamento.value, FunisDestino: remanejamento.value === 'Lista' ? funisDestino.value : [],
      FormularioId: formularioId.value, FormularioRapidoId: formularioRapidoId.value,
      PodeGanhar: podeGanhar.value, PodePerder: podePerder.value, PodeGerarPropostas: podeGerarPropostas.value, PodeMesclarNegocios: podeMesclarNegocios.value,
      PermiteKanban: permiteKanban.value, PermiteTabela: permiteTabela.value,
      NomeSingular: nomeSingular.value.trim() || null, NomePlural: nomePlural.value.trim() || null,
      UnidadeFeminina: nomeSingular.value.trim() !== '' && unidadeFeminina.value,
      Icone: icone.value || null, Cor: cor.value || null,
      TextoGanhar: textoGanhar.value.trim() || null, TextoPerder: textoPerder.value.trim() || null,
      CorGanhar: corGanhar.value || null, CorPerder: corPerder.value || null,
      DestacarNaoLidos: destacarNaoLidos.value, AutomacoesComUsuarioAutomacao: automacoesComUsuarioAutomacao.value,
      AbrirJanelaProdutoAoAdicionar: abrirJanelaProdutoAoAdicionar.value, AbrirPropostasEmTelaCheia: abrirPropostasEmTelaCheia.value,
      CamposCard: camposCard.value,
    })
    toast.success('Funil salvo.')
    emit('alterado')
  } catch (e) {
    toast.error(mensagemErro(e, 'Não foi possível salvar o funil'))
  } finally {
    salvandoFunil.value = false
  }
}

async function arquivar() {
  if (!window.confirm(`Arquivar o funil "${props.funil.nome}"? Ele deixa de aparecer para os usuários.`)) return
  try {
    await odataRequest('DELETE', `Funis(${props.funil.id})`)
    toast.success('Funil arquivado.')
    emit('arquivado')
  } catch (e) {
    // 422: ainda há negócios abertos no funil
    toast.error(mensagemErro(e, 'Não foi possível arquivar o funil'))
  }
}

async function adicionarEtapa() {
  const n = novaEtapa.value.trim()
  if (!n) { toast.error('Informe o nome da etapa.'); return }
  criando.value = true
  try {
    await odataRequest('POST', `Funis(${props.funil.id})/Etapas`, { Nome: n })
    novaEtapa.value = ''
    await carregarEtapas()
    emit('alterado')
  } catch (e) {
    toast.error(mensagemErro(e, 'Não foi possível criar a etapa'))
  } finally {
    criando.value = false
  }
}

async function salvarEtapa(et: Etapa) {
  const n = et.nome.trim()
  if (!n) { toast.error('Informe o nome da etapa.'); await carregarEtapas(); return }
  const dias = et.dias === null || (et.dias as unknown) === '' ? null : Number(et.dias)
  if (dias !== null && (!Number.isInteger(dias) || dias < 0)) { toast.error('Dias para expirar deve ser um número inteiro maior ou igual a zero.'); await carregarEtapas(); return }
  et.salvando = true
  try {
    await odataRequest('PATCH', `Funis(${props.funil.id})/Etapas(${et.id})`, { Nome: n, DiasParaExpirar: dias })
    et.nome = n
    et.dias = dias
  } catch (e) {
    toast.error(mensagemErro(e, 'Não foi possível salvar a etapa'))
    await carregarEtapas()
  } finally {
    et.salvando = false
  }
}

async function removerEtapa(et: Etapa) {
  if (!window.confirm(`Remover a etapa "${et.nome}"? Ela é inativada e some do funil.`)) return
  et.salvando = true
  try {
    await odataRequest('DELETE', `Funis(${props.funil.id})/Etapas(${et.id})`)
    toast.success('Etapa removida.')
    if (expandida.value === et.id) expandida.value = null
    await carregarEtapas()
    emit('alterado')
  } catch (e) {
    // 422: há negócios abertos na etapa
    et.salvando = false
    toast.error(mensagemErro(e, 'Não foi possível remover a etapa'))
  }
}

async function moverEtapa(idx: number, delta: -1 | 1) {
  const j = idx + delta
  const a = etapas.value[idx]
  const b = etapas.value[j]
  if (!a || !b) return
  const antes = [...etapas.value]
  const nova = [...etapas.value]
  nova[idx] = b
  nova[j] = a
  etapas.value = nova
  try {
    await odataRequest('POST', `Funis(${props.funil.id})/ReordenarEtapas`, { Ids: nova.map((x) => x.id) })
    emit('alterado')
  } catch (e) {
    etapas.value = antes
    toast.error(mensagemErro(e, 'Não foi possível reordenar as etapas'))
  }
}

/** Abre as automações de negócio já filtradas por esta etapa (a lista usa o campo EtapaId do gatilho "Etapa mudou"). */
function configurarAutomacoes(et: Etapa) {
  router.push({ name: 'admin-painel', params: { painel: 'automacoes' }, query: { etapaId: String(et.id), etapa: et.nome } })
}

function alternarChecklist(id: number) { expandida.value = expandida.value === id ? null : id }

watch(() => props.funil.id, () => { expandida.value = null; preencher(); carregarEtapas() })
// Só reenche o formulário se os valores gravados mudarem (um refresh da lista não apaga edição em andamento)
watch(() => [props.funil.nome, props.funil.descricao, props.funil.proibirRetorno, props.funil.exigirTodas,
  props.funil.exigirContato, props.funil.exigirItens, props.funil.exigirDadosCliente, props.funil.exigirMotivoPerda,
  props.funil.ganharUltima, props.funil.remanejamento, props.funil.usuarios.join(), props.funil.equipes.join(), props.funil.perfis.join(),
  props.funil.funisDestino.join(), props.funil.formularioId, props.funil.formularioRapidoId,
  props.funil.podeGanhar, props.funil.podePerder, props.funil.podeGerarPropostas, props.funil.podeMesclarNegocios, props.funil.permiteKanban, props.funil.permiteTabela,
  props.funil.destacarNaoLidos, props.funil.automacoesComUsuarioAutomacao, props.funil.abrirJanelaProdutoAoAdicionar, props.funil.abrirPropostasEmTelaCheia,
  props.funil.camposCard.join()], preencher)
onMounted(() => { preencher(); carregarEtapas(); void carregarOpcoesAcesso(); void carregarFormularios(); void carregarCamposNegocio() })
</script>

<template>
  <div class="fe">
    <section class="fe-card" aria-labelledby="fe-t-dados">
      <h3 id="fe-t-dados">Dados do funil</h3>
      <div class="fe-grid">
        <label class="fe-campo">
          <span>Nome</span>
          <input v-model="nome" type="text" maxlength="200" @keydown.enter.prevent="salvarFunil" />
        </label>
        <label class="fe-campo fe-largo">
          <span>Descrição</span>
          <input v-model="descricao" type="text" maxlength="500" />
        </label>
      </div>
      <fieldset class="fe-regras">
        <legend>Aparência e textos</legend>
        <div class="fe-grid3">
          <label class="fe-campo">
            <span>Nome da unidade no singular</span>
            <input v-model="nomeSingular" type="text" maxlength="60" placeholder="Negócio" />
          </label>
          <label class="fe-campo">
            <span>Nome da unidade no plural</span>
            <input v-model="nomePlural" type="text" maxlength="60" placeholder="Negócios" />
          </label>
          <label class="fe-campo">
            <span>Gênero</span>
            <select v-model="unidadeFeminina" class="fe-in" :disabled="!nomeSingular.trim()">
              <option :value="false">Masculino (o, um)</option>
              <option :value="true">Feminino (a, uma)</option>
            </select>
          </label>
        </div>
        <p class="fe-dica">Aparece nos títulos, botões e avisos das telas deste funil. Ex.: "{{ previa.novo }}", "{{ previa.nenhum }} {{ previa.flexionar('aberto') }}". O menu lateral continua "Negócios".</p>
        <div class="fe-campo">
          <span id="fe-icone-rotulo">Ícone</span>
          <div class="fe-icones" role="radiogroup" aria-labelledby="fe-icone-rotulo">
            <button type="button" role="radio" class="fe-icone-op" :class="{ ativo: !icone }" :aria-checked="!icone" title="Padrão" aria-label="Padrão" @click="icone = ''"><i class="mdi mdi-cancel" aria-hidden="true"></i></button>
            <button v-for="[valor, rotulo] in ICONES_FUNIL" :key="valor" type="button" role="radio" class="fe-icone-op" :class="{ ativo: icone === valor }"
              :aria-checked="icone === valor" :aria-label="rotulo" :title="rotulo" @click="icone = valor"><i class="mdi" :class="valor" aria-hidden="true"></i></button>
          </div>
        </div>
        <div class="fe-grid3">
          <div class="fe-campo">
            <span>Cor do funil</span>
            <div class="fe-cor">
              <input v-model="cor" type="color" aria-label="Cor do funil" />
              <button v-if="cor" type="button" class="fe-link" @click="cor = ''">Sem cor</button>
              <small v-else>Sem cor</small>
            </div>
          </div>
        </div>
        <div class="fe-grid3">
          <label class="fe-campo">
            <span>Texto do botão de ganhar</span>
            <input v-model="textoGanhar" type="text" maxlength="30" placeholder="Ganhar" />
          </label>
          <div class="fe-campo">
            <span>Cor do botão de ganhar</span>
            <div class="fe-cor">
              <input v-model="corGanhar" type="color" aria-label="Cor do botão de ganhar" />
              <button v-if="corGanhar" type="button" class="fe-link" @click="corGanhar = ''">Cor padrão</button>
              <small v-else>Cor padrão</small>
            </div>
          </div>
          <span class="fe-previa"><button type="button" class="fe-previa-btn" :style="previa.corGanhar ? { borderColor: previa.corGanhar, color: previa.corGanhar } : { borderColor: '#22c55e', color: '#22c55e' }" tabindex="-1">{{ previa.ganhar }}</button></span>
          <label class="fe-campo">
            <span>Texto do botão de perder</span>
            <input v-model="textoPerder" type="text" maxlength="30" placeholder="Perder" />
          </label>
          <div class="fe-campo">
            <span>Cor do botão de perder</span>
            <div class="fe-cor">
              <input v-model="corPerder" type="color" aria-label="Cor do botão de perder" />
              <button v-if="corPerder" type="button" class="fe-link" @click="corPerder = ''">Cor padrão</button>
              <small v-else>Cor padrão</small>
            </div>
          </div>
          <span class="fe-previa"><button type="button" class="fe-previa-btn" :style="previa.corPerder ? { borderColor: previa.corPerder, color: previa.corPerder } : { borderColor: '#ef4444', color: '#ef4444' }" tabindex="-1">{{ previa.perder }}</button></span>
        </div>
        <p class="fe-dica">Só muda o texto e a cor dos botões. Os status Ganho e Perdido continuam os mesmos no sistema.</p>
      </fieldset>
      <fieldset class="fe-regras">
        <legend>Regras de movimentação</legend>
        <label class="fe-check">
          <input v-model="proibirRetorno" type="checkbox" />
          <span><strong>Proibir retorno de etapa</strong><small>O negócio não pode voltar para uma etapa anterior.</small></span>
        </label>
        <label class="fe-check">
          <input v-model="exigirTodas" type="checkbox" />
          <span><strong>Exigir passar por todas as etapas</strong><small>O negócio só avança para a etapa seguinte, sem pular.</small></span>
        </label>
      </fieldset>
      <fieldset class="fe-regras">
        <legend>Para ganhar um negócio (ideal quando a venda segue para o ERP)</legend>
        <label class="fe-check">
          <input v-model="podeGanhar" type="checkbox" />
          <span><strong>Permitir ganhar negócios neste funil</strong><small>Desmarcado, o botão Ganhar some e o sistema recusa ganhar, inclusive pelas automações.</small></span>
        </label>
        <label class="fe-check">
          <input v-model="exigirContato" type="checkbox" />
          <span><strong>Exigir contato principal</strong><small>O negócio precisa ter a pessoa de contato definida.</small></span>
        </label>
        <label class="fe-check">
          <input v-model="exigirItens" type="checkbox" />
          <span><strong>Exigir produtos no negócio</strong><small>Ao menos um produto deve estar na aba Produtos.</small></span>
        </label>
        <label class="fe-check">
          <input v-model="exigirDadosCliente" type="checkbox" />
          <span><strong>Exigir dados completos do cliente</strong><small>CNPJ/CPF válido, endereço, cidade, estado e CEP.</small></span>
        </label>
        <label class="fe-check">
          <input v-model="ganharUltima" type="checkbox" />
          <span><strong>Ganhar só na última etapa</strong><small>O negócio precisa estar na última etapa do funil para ser ganho.</small></span>
        </label>
      </fieldset>
      <fieldset class="fe-regras">
        <legend>Para perder um negócio</legend>
        <label class="fe-check">
          <input v-model="podePerder" type="checkbox" />
          <span><strong>Permitir perder negócios neste funil</strong><small>Desmarcado, o botão Perder some e o sistema recusa perder, inclusive pelas automações.</small></span>
        </label>
        <label class="fe-check">
          <input v-model="exigirMotivoPerda" type="checkbox" />
          <span><strong>Exigir motivo da perda</strong><small>O negócio só é marcado como perdido com um motivo escolhido.</small></span>
        </label>
      </fieldset>
      <fieldset class="fe-regras">
        <legend>Propostas e visualizações</legend>
        <label class="fe-check">
          <input v-model="podeGerarPropostas" type="checkbox" />
          <span><strong>Permitir gerar propostas</strong><small>Desmarcado, some "Nova proposta" nos negócios deste funil e o sistema recusa criar proposta ligada a eles.</small></span>
        </label>
        <label class="fe-check">
          <input v-model="podeMesclarNegocios" type="checkbox" />
          <span><strong>Pode mesclar negócios deste funil</strong><small>Desmarcado, os negócios deste funil não podem ser mesclados com outros. Negócios de funis diferentes nunca se mesclam.</small></span>
        </label>
        <div class="fe-opcoes" role="group" aria-label="Visualizações do funil">
          <label class="fe-check"><input v-model="permiteKanban" type="checkbox" /><span><strong>Kanban</strong></span></label>
          <label class="fe-check"><input v-model="permiteTabela" type="checkbox" /><span><strong>Tabela</strong></span></label>
        </div>
        <p class="fe-ajuda">Visualizações disponíveis na tela de negócios. Marque ao menos uma.</p>
      </fieldset>
      <fieldset class="fe-regras">
        <legend>Quem pode ver este funil</legend>
        <p class="fe-ajuda">{{ restrito
          ? 'Só quem está marcado abaixo (por usuário, equipe ou perfil) vê o funil e os negócios dele. Quem é responsável ou colaborador de um negócio continua vendo esse negócio. Administradores veem sempre.'
          : 'Ninguém marcado: todos os usuários veem este funil.' }}</p>
        <div class="fe-acesso">
          <ListaMarcavel v-model="usuarios" rotulo="Usuários" :itens="opcoesUsuarios" />
          <ListaMarcavel v-model="equipes" rotulo="Equipes" :itens="opcoesEquipes" vazio="Nenhuma equipe cadastrada." />
          <ListaMarcavel v-model="perfis" rotulo="Perfis" :itens="opcoesPerfis" />
        </div>
      </fieldset>
      <fieldset class="fe-regras">
        <legend>Remanejamento para outros funis</legend>
        <div class="fe-opcoes" role="radiogroup" aria-label="Para quais funis os negócios podem ser remanejados">
          <label class="fe-check"><input v-model="remanejamento" type="radio" value="Todos" /><span><strong>Para qualquer funil</strong></span></label>
          <label class="fe-check"><input v-model="remanejamento" type="radio" value="Lista" /><span><strong>Só para alguns funis</strong></span></label>
          <label class="fe-check"><input v-model="remanejamento" type="radio" value="Nenhum" /><span><strong>Não permitir remanejar</strong><small>Os negócios ficam neste funil.</small></span></label>
        </div>
        <ListaMarcavel v-if="remanejamento === 'Lista'" v-model="funisDestino" rotulo="Funis de destino" :itens="outrosFunis" vazio="Não há outros funis." />
        <p class="fe-ajuda">Quem pode remanejar é definido no perfil (Configurações › Perfis de usuário).</p>
      </fieldset>
      <fieldset class="fe-regras">
        <legend>Formulários deste funil</legend>
        <label class="fe-form">
          <span>Formulário do negócio</span>
          <select v-model="formularioId">
            <option :value="null">Padrão de negócios{{ nomePadrao ? ` (${nomePadrao})` : '' }}</option>
            <option v-for="f in formulariosNegocio" :key="f.id" :value="f.id">{{ f.nome }}</option>
          </select>
          <small>Campos e seções da aba Dados dos negócios deste funil.</small>
        </label>
        <label class="fe-form">
          <span>Formulário rápido (novo negócio)</span>
          <select v-model="formularioRapidoId">
            <option :value="null">Nenhum: só título, cliente, valor e etapa</option>
            <option v-for="f in formulariosNegocio" :key="f.id" :value="f.id">{{ f.nome }}</option>
          </select>
          <small>Campos a mais pedidos ao criar um negócio neste funil. Os formulários ficam em Configurações › Campos e formulários.</small>
        </label>
      </fieldset>
      <fieldset class="fe-regras">
        <legend>Kanban, produtos e propostas</legend>
        <label class="fe-check">
          <input v-model="destacarNaoLidos" type="checkbox" />
          <span><strong>Destacar negócios com atualização não lida</strong><small>O responsável e os colaboradores veem um ponto no card e na tabela quando outra pessoa, uma automação ou uma integração altera o negócio, registra interação, atividade ou proposta depois da última vez que eles o abriram.</small></span>
        </label>
        <label class="fe-check">
          <input v-model="automacoesComUsuarioAutomacao" type="checkbox" />
          <span><strong>Executar automações com o usuário de automação</strong><small>As alterações das automações nos negócios deste funil ficam no histórico como "Usuário de automação". Desmarcado, ficam como "Automação" ou "Automação (quem disparou)".</small></span>
        </label>
        <label class="fe-check">
          <input v-model="abrirJanelaProdutoAoAdicionar" type="checkbox" />
          <span><strong>Abrir a janela do produto ao adicionar</strong><small>Depois de escolher o produto, abre o item para informar quantidade, desconto, preço, partes do kit e campos.</small></span>
        </label>
        <label class="fe-check">
          <input v-model="abrirPropostasEmTelaCheia" type="checkbox" />
          <span><strong>Abrir propostas em tela cheia</strong><small>O editor e o detalhe da proposta ocupam a tela, sem o menu, com botão para sair.</small></span>
        </label>
        <div class="fe-card-campos" role="group" aria-label="Campos do card do kanban">
          <span class="fe-card-tit">Campos do card do kanban</span>
          <p class="fe-ajuda">{{ cardNoPadrao
            ? 'Card padrão: cliente, responsável, saúde, valor, dias na etapa e etiquetas.'
            : `Até ${MAX_CAMPOS_CARD} campos, na ordem abaixo. O título sempre aparece.` }}</p>
          <ol v-if="!cardNoPadrao" class="fe-card-lista">
            <li v-for="(c, i) in camposCard" :key="c">
              <span class="fe-num" aria-hidden="true">{{ i + 1 }}</span>
              <span class="fe-card-nome">{{ rotuloCampoCard(c) }}</span>
              <button type="button" class="fe-ic" :disabled="i === 0" :aria-label="`Subir ${rotuloCampoCard(c)}`" title="Subir" @click="moverCampoCard(i, -1)"><i class="mdi mdi-arrow-up" aria-hidden="true"></i></button>
              <button type="button" class="fe-ic" :disabled="i === camposCard.length - 1" :aria-label="`Descer ${rotuloCampoCard(c)}`" title="Descer" @click="moverCampoCard(i, 1)"><i class="mdi mdi-arrow-down" aria-hidden="true"></i></button>
              <button type="button" class="fe-ic fe-del" :aria-label="`Remover ${rotuloCampoCard(c)} do card`" title="Remover" @click="removerCampoCard(i)"><i class="mdi mdi-close" aria-hidden="true"></i></button>
            </li>
          </ol>
          <div class="fe-card-acoes">
            <button v-if="cardNoPadrao" type="button" class="fe-btn" @click="personalizarCard"><i class="mdi mdi-tune-variant" aria-hidden="true"></i> Personalizar card</button>
            <template v-else>
              <select class="fe-in" aria-label="Adicionar campo ao card" :disabled="camposCard.length >= MAX_CAMPOS_CARD || !camposCardDisponiveis.length"
                @change="(e) => { adicionarCampoCard((e.target as HTMLSelectElement).value); (e.target as HTMLSelectElement).value = '' }">
                <option value="">{{ camposCard.length >= MAX_CAMPOS_CARD ? `Máximo de ${MAX_CAMPOS_CARD} campos` : 'Adicionar campo...' }}</option>
                <option v-for="c in camposCardDisponiveis" :key="c.chave" :value="c.chave">{{ c.rotulo }}</option>
              </select>
              <button type="button" class="fe-link" @click="camposCard = []">Voltar ao card padrão</button>
            </template>
          </div>
        </div>
      </fieldset>
      <div class="fe-rodape">
        <button type="button" class="fe-btn fe-primario" :disabled="!sujo || salvandoFunil" @click="salvarFunil">
          <i class="mdi" :class="salvandoFunil ? 'mdi-loading mdi-spin' : 'mdi-content-save-outline'" aria-hidden="true"></i> Salvar
        </button>
        <button type="button" class="fe-btn fe-perigo" @click="arquivar"><i class="mdi mdi-archive-outline" aria-hidden="true"></i> Arquivar funil</button>
      </div>
    </section>

    <FunilStatusNegocio :funil-id="funil.id" @alterado="emit('alterado')" />

    <section class="fe-card" aria-labelledby="fe-t-etapas">
      <h3 id="fe-t-etapas">Etapas</h3>
      <p v-if="carregando" class="fe-msg" role="status"><i class="mdi mdi-loading mdi-spin"></i> Carregando etapas...</p>
      <p v-else-if="erro" class="fe-msg fe-erro" role="alert">{{ erro }} <button type="button" class="fe-link" @click="carregarEtapas">Tentar novamente</button></p>
      <template v-else>
        <p v-if="!etapas.length" class="fe-msg">Este funil ainda não tem etapas. Adicione a primeira abaixo.</p>
        <ol class="fe-etapas">
          <li v-for="(et, idx) in etapas" :key="et.id" :class="{ ocupada: et.salvando }">
            <div class="fe-linha">
              <span class="fe-num" aria-hidden="true">{{ idx + 1 }}</span>
              <input v-model="et.nome" class="fe-in fe-nome" type="text" maxlength="200" :disabled="et.salvando" :aria-label="`Nome da etapa ${idx + 1}`" @change="salvarEtapa(et)" />
              <label class="fe-dias" :title="'Prazo da etapa: depois desses dias o negócio aparece como vencido e dispara o gatilho Vencido (vazio ou 0 = sem prazo)'">
                <span>Expira em</span>
                <input v-model.number="et.dias" class="fe-in fe-dias-in" type="number" min="0" step="1" placeholder="—" :disabled="et.salvando" :aria-label="`Dias para expirar na etapa ${et.nome}`" @change="salvarEtapa(et)" />
                <span>dias</span>
              </label>
              <button type="button" class="fe-ic" :aria-label="`Configurar automações da etapa ${et.nome}`" title="Configurar automações" @click="configurarAutomacoes(et)"><i class="mdi mdi-auto-fix" aria-hidden="true"></i></button>
              <button type="button" class="fe-ic" :class="{ on: expandida === et.id }" :aria-expanded="expandida === et.id" :aria-label="`Checklists da etapa ${et.nome}`" title="Checklists da etapa" @click="alternarChecklist(et.id)"><i class="mdi mdi-checkbox-marked-outline" aria-hidden="true"></i></button>
              <button type="button" class="fe-ic" :disabled="idx === 0 || et.salvando" :aria-label="`Mover ${et.nome} para cima`" title="Subir" @click="moverEtapa(idx, -1)"><i class="mdi mdi-arrow-up" aria-hidden="true"></i></button>
              <button type="button" class="fe-ic" :disabled="idx === etapas.length - 1 || et.salvando" :aria-label="`Mover ${et.nome} para baixo`" title="Descer" @click="moverEtapa(idx, 1)"><i class="mdi mdi-arrow-down" aria-hidden="true"></i></button>
              <button type="button" class="fe-ic fe-del" :disabled="et.salvando" :aria-label="`Remover etapa ${et.nome}`" title="Remover etapa" @click="removerEtapa(et)"><i class="mdi mdi-delete-outline" aria-hidden="true"></i></button>
            </div>
            <ChecklistEtapaEditor v-if="expandida === et.id" :etapa-id="et.id" :etapa-nome="et.nome" />
          </li>
        </ol>
        <form class="fe-nova" @submit.prevent="adicionarEtapa">
          <input v-model="novaEtapa" class="fe-in fe-nome" type="text" maxlength="200" placeholder="Nome da nova etapa" aria-label="Nome da nova etapa" />
          <button type="submit" class="fe-btn" :disabled="criando"><i class="mdi mdi-plus" aria-hidden="true"></i> Adicionar etapa</button>
        </form>
      </template>
    </section>
  </div>
</template>

<style scoped>
.fe-acesso { display: grid; grid-template-columns: repeat(auto-fit, minmax(190px, 1fr)); gap: 10px; }
.fe-opcoes { display: flex; flex-wrap: wrap; gap: 4px 18px; }
.fe-form { display: flex; flex-direction: column; gap: 4px; margin: 6px 0 10px; font-size: 12px; color: var(--text-secondary); }
.fe-form select { padding: 8px 10px; border-radius: 8px; border: 1px solid var(--border); background: var(--bg-primary); color: var(--text-primary); font-size: 13px; max-width: 420px; }
.fe-form small { color: var(--text-muted); font-size: 11px; }
.fe-ajuda { margin: 2px 0 8px; font-size: 12px; color: var(--text-secondary); }
.fe-card-campos { display: flex; flex-direction: column; gap: 4px; }
.fe-card-tit { font-size: 13px; font-weight: 600; color: var(--text-primary); }
.fe-card-lista { list-style: none; margin: 0 0 6px; padding: 0; display: flex; flex-direction: column; gap: 4px; max-width: 460px; }
.fe-card-lista li { display: flex; align-items: center; gap: 6px; padding: 4px 8px; border: 1px solid var(--border); border-radius: 8px; background: var(--bg-secondary); }
.fe-card-nome { flex: 1; min-width: 0; font-size: 13px; color: var(--text-primary); overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.fe-card-acoes { display: flex; align-items: center; gap: 12px; flex-wrap: wrap; }
.fe { display: flex; flex-direction: column; gap: 16px; }
.fe-card { background: var(--bg-surface); border: 1px solid var(--border); border-radius: 12px; padding: 16px 18px; }
.fe-card h3 { font-size: 13px; font-weight: 700; text-transform: uppercase; letter-spacing: .5px; color: var(--text-muted); margin: 0 0 12px; }
.fe-grid3 { display: grid; grid-template-columns: repeat(3, minmax(160px, 1fr)); gap: 12px; align-items: end; }
.fe-dica { margin: 0; font-size: 12px; color: var(--text-muted); }
.fe-icones { display: flex; flex-wrap: wrap; gap: 6px; }
.fe-icone-op { width: 34px; height: 34px; display: inline-flex; align-items: center; justify-content: center; border: 1px solid var(--border); border-radius: 8px; background: var(--bg-primary); color: var(--text-secondary); font-size: 18px; cursor: pointer; }
.fe-icone-op:hover { background: var(--bg-elevated); color: var(--text-primary); }
.fe-icone-op.ativo { border-color: var(--accent); color: var(--accent); box-shadow: inset 0 0 0 1px var(--accent); }
.fe-cor { display: flex; align-items: center; gap: 8px; min-height: 34px; }
.fe-cor input[type='color'] { width: 44px; height: 30px; padding: 2px; cursor: pointer; }
.fe-cor small { color: var(--text-muted); }
.fe-link { border: 0; background: none; color: var(--accent); font-size: 12px; cursor: pointer; padding: 0; }
.fe-previa { display: flex; align-items: center; }
.fe-previa-btn { padding: 6px 14px; border: 1px solid var(--border); border-radius: 8px; background: var(--bg-surface); font-size: 12px; font-weight: 600; pointer-events: none; }
@media (max-width: 720px) { .fe-grid3 { grid-template-columns: 1fr; } }
.fe-grid { display: grid; grid-template-columns: minmax(200px, 1fr) minmax(200px, 2fr); gap: 12px; }
.fe-campo { display: flex; flex-direction: column; gap: 4px; font-size: 12px; color: var(--text-secondary); }
.fe-campo input, .fe-in { padding: 8px 10px; border: 1px solid var(--border); border-radius: 8px; background: var(--bg-primary); color: var(--text-primary); font-size: 13px; min-width: 0; }
.fe-campo input:focus, .fe-in:focus { outline: none; border-color: var(--accent); }
.fe-regras { border: 1px solid var(--border); border-radius: 8px; margin: 14px 0 0; padding: 10px 12px; display: flex; flex-direction: column; gap: 10px; }
.fe-regras legend { padding: 0 6px; font-size: 11px; text-transform: uppercase; letter-spacing: .5px; color: var(--text-muted); }
.fe-check { display: flex; align-items: flex-start; gap: 10px; cursor: pointer; }
.fe-check input { margin-top: 3px; width: 16px; height: 16px; accent-color: var(--accent); }
.fe-check span { display: flex; flex-direction: column; font-size: 13px; color: var(--text-primary); }
.fe-check small { color: var(--text-muted); font-size: 12px; }
.fe-rodape { display: flex; justify-content: space-between; gap: 8px; margin-top: 14px; flex-wrap: wrap; }
.fe-btn { display: inline-flex; align-items: center; gap: 6px; padding: 8px 14px; border: 1px solid var(--border); border-radius: 8px; background: var(--bg-primary); color: var(--text-secondary); font-size: 13px; font-weight: 600; cursor: pointer; white-space: nowrap; }
.fe-btn:hover:not(:disabled) { background: var(--bg-elevated); color: var(--text-primary); }
.fe-btn:disabled { opacity: .5; cursor: not-allowed; }
.fe-primario { background: var(--accent); border-color: var(--accent); color: #000; }
.fe-primario:hover:not(:disabled) { background: var(--accent-hover); color: #000; }
.fe-perigo { color: var(--danger); border-color: rgba(239, 68, 68, .5); }
.fe-msg { font-size: 13px; color: var(--text-muted); margin: 0 0 10px; }
.fe-erro { color: var(--danger); }
.fe-link { background: none; border: 0; color: var(--accent); cursor: pointer; text-decoration: underline; font-size: 12px; }
.fe-etapas { list-style: none; margin: 0 0 12px; padding: 0; display: flex; flex-direction: column; gap: 8px; }
.fe-etapas li { border: 1px solid var(--border); border-radius: 10px; padding: 8px 10px; background: var(--bg-secondary); }
.fe-etapas li.ocupada { opacity: .6; }
.fe-linha, .fe-nova { display: flex; align-items: center; gap: 6px; flex-wrap: wrap; }
.fe-num { width: 22px; height: 22px; border-radius: 50%; background: var(--bg-elevated); color: var(--text-secondary); font-size: 11px; font-weight: 700; display: inline-flex; align-items: center; justify-content: center; flex-shrink: 0; }
.fe-nome { flex: 1; min-width: 160px; }
.fe-dias { display: inline-flex; align-items: center; gap: 4px; font-size: 11px; color: var(--text-muted); }
.fe-dias-in { width: 64px; padding: 6px 8px; }
.fe-ic { width: 30px; height: 30px; border: 1px solid transparent; border-radius: 6px; background: transparent; color: var(--text-muted); cursor: pointer; font-size: 16px; }
.fe-ic:hover:not(:disabled), .fe-ic:focus-visible { background: var(--bg-elevated); color: var(--text-primary); border-color: var(--border); outline: none; }
.fe-ic.on { color: var(--accent); border-color: var(--accent); }
.fe-ic:disabled { opacity: .35; cursor: not-allowed; }
.fe-del:hover:not(:disabled) { color: var(--danger); }
@media (max-width: 720px) { .fe-grid { grid-template-columns: 1fr; } }
</style>
