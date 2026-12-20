<script setup lang="ts">
import { ref, computed, watch, nextTick, onBeforeUnmount } from 'vue'
import UiSlideOver from '@/components/ui/UiSlideOver.vue'
import UiBadge from '@/components/ui/UiBadge.vue'
import EditorFormula from '@/components/shared/EditorFormula.vue'
import { useToast } from '@/composables/useToast'
import { odataTodos } from '@/services/api'
import { fusoDaConta, FUSO_PADRAO } from '@/composables/fusoConta'
import {
  automacaoApi, mensagensDoErro,
  type Catalogo, type AcaoCatalogo, type AutomacaoDto, type AutomacaoEntrada, type CampoCatalogo, type GrupoVariaveis,
} from './automacaoApi'

interface Condicao { campo: string; operador: string; valor: string }
interface Bloco { uid: number; condicoes: Condicao[] }
interface Alteracao { campo: string; valor: string }
interface AcaoLocal {
  uid: number; tipo: string
  cfg: Record<string, string>      // valores simples (texto/numero) em string
  alteracoes: Alteracao[]          // EditarDados
  headersTexto: string             // ExecutarWebhook: "Chave: valor" por linha
}
interface Opcao { id: number; nome: string }

/** modelo: preenchimento inicial de uma automação nova (ex.: "Etapa mudou" já filtrada por uma etapa). */
export interface ModeloAutomacao { nome?: string; gatilho?: string; condicoes?: Condicao[] }
const props = defineProps<{ modelValue: boolean; automacaoId: number | null; entidade: string; catalogo: Catalogo; modelo?: ModeloAutomacao | null }>()
const emit = defineEmits<{ 'update:modelValue': [v: boolean]; salvo: [a: AutomacaoDto] }>()
const toast = useToast()

let seq = 0
const carregando = ref(false)
const salvando = ref(false)
const erros = ref<string[]>([])
const nome = ref('')
const descricao = ref('')
const gatilho = ref('')
const impedirCascata = ref(false)
const ativo = ref(true)
const horario = ref('')
/** O horário é o do relógio da conta: Brasília no padrão, ou o fuso definido em Configurações > Dados da empresa. */
const nomeFuso = () => (fusoDaConta() === FUSO_PADRAO ? 'horário de Brasília' : `fuso ${fusoDaConta()}`)
const blocos = ref<Bloco[]>([])
const acoes = ref<AcaoLocal[]>([])
const entidadeAlvo = ref('')
const novaAcaoTipo = ref('')
const status = ref<Opcao[]>([])
const etapas = ref<Opcao[]>([])
const etiquetas = ref<Opcao[]>([])
const tiposAtividade = ref<Opcao[]>([])
const tiposInteracao = ref<Opcao[]>([])
const usuarios = ref<Opcao[]>([])
const motivosPerda = ref<Opcao[]>([])
/** Variáveis ($cliente.Nome...) que o assunto e a mensagem do e-mail aceitam neste cadastro. */
const variaveis = ref<GrupoVariaveis[]>([])
/** Campos personalizados do cadastro (EditarDados grava com as regras do campo). Valor no select: "@<id>". */
const camposPersonalizados = ref<Opcao[]>([])
const nomeEl = ref<HTMLInputElement | null>(null)
const confirmandoSaida = ref(false)
const continuarEl = ref<HTMLButtonElement | null>(null)
let instantaneo = ''
let focoAnterior: HTMLElement | null = null

const entidadeCat = computed(() => props.catalogo.entidades.find((e) => e.valor === entidadeAlvo.value))
const campos = computed<CampoCatalogo[]>(() => entidadeCat.value?.campos ?? [])
const gatilhosDaEntidade = computed(() => props.catalogo.gatilhos.filter((g) => g.entidades.includes(entidadeAlvo.value)))
const gatilhoSel = computed(() => props.catalogo.gatilhos.find((g) => g.valor === gatilho.value))
const periodico = computed(() => gatilho.value === 'Periodicamente')
const operadores = computed(() => props.catalogo.operadores)
/** Operador "Fórmula" não aparece na lista: a condição por fórmula é escolhida no campo ("Fórmula"). */
const operadoresComuns = computed(() => operadores.value.filter((o) => o.valor !== 'Formula'))
const etiquetaGatilho = computed(() => ['EtiquetaAdicionada', 'EtiquetaRemovida'].includes(gatilho.value))
/** Campos oferecidos nas condições: os graváveis e, nos gatilhos de etiqueta, o dado do evento (a etiqueta). */
const camposFiltro = computed(() => campos.value.filter((x) => x.soFiltro ? etiquetaGatilho.value : x.editavel !== false))
/** Fórmula booleana sobre o registro: precisa de registro e de teste com um registro real (não vale no funil nem no periódico). */
const podeFormula = computed(() => !periodico.value && entidadeAlvo.value !== 'Funil')
const acoesDisponiveis = computed(() => props.catalogo.acoes.filter((a) => !a.entidades || a.entidades.includes(entidadeAlvo.value)))
const titulo = computed(() => props.automacaoId ? 'Regras da automação' : 'Regras da automação (nova)')

function acaoCat(tipo: string): AcaoCatalogo | undefined { return props.catalogo.acoes.find((a) => a.valor === tipo) }
function campoCat(nomeCampo: string): CampoCatalogo | undefined { return campos.value.find((c) => c.nome === nomeCampo) }
function operadorCat(v: string) { return operadores.value.find((o) => o.valor === v) }
/** Valor do select de campo que representa a condição por fórmula. */
const CAMPO_FORMULA = '$formula'
const ehFormula = (c: Condicao) => c.campo === CAMPO_FORMULA
const formulaAberta = ref<{ bloco: number; condicao: number } | null>(null)
const formulaDaAberta = computed(() => {
  const a = formulaAberta.value
  return a ? blocos.value[a.bloco]?.condicoes[a.condicao]?.valor ?? '' : ''
})
function abrirFormula(bloco: number, condicao: number) { formulaAberta.value = { bloco, condicao } }
function salvarFormula(valor: string) {
  const a = formulaAberta.value
  const c = a ? blocos.value[a.bloco]?.condicoes[a.condicao] : undefined
  if (c) c.valor = valor
  formulaAberta.value = null
}
const resumoFormula = (valor: string) => { const t = valor.replace(/\s+/g, ' ').trim(); return t.length > 70 ? `${t.slice(0, 70)}…` : t }

function novaCondicao(): Condicao {
  const op = operadores.value.find((o) => o.implementado)
  return { campo: campos.value[0]?.nome ?? '', operador: op?.valor ?? 'Igual', valor: '' }
}
function novaAcao(tipo: string): AcaoLocal {
  const cfg: Record<string, string> = {}
  if (tipo === 'CriarTarefa') cfg.prazo = '0'
  if (tipo === 'ExecutarWebhook') cfg.metodo = 'POST'
  if (tipo === 'EnviarEmail') cfg.destTipo = periodico.value || entidadeAlvo.value === 'Funil' ? 'emails' : 'responsavel'
  return { uid: ++seq, tipo, cfg, alteracoes: tipo === 'EditarDados' ? [{ campo: '', valor: '' }] : [], headersTexto: '' }
}

async function carregarOpcoes() {
  const ler = async (caminho: string): Promise<Opcao[]> => {
    try {
      const lista = await odataTodos<Record<string, unknown>>(caminho)
      return lista.map((x) => ({ id: Number(x.id ?? x.Id), nome: String(x.nome ?? x.Nome ?? x.id ?? x.Id) }))
    } catch { return [] }
  }
  const filtroCampos = encodeURIComponent(`EntidadeAlvo eq '${entidadeAlvo.value}' and Nativo eq false and Ativo eq true and Formula eq null`)
  // Etapas com o nome do funil ("Funil › Etapa"): vários funis podem ter etapas com o mesmo nome.
  const lerEtapas = async (): Promise<Opcao[]> => {
    try {
      const [fs, es] = await Promise.all([
        odataTodos<Record<string, unknown>>('Negocios@Funis?$orderby=Id'),
        odataTodos<Record<string, unknown>>('Negocios@Etapas?$orderby=Id'),
      ])
      const nomesFunil = new Map(fs.map((f) => [Number(f.id ?? f.Id), String(f.nome ?? f.Nome ?? '')]))
      return es.map((x) => {
        const funil = nomesFunil.get(Number(x.funilId ?? x.FunilId))
        const nomeEtapa = String(x.nome ?? x.Nome ?? '')
        return { id: Number(x.id ?? x.Id), nome: funil ? `${funil} › ${nomeEtapa}` : nomeEtapa }
      })
    } catch { return [] }
  }
  // Só as etiquetas que valem para esta entidade (Vale para vazio = todas).
  const lerEtiquetas = async (): Promise<Opcao[]> => {
    try {
      const lista = await odataTodos<Record<string, unknown>>('Etiquetas?$orderby=Id')
      return lista
        .filter((x) => { const v = (x.valePara ?? x.ValePara) as string[] | null | undefined; return !v?.length || v.includes(entidadeAlvo.value) })
        .map((x) => ({ id: Number(x.id ?? x.Id), nome: String(x.nome ?? x.Nome ?? x.id ?? x.Id) }))
    } catch { return [] }
  }
  const [s, e, t, ta, us, mp, cp, ti] = await Promise.all([
    ler('Negocios@Status?$orderby=Id'), lerEtapas(), lerEtiquetas(), ler('Atividades@Tipos'),
    ler('Usuarios?$select=Id,Nome&$orderby=Nome'), ler('Negocios@MotivosPerda?$orderby=Id'),
    ler(`Campos?$filter=${filtroCampos}&$select=Id,Nome&$orderby=Nome`), ler('TiposInteracao?$orderby=Ordem'),
  ])
  status.value = s; etapas.value = e; etiquetas.value = t; tiposAtividade.value = ta; tiposInteracao.value = ti
  usuarios.value = us; motivosPerda.value = mp; camposPersonalizados.value = cp
  try { variaveis.value = await automacaoApi.variaveisEmail(entidadeAlvo.value) } catch { variaveis.value = [] }
}

function reiniciar() {
  erros.value = []
  nome.value = ''; descricao.value = ''; impedirCascata.value = false; ativo.value = true; horario.value = ''
  entidadeAlvo.value = props.entidade
  gatilho.value = ''
  blocos.value = [{ uid: ++seq, condicoes: [] }]
  acoes.value = []
  novaAcaoTipo.value = ''
  const m = props.automacaoId ? null : props.modelo
  if (m) {
    nome.value = m.nome ?? ''
    gatilho.value = m.gatilho ?? ''
    if (m.condicoes?.length) blocos.value = [{ uid: ++seq, condicoes: m.condicoes.map((c) => ({ ...c })) }]
  }
}

function preencher(a: AutomacaoDto) {
  nome.value = a.nome; descricao.value = a.descricao ?? ''; entidadeAlvo.value = a.entidadeAlvo
  gatilho.value = a.gatilho; impedirCascata.value = a.impedirCascata; ativo.value = a.ativo
  horario.value = a.horarioExecucao ?? ''
  const grupos = new Map<number, Condicao[]>()
  for (const f of a.filtros) {
    const lista = grupos.get(f.grupo) ?? []
    lista.push({ campo: f.operador === 'Formula' ? CAMPO_FORMULA : f.campoReferencia, operador: f.operador, valor: f.valor ?? '' })
    grupos.set(f.grupo, lista)
  }
  blocos.value = [...grupos.keys()].sort((x, y) => x - y).map((g) => ({ uid: ++seq, condicoes: grupos.get(g) ?? [] }))
  if (!blocos.value.length) blocos.value = [{ uid: ++seq, condicoes: [] }]
  acoes.value = a.acoes.map((ac) => {
    const base = novaAcao(ac.tipo)
    const c = ac.configuracao ?? {}
    for (const [k, v] of Object.entries(c)) {
      if (k === 'alteracoes' && Array.isArray(v)) {
        base.alteracoes = (v as { campo?: unknown; campoId?: unknown; valor?: unknown }[]).map((x) => ({ campo: x.campoId ? `@${x.campoId}` : String(x.campo ?? ''), valor: String(x.valor ?? '') }))
      } else if (ac.tipo === 'EnviarEmail' && k === 'destinatario' && v && typeof v === 'object') {
        const d = v as { tipo?: string; usuarioId?: unknown; emails?: unknown }
        base.cfg.destTipo = d.tipo ?? 'responsavel'
        if (d.usuarioId) base.cfg.destUsuarioId = String(d.usuarioId)
        if (Array.isArray(d.emails)) base.cfg.destEmails = d.emails.join(', ')
      } else if (ac.tipo === 'EnviarEmail' && k === 'copia' && Array.isArray(v)) {
        base.cfg.copia = v.join(', ')
      } else if (k === 'headers' && v && typeof v === 'object') {
        base.headersTexto = Object.entries(v as Record<string, unknown>).map(([hk, hv]) => `${hk}: ${hv}`).join('\n')
      } else if (v !== null && v !== undefined) base.cfg[k] = String(v)
    }
    return base
  })
}

// Estado editável serializado: serve para detectar alterações não salvas.
function fotografia(): string {
  return JSON.stringify([nome.value, descricao.value, gatilho.value, impedirCascata.value, ativo.value, horario.value,
    blocos.value.map((b) => b.condicoes), acoes.value.map((a) => [a.tipo, a.cfg, a.alteracoes, a.headersTexto])])
}
const alterado = computed(() => !carregando.value && instantaneo !== '' && fotografia() !== instantaneo)

// Teclado/foco: o UiSlideOver não prende o foco nem o devolve; o editor faz isso aqui.
function painel(): HTMLElement | null { return document.querySelector<HTMLElement>('.so-panel[aria-label]') }
function aoTeclar(e: KeyboardEvent) {
  if (e.key !== 'Tab' || formulaAberta.value) return
  const p = painel(); if (!p) return
  const foco = [...p.querySelectorAll<HTMLElement>('a[href],button,input,select,textarea,[tabindex]:not([tabindex="-1"])')]
    .filter((el) => !(el as HTMLButtonElement).disabled && el.offsetParent !== null)
  const primeiro = foco[0], ultimo = foco[foco.length - 1]
  if (!primeiro || !ultimo) return
  const ativoEl = document.activeElement
  if (!p.contains(ativoEl)) { e.preventDefault(); primeiro.focus() }
  else if (e.shiftKey && ativoEl === primeiro) { e.preventDefault(); ultimo.focus() }
  else if (!e.shiftKey && ativoEl === ultimo) { e.preventDefault(); primeiro.focus() }
}
watch(() => props.modelValue, (aberto) => {
  if (aberto) { focoAnterior = document.activeElement as HTMLElement | null; document.addEventListener('keydown', aoTeclar) }
  else {
    document.removeEventListener('keydown', aoTeclar)
    confirmandoSaida.value = false
    focoAnterior?.focus?.(); focoAnterior = null
  }
})
watch(confirmandoSaida, async (v) => { if (v) { await nextTick(); continuarEl.value?.focus() } })
onBeforeUnmount(() => document.removeEventListener('keydown', aoTeclar))

watch(() => props.modelValue, async (aberto) => {
  if (!aberto) return
  instantaneo = ''
  reiniciar()
  carregarOpcoes()
  if (props.automacaoId) {
    carregando.value = true
    try { preencher(await automacaoApi.obter(props.automacaoId)) }
    catch (e) { toast.error(mensagensDoErro(e)[0] ?? 'Falha ao carregar a automação.'); emit('update:modelValue', false) }
    finally { carregando.value = false }
  }
  await nextTick()
  instantaneo = fotografia()
  nomeEl.value?.focus()
}, { immediate: true })

// Ao trocar de gatilho, mantém só o que faz sentido
watch(gatilho, (g) => { if (g !== 'Periodicamente') horario.value = '' })

// --- Blocos de condição ---
function addBloco() { blocos.value.push({ uid: ++seq, condicoes: [novaCondicao()] }) }
function removerBloco(i: number) { blocos.value.splice(i, 1) }
function duplicarBloco(i: number) {
  const b = blocos.value[i]; if (!b) return
  blocos.value.splice(i + 1, 0, { uid: ++seq, condicoes: b.condicoes.map((c) => ({ ...c })) })
}
function addCondicao(b: Bloco) { b.condicoes.push(novaCondicao()) }
function removerCondicao(b: Bloco, i: number) { b.condicoes.splice(i, 1) }
function trocouCampo(c: Condicao) {
  c.valor = ''
  if (ehFormula(c)) c.operador = 'Formula'
  else if (c.operador === 'Formula') c.operador = operadoresComuns.value.find((o) => o.implementado)?.valor ?? 'Igual'
}
function tipoInput(c: Condicao): 'booleano' | 'enum' | 'data' | 'numero' | 'texto' {
  const t = campoCat(c.campo)?.tipo
  if (t === 'booleano' || t === 'enum' || t === 'data' || t === 'numero') return t
  return 'texto'
}

// --- Ações ---
function adicionarAcao() {
  if (!novaAcaoTipo.value) return
  acoes.value.push(novaAcao(novaAcaoTipo.value)); novaAcaoTipo.value = ''
}
function mover(i: number, d: number) {
  const j = i + d
  if (j < 0 || j >= acoes.value.length) return
  const a = acoes.value[i], b = acoes.value[j]
  if (!a || !b) return
  acoes.value[i] = b; acoes.value[j] = a
}
function removerAcao(i: number) { acoes.value.splice(i, 1) }
function opcoesRef(chave: string): Opcao[] {
  if (chave === 'statusId') return status.value
  if (chave === 'etapaId') return etapas.value
  if (chave === 'etiquetaId') return etiquetas.value
  if (chave === 'tipoInteracaoId') return tiposInteracao.value
  if (chave === 'usuarioId' || chave === 'responsavelId') return usuarios.value
  if (chave === 'motivoPerdaId') return motivosPerda.value
  return []
}
// --- Ação "Enviar e-mail" ---
const DESTINOS = [
  { valor: 'responsavel', rotulo: 'Responsável pelo registro', doRegistro: true },
  { valor: 'cliente', rotulo: 'E-mail do cliente do registro', doRegistro: true },
  { valor: 'contato', rotulo: 'E-mail do contato do registro', doRegistro: true },
  { valor: 'usuario', rotulo: 'Um usuário fixo', doRegistro: false },
  { valor: 'emails', rotulo: 'E-mails digitados', doRegistro: false },
]
/** Sem registro (gatilho periódico) ou no funil, só usuário fixo e e-mails digitados. */
const destinosDisponiveis = computed(() => DESTINOS.filter((d) => !d.doRegistro || (!periodico.value && entidadeAlvo.value !== 'Funil')))
const REGEX_EMAIL = /^[^\s@,;]+@[^\s@,;]+\.[^\s@,;]+$/
function listaEmails(t: string | undefined): string[] { return (t ?? '').split(/[\s,;]+/).map((x) => x.trim()).filter(Boolean) }

let ultimoCampo: { el: HTMLInputElement | HTMLTextAreaElement; a: AcaoLocal; campo: 'assunto' | 'corpo' } | null = null
function lembrarCampo(e: FocusEvent, a: AcaoLocal, campo: 'assunto' | 'corpo') {
  ultimoCampo = { el: e.target as HTMLInputElement | HTMLTextAreaElement, a, campo }
}
/** Insere a variável onde estava o cursor (assunto ou mensagem); sem foco anterior, no fim da mensagem. */
async function inserirVariavel(a: AcaoLocal, caminho: string) {
  const alvo = ultimoCampo && ultimoCampo.a === a ? ultimoCampo : null
  const campo = alvo?.campo ?? 'corpo'
  const atual = a.cfg[campo] ?? ''
  const ini = alvo?.el.selectionStart ?? atual.length
  const fim = alvo?.el.selectionEnd ?? atual.length
  a.cfg[campo] = atual.slice(0, ini) + caminho + atual.slice(fim)
  await nextTick()
  alvo?.el.focus()
  alvo?.el.setSelectionRange(ini + caminho.length, ini + caminho.length)
}

function montarEmail(a: AcaoLocal): Record<string, unknown> {
  const tipo = a.cfg.destTipo || 'responsavel'
  const destinatario = tipo === 'usuario' ? { tipo, usuarioId: Number(a.cfg.destUsuarioId) }
    : tipo === 'emails' ? { tipo, emails: listaEmails(a.cfg.destEmails) } : { tipo }
  const out: Record<string, unknown> = { destinatario, assunto: texto(a.cfg.assunto), corpo: a.cfg.corpo ?? '' }
  const copia = listaEmails(a.cfg.copia)
  if (copia.length) out.copia = copia
  return out
}

function validarEmail(a: AcaoLocal, i: number): string[] {
  const e: string[] = []
  const p = `Ação ${i + 1} (Enviar e-mail)`
  const tipo = a.cfg.destTipo || 'responsavel'
  if (tipo === 'usuario' && !a.cfg.destUsuarioId) e.push(`${p}: escolha o usuário.`)
  if (tipo === 'emails') {
    const lista = listaEmails(a.cfg.destEmails)
    if (!lista.length) e.push(`${p}: informe ao menos um e-mail.`)
    else if (lista.some((x) => !REGEX_EMAIL.test(x))) e.push(`${p}: há e-mail inválido no destinatário.`)
    else if (lista.length > 10) e.push(`${p}: use no máximo 10 e-mails.`)
  }
  if (periodico.value && DESTINOS.find((d) => d.valor === tipo)?.doRegistro) e.push(`${p}: sem registro, o e-mail só pode ir para um usuário ou e-mails digitados.`)
  const copia = listaEmails(a.cfg.copia)
  if (copia.some((x) => !REGEX_EMAIL.test(x))) e.push(`${p}: há e-mail inválido na cópia.`)
  else if (copia.length > 10) e.push(`${p}: use no máximo 10 e-mails na cópia.`)
  if (!texto(a.cfg.assunto)) e.push(`${p}: preencha o assunto.`)
  if (!texto(a.cfg.corpo)) e.push(`${p}: preencha a mensagem.`)
  return e
}

const metodosHttp = ['POST', 'GET', 'PUT', 'PATCH', 'DELETE']
function rotuloParam(p: { chave: string; descricao?: string | null }) { return p.descricao || p.chave }
function paramsSimples(a: AcaoLocal) {
  return (acaoCat(a.tipo)?.configuracao ?? []).filter((p) => !['alteracoes', 'headers'].includes(p.chave))
}

/** Texto do campo sem espaços. Inputs type=number com v-model entregam número (e .trim() quebrava o Salvar). */
const texto = (v: unknown) => (v === null || v === undefined ? '' : String(v).trim())

function montarConfig(a: AcaoLocal): Record<string, unknown> {
  if (a.tipo === 'EnviarEmail') return montarEmail(a)
  const out: Record<string, unknown> = {}
  for (const p of acaoCat(a.tipo)?.configuracao ?? []) {
    if (p.chave === 'alteracoes') {
      out.alteracoes = a.alteracoes.filter((x) => x.campo).map((x) => (x.campo.startsWith('@')
        ? { campoId: Number(x.campo.slice(1)), valor: x.valor }
        : { campo: x.campo, valor: x.valor }))
    } else if (p.chave === 'headers') {
      const h: Record<string, string> = {}
      for (const linha of a.headersTexto.split('\n')) {
        const idx = linha.indexOf(':')
        if (idx > 0) h[linha.slice(0, idx).trim()] = linha.slice(idx + 1).trim()
      }
      if (Object.keys(h).length) out.headers = h
    } else {
      const v = texto(a.cfg[p.chave])
      if (v === '') continue
      if (p.tipo === 'booleano') { if (v === 'true') out[p.chave] = true; continue }
      const numerico = /id$/i.test(p.chave) || p.chave === 'prazo' || /int|num/i.test(p.tipo)
      out[p.chave] = numerico && !isNaN(Number(v)) ? Number(v) : v
    }
  }
  return out
}

function validar(): string[] {
  const e: string[] = []
  if (!nome.value.trim()) e.push('Informe o nome da automação.')
  if (!gatilho.value) e.push('Escolha o gatilho.')
  if (periodico.value && !/^\d{2}:\d{2}$/.test(horario.value)) e.push('Informe o horário de execução (HH:mm).')
  blocos.value.forEach((b, bi) => b.condicoes.forEach((c, ci) => {
    if (ehFormula(c)) { if (!texto(c.valor)) e.push(`Bloco ${bi + 1}, condição ${ci + 1}: escreva a fórmula.`); return }
    if (!c.campo) e.push(`Bloco ${bi + 1}, condição ${ci + 1}: escolha o campo.`)
    else if (operadorCat(c.operador)?.precisaValor && texto(c.valor) === '') e.push(`Bloco ${bi + 1}, condição ${ci + 1}: informe o valor.`)
  }))
  if (!acoes.value.length) e.push('Adicione ao menos uma ação.')
  acoes.value.forEach((a, i) => {
    const cat = acaoCat(a.tipo)
    if (a.tipo === 'EnviarEmail') { e.push(...validarEmail(a, i)); return }
    for (const p of cat?.configuracao ?? []) {
      if (!p.obrigatorio) continue
      if (p.chave === 'alteracoes') { if (!a.alteracoes.some((x) => x.campo)) e.push(`Ação ${i + 1} (${cat?.nome}): informe ao menos uma alteração.`) }
      else if (p.chave === 'headers') continue
      else if (!texto(a.cfg[p.chave])) e.push(`Ação ${i + 1} (${cat?.nome}): preencha "${rotuloParam(p)}".`)
    }
  })
  return e
}

async function salvar() {
  erros.value = validar()
  if (erros.value.length) return
  const entrada: AutomacaoEntrada = {
    nome: nome.value.trim(), descricao: descricao.value.trim() || null,
    entidadeAlvo: entidadeAlvo.value, gatilho: gatilho.value, ordem: 0,
    impedirCascata: impedirCascata.value, ativo: ativo.value,
    horarioExecucao: periodico.value ? horario.value : null,
    filtros: blocos.value.flatMap((b, g) => b.condicoes.map((c) => ({
      grupo: g, campoReferencia: ehFormula(c) ? 'Formula' : c.campo, operador: ehFormula(c) ? 'Formula' : c.operador,
      // A fórmula é guardada como veio (várias linhas); os demais valores vão aparados.
      valor: ehFormula(c) ? String(c.valor ?? '').trim() : operadorCat(c.operador)?.precisaValor ? texto(c.valor) : null,
    }))),
    acoes: acoes.value.map((a) => ({ tipo: a.tipo, configuracao: montarConfig(a) })),
  }
  // Remove grupos vazios mantendo numeração contínua
  const usados = [...new Set(entrada.filtros.map((f) => f.grupo))]
  entrada.filtros.forEach((f) => { f.grupo = usados.indexOf(f.grupo) })
  salvando.value = true
  try {
    const r = props.automacaoId ? await automacaoApi.atualizar(props.automacaoId, entrada) : await automacaoApi.criar(entrada)
    toast.success('Automação salva.')
    emit('salvo', r)
    emit('update:modelValue', false)
  } catch (e) {
    erros.value = mensagensDoErro(e)
    toast.error(erros.value[0] ?? 'Não foi possível salvar.')
  } finally { salvando.value = false }
}
// Esc, X e Cancelar passam por aqui: com alterações pendentes pede confirmação antes de descartar.
function fechar() {
  if (confirmandoSaida.value || formulaAberta.value) return
  if (alterado.value && !salvando.value) { confirmandoSaida.value = true; return }
  emit('update:modelValue', false)
}
function descartar() { confirmandoSaida.value = false; emit('update:modelValue', false) }
</script>

<template>
  <UiSlideOver :model-value="modelValue" :titulo="titulo" largura="760px" @update:model-value="fechar">
    <div v-if="carregando" class="estado" role="status"><i class="mdi mdi-loading mdi-spin"></i> Carregando...</div>
    <form v-else class="ed" @submit.prevent="salvar" novalidate>
      <div v-if="erros.length" class="erros" role="alert">
        <strong>Corrija antes de salvar:</strong>
        <ul><li v-for="(m, i) in erros" :key="i">{{ m }}</li></ul>
      </div>

      <!-- 1 Descrição -->
      <section class="passo">
        <h4><span class="num">1</span> Descrição</h4>
        <label class="campo"><span>Nome *</span>
          <input ref="nomeEl" v-model="nome" maxlength="200" placeholder="Ex.: Follow-up após proposta enviada" /></label>
        <label class="campo"><span>Descrição</span>
          <textarea v-model="descricao" rows="2" maxlength="1000" placeholder="Opcional"></textarea></label>
        <p class="dica">Entidade: <UiBadge tom="destaque">{{ entidadeCat?.nome ?? entidadeAlvo }}</UiBadge></p>
      </section>

      <!-- 2 Gatilho -->
      <section class="passo">
        <h4><span class="num">2</span> Gatilho</h4>
        <label class="campo"><span>Quando executar *</span>
          <select v-model="gatilho">
            <option value="" disabled>Selecione...</option>
            <option v-for="g in gatilhosDaEntidade" :key="g.valor" :value="g.valor" :disabled="!g.implementado">
              {{ g.nome }}{{ g.implementado ? '' : ' (em breve)' }}
            </option>
          </select></label>
        <p v-if="gatilhosDaEntidade.some((g) => !g.implementado)" class="aviso">
          <i class="mdi mdi-information-outline"></i>
          Gatilhos marcados como "em breve" ainda não são disparados pelo sistema e não podem ser usados.
        </p>
        <p v-if="gatilhoSel?.observacao" class="dica">{{ gatilhoSel.observacao }}</p>
        <div v-if="periodico" class="linha">
          <label class="campo"><span>Horário ({{ nomeFuso() }}) *</span><input v-model="horario" type="time" /></label>
          <p class="dica">Executa uma vez por dia, no horário informado, no relógio da conta ({{ nomeFuso() }}). Intervalos personalizados e data de início ainda não são suportados pelo motor.
            Sem registro associado, só as ações Criar tarefa, Registrar interação, Executar webhook e Enviar e-mail (para usuário fixo ou e-mails digitados) são aceitas.</p>
        </div>
        <label class="check"><input v-model="impedirCascata" type="checkbox" />
          Impedir disparo por outras automações</label>
        <label class="check"><input v-model="ativo" type="checkbox" /> Automação ativa</label>
      </section>

      <!-- 3 Filtro -->
      <section class="passo">
        <h4><span class="num">3</span> Filtro <small>(opcional)</small></h4>
        <p class="dica">Condições dentro de um bloco valem em conjunto (E). Basta um bloco ser verdadeiro (OU entre blocos). Sem condições, a automação sempre executa.</p>
        <template v-for="(b, bi) in blocos" :key="b.uid">
          <div v-if="bi > 0" class="ou" aria-hidden="true">OU</div>
          <div class="bloco" role="group" :aria-label="`Bloco de condições ${bi + 1}`">
            <div class="bloco-head">
              <strong>Bloco {{ bi + 1 }}</strong>
              <span class="grow"></span>
              <button type="button" class="ico" :aria-label="`Duplicar bloco ${bi + 1}`" title="Duplicar bloco" @click="duplicarBloco(bi)"><i class="mdi mdi-content-copy"></i></button>
              <button type="button" class="ico perigo" :aria-label="`Remover bloco ${bi + 1}`" title="Remover bloco" @click="removerBloco(bi)"><i class="mdi mdi-delete-outline"></i></button>
            </div>
            <p v-if="!b.condicoes.length" class="dica">Bloco sem condições.</p>
            <template v-for="(c, ci) in b.condicoes" :key="ci">
              <div v-if="ci > 0" class="e" aria-hidden="true">E</div>
              <div class="cond">
                <select v-model="c.campo" :aria-label="`Campo da condição ${ci + 1}`" @change="trocouCampo(c)">
                  <optgroup label="Campos do sistema">
                    <option v-for="f in camposFiltro" :key="f.nome" :value="f.nome">{{ f.soFiltro && f.nome === 'EtiquetaId' ? 'EtiquetaId (a etiqueta do evento)' : f.nome }}</option>
                  </optgroup>
                  <optgroup v-if="camposPersonalizados.length" label="Campos personalizados">
                    <option v-for="f in camposPersonalizados" :key="f.id" :value="`@${f.id}`">{{ f.nome }}</option>
                  </optgroup>
                  <optgroup v-if="podeFormula" label="Condição avançada">
                    <option :value="CAMPO_FORMULA">Fórmula (verdadeiro ou falso)</option>
                  </optgroup>
                </select>
                <button v-if="ehFormula(c)" type="button" class="formula-btn" :aria-label="`Fórmula da condição ${ci + 1}`" @click="abrirFormula(bi, ci)">
                  <i class="mdi mdi-function-variant"></i>
                  <code v-if="c.valor">{{ resumoFormula(c.valor) }}</code><span v-else>Escrever fórmula</span>
                </button>
                <select v-if="!ehFormula(c)" v-model="c.operador" :aria-label="`Operador da condição ${ci + 1}`">
                  <option v-for="o in operadoresComuns" :key="o.valor" :value="o.valor" :disabled="!o.implementado">
                    {{ o.nome }}{{ o.implementado ? '' : ' (em breve)' }}</option>
                </select>
                <template v-if="!ehFormula(c) && operadorCat(c.operador)?.precisaValor !== false">
                  <select v-if="tipoInput(c) === 'booleano'" v-model="c.valor" :aria-label="`Valor da condição ${ci + 1}`">
                    <option value="">Selecione...</option><option value="true">Sim</option><option value="false">Não</option>
                  </select>
                  <select v-else-if="tipoInput(c) === 'enum'" v-model="c.valor" :aria-label="`Valor da condição ${ci + 1}`">
                    <option value="">Selecione...</option>
                    <option v-for="op in campoCat(c.campo)?.opcoes ?? []" :key="op" :value="op">{{ op }}</option>
                  </select>
                  <input v-else-if="tipoInput(c) === 'data'" v-model="c.valor" type="date" :aria-label="`Valor da condição ${ci + 1}`" />
                  <select v-else-if="c.campo === 'EtapaId' && entidadeAlvo === 'Negocio' && etapas.length" v-model="c.valor" :aria-label="`Etapa da condição ${ci + 1}`">
                    <option value="">Selecione...</option>
                    <option v-for="o in etapas" :key="o.id" :value="String(o.id)">{{ o.nome }}</option>
                  </select>
                  <select v-else-if="c.campo === 'EtiquetaId' && etiquetas.length" v-model="c.valor" :aria-label="`Etiqueta da condição ${ci + 1}`">
                    <option value="">Selecione...</option>
                    <option v-for="o in etiquetas" :key="o.id" :value="String(o.id)">{{ o.nome }}</option>
                  </select>
                  <input v-else-if="tipoInput(c) === 'numero'" v-model="c.valor" type="number" step="any" :aria-label="`Valor da condição ${ci + 1}`" />
                  <input v-else v-model="c.valor" :aria-label="`Valor da condição ${ci + 1}`" placeholder="Valor" />
                </template>
                <span v-else-if="!ehFormula(c)" class="dica sem-valor">sem valor</span>
                <button type="button" class="ico perigo" :aria-label="`Remover condição ${ci + 1}`" @click="removerCondicao(b, ci)"><i class="mdi mdi-close"></i></button>
              </div>
            </template>
            <button type="button" class="link" @click="addCondicao(b)"><i class="mdi mdi-plus"></i> Adicionar condição</button>
          </div>
        </template>
        <button type="button" class="btn sec" @click="addBloco"><i class="mdi mdi-plus"></i> Adicionar bloco (OU)</button>
        <p v-if="etiquetaGatilho" class="dica">Para filtrar pela etiqueta, use a condição "EtiquetaId" e escolha a etiqueta.</p>
      </section>

      <!-- 4 Ações -->
      <section class="passo">
        <h4><span class="num">4</span> Ações</h4>
        <p class="dica">Executadas em sequência, de cima para baixo.</p>
        <p v-if="!acoes.length" class="vazio">Nenhuma ação adicionada.</p>
        <ol class="acoes">
          <li v-for="(a, i) in acoes" :key="a.uid" class="acao">
            <div class="acao-head">
              <span class="num sm">{{ i + 1 }}</span>
              <strong>{{ acaoCat(a.tipo)?.nome ?? a.tipo }}</strong>
              <span class="grow"></span>
              <button type="button" class="ico" :disabled="i === 0" :aria-label="`Mover ação ${i + 1} para cima`" @click="mover(i, -1)"><i class="mdi mdi-arrow-up"></i></button>
              <button type="button" class="ico" :disabled="i === acoes.length - 1" :aria-label="`Mover ação ${i + 1} para baixo`" @click="mover(i, 1)"><i class="mdi mdi-arrow-down"></i></button>
              <button type="button" class="ico perigo" :aria-label="`Remover ação ${i + 1}`" @click="removerAcao(i)"><i class="mdi mdi-delete-outline"></i></button>
            </div>

            <!-- EditarDados -->
            <div v-if="a.tipo === 'EditarDados'" class="cfg">
              <div v-for="(alt, k) in a.alteracoes" :key="k" class="cond">
                <select v-model="alt.campo" :aria-label="`Campo da alteração ${k + 1}`">
                  <option value="">Campo...</option>
                  <optgroup label="Campos do sistema">
                    <option v-for="f in campos.filter((x) => x.editavel !== false)" :key="f.nome" :value="f.nome">{{ f.nome }}</option>
                  </optgroup>
                  <optgroup v-if="camposPersonalizados.length" label="Campos personalizados">
                    <option v-for="f in camposPersonalizados" :key="f.id" :value="`@${f.id}`">{{ f.nome }}</option>
                  </optgroup>
                </select>
                <input v-model="alt.valor" :aria-label="`Novo valor da alteração ${k + 1}`" placeholder="Novo valor" />
                <button type="button" class="ico perigo" :aria-label="`Remover alteração ${k + 1}`" @click="a.alteracoes.splice(k, 1)"><i class="mdi mdi-close"></i></button>
              </div>
              <button type="button" class="link" @click="a.alteracoes.push({ campo: '', valor: '' })"><i class="mdi mdi-plus"></i> Adicionar campo</button>
            </div>

            <!-- EnviarEmail: destinatário, cópia, assunto, corpo e as variáveis do registro -->
            <div v-else-if="a.tipo === 'EnviarEmail'" class="cfg">
              <label class="campo"><span>Enviar para *</span>
                <select v-model="a.cfg.destTipo" :aria-label="`Destinatário da ação ${i + 1}`">
                  <option v-for="d in destinosDisponiveis" :key="d.valor" :value="d.valor">{{ d.rotulo }}</option>
                </select></label>
              <label v-if="a.cfg.destTipo === 'usuario'" class="campo"><span>Usuário *</span>
                <select v-model="a.cfg.destUsuarioId" :aria-label="`Usuário destinatário da ação ${i + 1}`">
                  <option value="">Selecione...</option>
                  <option v-for="o in usuarios" :key="o.id" :value="String(o.id)">{{ o.nome }}</option>
                </select></label>
              <label v-if="a.cfg.destTipo === 'emails'" class="campo"><span>E-mails * (separe por vírgula ou linha)</span>
                <textarea v-model="a.cfg.destEmails" rows="2" placeholder="fulano@empresa.com.br, outro@empresa.com.br"></textarea></label>
              <label class="campo"><span>Com cópia para (e-mails fixos, opcional)</span>
                <input v-model="a.cfg.copia" placeholder="gestor@empresa.com.br" /></label>
              <label class="campo"><span>Assunto *</span>
                <input v-model="a.cfg.assunto" maxlength="200" placeholder="Ex.: Novo negócio: $negocio.Titulo"
                  @focus="lembrarCampo($event, a, 'assunto')" /></label>
              <label class="campo"><span>Mensagem *</span>
                <textarea v-model="a.cfg.corpo" rows="6" maxlength="5000" placeholder="Olá $usuario.Nome, o negócio $negocio.Titulo de $cliente.Nome foi criado."
                  @focus="lembrarCampo($event, a, 'corpo')"></textarea></label>
              <p class="dica">Texto simples ou HTML simples. Os valores das variáveis entram sempre como texto. Variável sem valor fica vazia.</p>
              <details v-if="variaveis.length" class="variaveis">
                <summary>Variáveis disponíveis ({{ variaveis.reduce((s, g) => s + g.campos.length, 0) }})</summary>
                <p class="dica">Clique para inserir no assunto ou na mensagem. Datas e valores aceitam formato, como $negocio.Valor|extenso.</p>
                <div v-for="g in variaveis" :key="g.raiz" class="var-grupo">
                  <strong>{{ g.rotulo }}</strong>
                  <div class="var-lista">
                    <button v-for="v in g.campos" :key="v.caminho" type="button" class="var" :title="v.caminho" @click="inserirVariavel(a, v.caminho)">{{ v.rotulo }}</button>
                  </div>
                </div>
              </details>
            </div>

            <!-- Demais ações: formulário por parâmetro do catálogo -->
            <div v-else class="cfg">
              <template v-for="p in paramsSimples(a)" :key="p.chave">
              <label v-if="p.tipo === 'booleano'" class="campo-check">
                <input type="checkbox" :checked="a.cfg[p.chave] === 'true'"
                  @change="a.cfg[p.chave] = ($event.target as HTMLInputElement).checked ? 'true' : ''" />
                <span>{{ rotuloParam(p) }}</span>
              </label>
              <label v-else class="campo">
                <span>{{ rotuloParam(p) }}{{ p.obrigatorio ? ' *' : '' }}</span>
                <select v-if="p.chave === 'tipoAtividadeId'" v-model="a.cfg[p.chave]">
                  <option value="">{{ a.tipo === 'CriarTarefa' ? 'Tipo padrão' : 'Todos os tipos' }}</option>
                  <option v-for="o in tiposAtividade" :key="o.id" :value="String(o.id)">{{ o.nome }}</option>
                </select>
                <select v-else-if="a.tipo === 'ExecutarWebhook' && p.chave === 'metodo'" v-model="a.cfg[p.chave]">
                  <option v-for="m in metodosHttp" :key="m" :value="m">{{ m }}</option>
                </select>
                <select v-else-if="opcoesRef(p.chave).length" v-model="a.cfg[p.chave]">
                  <option value="">{{ p.chave === 'responsavelId' ? 'Responsável do registro' : p.chave === 'motivoPerdaId' ? 'Sem motivo' : p.chave === 'tipoInteracaoId' ? 'Tipo padrão' : 'Selecione...' }}</option>
                  <option v-for="o in opcoesRef(p.chave)" :key="o.id" :value="String(o.id)">{{ o.nome }}</option>
                </select>
                <input v-else-if="p.chave === 'prazo' || /id$/i.test(p.chave) || /int|num/i.test(p.tipo)" v-model="a.cfg[p.chave]" type="number" min="0" />
                <textarea v-else-if="p.chave === 'corpo' || p.chave === 'descricao'" v-model="a.cfg[p.chave]" rows="3"></textarea>
                <input v-else v-model="a.cfg[p.chave]" :type="p.chave === 'url' ? 'url' : 'text'" />
              </label>
              </template>
              <label v-if="a.tipo === 'ExecutarWebhook'" class="campo"><span>Cabeçalhos (um por linha, "Nome: valor")</span>
                <textarea v-model="a.headersTexto" rows="2"></textarea></label>
            </div>
          </li>
        </ol>
        <div class="linha add-acao">
          <select v-model="novaAcaoTipo" aria-label="Tipo de ação a adicionar">
            <option value="">Escolha uma ação...</option>
            <option v-for="a in acoesDisponiveis" :key="a.valor" :value="a.valor" :disabled="!a.implementado">
              {{ a.nome }}{{ a.implementado ? '' : ' (em breve)' }}</option>
          </select>
          <button type="button" class="btn sec" :disabled="!novaAcaoTipo" @click="adicionarAcao"><i class="mdi mdi-plus"></i> Adicionar ação</button>
        </div>
        <p v-if="acoesDisponiveis.some((a) => !a.implementado)" class="aviso">
          <i class="mdi mdi-information-outline"></i> Ações "em breve" ainda não são executadas pelo motor.
        </p>
      </section>
    </form>
    <EditorFormula
      v-if="formulaAberta"
      :model-value="formulaDaAberta"
      :entidade="entidadeAlvo"
      titulo="Condição por fórmula"
      tipo-retorno="booleano"
      @salvar="salvarFormula"
      @fechar="formulaAberta = null"
    />
    <template #rodape>
      <div v-if="confirmandoSaida" class="sair" role="alertdialog" aria-label="Descartar alterações">
        <span>Descartar as alterações não salvas?</span>
        <button type="button" ref="continuarEl" class="btn sec" @click="confirmandoSaida = false">Continuar editando</button>
        <button type="button" class="btn danger" @click="descartar">Descartar</button>
      </div>
      <button type="button" class="btn sec" @click="fechar">Cancelar</button>
      <button type="button" class="btn pri" :disabled="salvando || carregando" @click="salvar">
        <i v-if="salvando" class="mdi mdi-loading mdi-spin"></i> Salvar
      </button>
    </template>
  </UiSlideOver>
</template>

<style scoped>
.estado { text-align: center; padding: 40px; color: var(--text-muted); }
.ed { display: flex; flex-direction: column; gap: 22px; }
.passo { display: flex; flex-direction: column; gap: 10px; }
.passo h4 { display: flex; align-items: center; gap: 8px; font-size: 14px; color: var(--text-primary); }
.passo h4 small { color: var(--text-muted); font-weight: 400; }
.num { width: 22px; height: 22px; border-radius: 50%; background: var(--accent); color: #fff; font-size: 12px; display: inline-flex; align-items: center; justify-content: center; flex-shrink: 0; }
.num.sm { width: 20px; height: 20px; font-size: 11px; }
.campo { display: flex; flex-direction: column; gap: 4px; font-size: 12px; color: var(--text-muted); flex: 1; }
.campo-check { display: flex; align-items: center; gap: 8px; font-size: 13px; color: var(--text-primary); cursor: pointer; }
.campo-check input { width: 16px; height: 16px; padding: 0; }
input, select, textarea { background: var(--bg-secondary); border: 1px solid var(--border); border-radius: 6px; color: var(--text-primary); padding: 7px 9px; font-size: 13px; font-family: inherit; min-width: 0; }
input:focus, select:focus, textarea:focus, button:focus-visible { outline: 2px solid var(--accent); outline-offset: 1px; }
textarea { resize: vertical; }
.dica { font-size: 12px; color: var(--text-muted); }
.aviso { font-size: 12px; color: #f59e0b; display: flex; gap: 6px; align-items: flex-start; }
.vazio { font-size: 13px; color: var(--text-muted); padding: 10px; border: 1px dashed var(--border); border-radius: 8px; text-align: center; }
.erros { background: rgba(239, 68, 68, .1); border: 1px solid var(--danger); color: var(--danger); border-radius: 8px; padding: 10px 14px; font-size: 13px; }
.erros ul { margin: 6px 0 0 18px; }
.check { display: flex; gap: 8px; align-items: center; font-size: 13px; color: var(--text-secondary); cursor: pointer; }
.linha { display: flex; gap: 10px; align-items: flex-end; flex-wrap: wrap; }
.grow { flex: 1; }
.bloco { border: 1px solid var(--border); background: var(--bg-secondary); border-radius: 10px; padding: 10px; display: flex; flex-direction: column; gap: 8px; }
.bloco-head { display: flex; align-items: center; gap: 4px; font-size: 13px; }
.ou, .e { font-size: 11px; font-weight: 700; color: var(--accent); text-align: center; }
.e { text-align: left; padding-left: 4px; }
.cond { display: flex; gap: 6px; align-items: center; }
.cond > select:first-child { flex: 1.2; }
.cond > select, .cond > input { flex: 1; }
.sem-valor { flex: 1; }
.formula-btn { flex: 2; min-width: 0; display: flex; align-items: center; gap: 6px; text-align: left; background: var(--bg-secondary); border: 1px dashed var(--accent); border-radius: 6px; color: var(--text-primary); padding: 7px 9px; font-size: 13px; font-family: inherit; cursor: pointer; }
.formula-btn code { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; font-size: 12px; }
.formula-btn span { color: var(--text-muted); }
.acoes { list-style: none; display: flex; flex-direction: column; gap: 10px; padding: 0; margin: 0; }
.acao { border: 1px solid var(--border); border-radius: 10px; background: var(--bg-secondary); padding: 10px; display: flex; flex-direction: column; gap: 8px; }
.acao-head { display: flex; align-items: center; gap: 8px; font-size: 13px; }
.cfg { display: flex; flex-direction: column; gap: 8px; }
.variaveis { border: 1px solid var(--border); border-radius: 8px; padding: 8px 10px; font-size: 12px; color: var(--text-secondary); }
.variaveis summary { cursor: pointer; }
.var-grupo { display: flex; flex-direction: column; gap: 4px; margin-top: 8px; }
.var-lista { display: flex; flex-wrap: wrap; gap: 4px; max-height: 110px; overflow-y: auto; }
.var { background: var(--bg-surface); border: 1px solid var(--border); border-radius: 12px; color: var(--text-secondary); cursor: pointer; font-size: 11px; padding: 2px 8px; font-family: inherit; }
.var:hover { background: var(--bg-elevated); color: var(--text-primary); }
.add-acao select { flex: 1; }
.ico { width: 28px; height: 28px; border-radius: 6px; border: 1px solid var(--border); background: var(--bg-surface); color: var(--text-secondary); cursor: pointer; display: inline-flex; align-items: center; justify-content: center; flex-shrink: 0; }
.ico:hover:not(:disabled) { background: var(--bg-elevated); color: var(--text-primary); }
.ico.perigo:hover:not(:disabled) { color: var(--danger); border-color: var(--danger); }
.ico:disabled { opacity: .3; cursor: default; }
.link { align-self: flex-start; background: none; border: 0; color: var(--accent); cursor: pointer; font-size: 12px; padding: 2px 0; }
.btn { display: inline-flex; align-items: center; gap: 6px; padding: 8px 14px; border-radius: 8px; font-size: 13px; cursor: pointer; border: 1px solid var(--border); }
.btn.sec { background: var(--bg-surface); color: var(--text-secondary); align-self: flex-start; }
.btn.sec:hover:not(:disabled) { background: var(--bg-elevated); color: var(--text-primary); }
.btn.pri { background: var(--accent); border-color: var(--accent); color: #fff; }
.btn.pri:hover:not(:disabled) { background: var(--accent-hover); }
.btn.danger { background: var(--danger); border-color: var(--danger); color: #fff; }
.sair { display: flex; align-items: center; gap: 8px; margin-right: auto; font-size: 13px; color: var(--text-secondary); }
.btn:disabled { opacity: .5; cursor: default; }
</style>
