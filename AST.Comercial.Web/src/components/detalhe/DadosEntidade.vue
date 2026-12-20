<script setup lang="ts">
import { localeConta } from '@/composables/formatosRegionais'
import { ref, computed, watch, onMounted } from 'vue'
import { apiRequest, odataRequest, odataTodos, montarQuery } from '@/services/api'
import { lista, mensagemErro, lit, formatarData, formatarValorMoeda, type Registro, type MoedaInfo } from '@/composables/useEntidadeDetalhe'
import { useToast } from '@/composables/useToast'
import DetalheEstado from './DetalheEstado.vue'
import CampoMoeda from './CampoMoeda.vue'
import CampoDoFormulario from '@/components/shared/CampoDoFormulario.vue'
import CampoAnexo from '@/components/shared/CampoAnexo.vue'
import CampoRaro from '@/components/shared/CampoRaro.vue'
import { ehAssinatura, ehAssinaturaPendente, ehConsentimento, ehTipoRaro, formatarDuracao, resumirConsentimento } from '@/composables/camposRaros'
import { carregarIdiomaConta, rotuloNoIdioma, useIdiomaConta } from '@/composables/useIdiomaConta'
import { EXPAND_OPCOES, ehReferencia, lerValores, mesmoValor, paraEnvio, salvarValores, type CampoDef as DefPersonalizado, type ValorSimples } from '@/composables/useValoresCampo'

/**
 * Aba "Dados": mostra e edita os campos do registro.
 * Segue o formulário da entidade (o do funil, para negócios, ou o padrão): seções, ordem, rótulos, largura,
 * campos do sistema e personalizados. Campo marcado como oculto no formulário não aparece. Campos de `padrao`
 * que o formulário não cita vão para "Outros dados"; sem formulário, a tela usa só `padrao`.
 */
export interface CampoDef {
  nome: string
  rotulo: string
  /** `moeda` = valor monetário, formatado com o símbolo da moeda do registro (campo MoedaId). */
  tipo: 'texto' | 'area' | 'numero' | 'moeda' | 'data' | 'bool' | 'select'
  opcoes?: { id: number; nome: string }[]
  somenteLeitura?: boolean
  obrigatorio?: boolean
  /** Campo personalizado posicionado pelo formulário (o valor fica em api/valores-campo). */
  campoId?: number
  /** Colunas que o campo ocupa na grade da seção (do formulário). */
  largura?: number | null
}

interface SecaoForm { Id: number; Nome: string; Ordem: number; Colunas: number; Colapsavel: boolean; IniciaColapsada: boolean }
interface CampoForm { Id: number; NomeCampoFixo: string | null; CampoId: number | null; LarguraColunas: number | null; Rotulo: string | null; Placeholder: string | null; Dica: string | null; Ordem: number; Obrigatorio: boolean; Visivel: boolean; SomenteLeitura: boolean; SecaoFormularioId: number | null }
interface SecaoView { id: number | null; nome: string; colunas: number; campos: CampoDef[]; dicas: Record<string, string> }

const props = defineProps<{
  entidade: 'Cliente' | 'Negocio'
  endpoint: 'Clientes' | 'Negocios'
  registro: Registro
  padrao: CampoDef[]
  /** Formulário a usar (ex.: o do funil do negócio). Vazio = formulário padrão da entidade. */
  formularioId?: number | null
  /** Ocultar a edição (ex.: sem permissão). */
  somenteLeitura?: boolean
  /** Moedas (odata/Moedas) para o símbolo dos campos monetários. */
  moedas?: MoedaInfo[]
  /** Na leitura, esconde campos sem valor (com o botão "Mostrar campos vazios"). Na edição aparecem todos. */
  ocultarVazios?: boolean
  /** Campos já mostrados no cabeçalho da tela: só aparecem na edição. */
  ocultarCampos?: string[]
}>()
const emit = defineEmits<{ salvo: [] }>()
const mostrarVazios = ref(false)

const toast = useToast()
const carregando = ref(false)
const erro = ref('')
const editando = ref(false)
const salvando = ref(false)
const secoes = ref<SecaoView[]>([])
const valores = ref<Record<string, any>>({})
const tiposEsquema = ref<Record<string, string>>({})
const colapsadas = ref<Set<number>>(new Set())
/** Campos personalizados que o formulário posiciona (visíveis) ou esconde: não repetem na seção do fim. */
const personalizadosNoForm = ref<Set<number>>(new Set())

const BLOQUEADOS = new Set(['Id', 'EmpresaId', 'CriadoEm', 'AtualizadoEm', 'Ativo', 'ChaveExterna', 'SenhaHash'])

function paraEntrada(def: CampoDef, v: unknown): any {
  if (def.tipo === 'data') return typeof v === 'string' && v ? v.slice(0, 10) : ''
  if (def.tipo === 'bool') return !!v
  if (v === null || v === undefined) return ''
  return v
}

const ISO_DATA = /^\d{4}-\d{2}-\d{2}(T|$)/
const NOME_MONETARIO = /^(Valor|Preco|Custo|Desconto|Total|Receita|Faturamento)/


function defDoNome(nome: string, rotulo?: string | null, somenteLeitura = false, obrigatorio = false): CampoDef {
  const base = props.padrao.find((c) => c.nome === nome)
  if (base) return { ...base, rotulo: rotulo || base.rotulo, somenteLeitura: base.somenteLeitura || somenteLeitura, obrigatorio: base.obrigatorio || obrigatorio }
  const t = tiposEsquema.value[nome] ?? typeof props.registro[nome]
  const bruto = props.registro[nome]
  let tipo: CampoDef['tipo'] = t === 'number' ? 'numero' : t === 'boolean' ? 'bool' : t === 'datetime' ? 'data' : 'texto'
  if (tipo === 'texto' && typeof bruto === 'string' && ISO_DATA.test(bruto)) tipo = 'data'
  if (tipo === 'texto' && typeof bruto === 'boolean') tipo = 'bool'
  if (tipo === 'texto' && typeof bruto === 'number') tipo = 'numero'
  if (tipo === 'numero' && props.entidade === 'Negocio' && NOME_MONETARIO.test(nome)) tipo = 'moeda'
  return { nome, rotulo: rotulo || nome, tipo, somenteLeitura, obrigatorio }
}

async function carregarLayout() {
  carregando.value = true
  erro.value = ''
  try {
    const esquema = await odataRequest<any>('GET', `Campos@Esquema(${props.entidade})`).catch(() => null)
    const prop = esquema?.['$registro']?.propriedades ?? {}
    tiposEsquema.value = Object.fromEntries(Object.entries(prop).map(([k, v]: any) => [k, String(v?.tipo ?? '')]))

    let montado: SecaoView[] = []
    const filtro = props.formularioId ? `Id eq ${props.formularioId}` : `EntidadeAlvo eq '${lit(props.entidade)}' and Padrao eq true`
    let forms = lista<Registro>(await odataRequest<unknown>('GET', `Formularios${montarQuery({ $filter: filtro, $top: 1 })}`).catch(() => null))
    // Formulário do funil excluído: volta ao padrão da entidade.
    if (!forms.length && props.formularioId)
      forms = lista<Registro>(await odataRequest<unknown>('GET', `Formularios${montarQuery({ $filter: `EntidadeAlvo eq '${lit(props.entidade)}' and Padrao eq true`, $top: 1 })}`).catch(() => null))
    const formId = forms[0]?.Id as number | undefined
    const ocultosNoForm = new Set<string>()
    personalizadosNoForm.value = new Set()
    if (formId) {
      const [rs, rc] = await Promise.all([
        odataRequest<unknown>('GET', `SecoesFormulario${montarQuery({ $filter: `FormularioId eq ${formId}`, $orderby: 'Ordem asc', $top: 100 })}`),
        odataRequest<unknown>('GET', `CamposFormulario${montarQuery({ $filter: `FormularioId eq ${formId}`, $orderby: 'Ordem asc', $top: 100 })}`),
      ])
      const sec = lista<SecaoForm>(rs)
      const todosDoForm = lista<CampoForm>(rc)
      for (const c of todosDoForm) {
        if (c.CampoId) personalizadosNoForm.value.add(c.CampoId)
        else if (!c.Visivel && c.NomeCampoFixo) ocultosNoForm.add(c.NomeCampoFixo)
      }
      // Só campos que existem no registro como valor simples (o formulário pode citar campos de outras origens),
      // e os personalizados (o valor vem de api/valores-campo).
      const cps = todosDoForm.filter((c) => {
        if (c.CampoId) return c.Visivel
        const n = c.NomeCampoFixo
        if (!c.Visivel || !n || !(n in props.registro) || BLOQUEADOS.has(n)) return false
        const v = props.registro[n]
        return v === null || typeof v !== 'object'
      })
      const grupos: { id: number | null; nome: string; colunas: number; colapsavel: boolean; inicia: boolean }[] = [
        { id: null, nome: 'Informações gerais', colunas: 2, colapsavel: false, inicia: false },
        ...sec.sort((a, b) => a.Ordem - b.Ordem).map((s) => ({ id: s.Id, nome: s.Nome, colunas: s.Colunas || 2, colapsavel: s.Colapsavel, inicia: s.IniciaColapsada })),
      ]
      for (const g of grupos) {
        const doGrupo = cps.filter((c) => (c.SecaoFormularioId ?? null) === g.id).sort((a, b) => a.Ordem - b.Ordem)
        if (!doGrupo.length) continue
        const dicas: Record<string, string> = {}
        const campos = doGrupo.map((c): CampoDef => {
          if (c.CampoId) {
            if (c.Dica) dicas[`c:${c.CampoId}`] = c.Dica
            return { nome: `c:${c.CampoId}`, rotulo: c.Rotulo ?? '', tipo: 'texto', campoId: c.CampoId, largura: c.LarguraColunas, somenteLeitura: c.SomenteLeitura, obrigatorio: c.Obrigatorio }
          }
          if (c.Dica) dicas[c.NomeCampoFixo!] = c.Dica
          return { ...defDoNome(c.NomeCampoFixo!, c.Rotulo, c.SomenteLeitura, c.Obrigatorio), largura: c.LarguraColunas }
        })
        montado.push({ id: g.id, nome: g.nome, colunas: g.colunas, campos, dicas })
        if (g.inicia && g.id !== null) colapsadas.value.add(g.id)
      }
    }
    if (!montado.length) {
      montado = [{ id: null, nome: 'Informações gerais', colunas: 2, campos: props.padrao, dicas: {} }]
    } else {
      // Campos importantes da entidade que o formulário padrão não cobre (ex.: status, origem).
      const usados = new Set(montado.flatMap((s) => s.campos.map((c) => c.nome)))
      const restantes = props.padrao.filter((c) => !usados.has(c.nome) && !ocultosNoForm.has(c.nome))
      if (restantes.length) montado.push({ id: null, nome: 'Outros dados', colunas: 2, campos: restantes, dicas: {} })
    }
    secoes.value = montado
    reiniciarValores()
  } catch (e) {
    erro.value = mensagemErro(e, 'Não foi possível carregar os campos')
  } finally {
    carregando.value = false
  }
}

/** Campos do sistema (os personalizados posicionados pelo formulário são tratados à parte). */
function todosCampos(): CampoDef[] {
  return secoes.value.flatMap((s) => s.campos).filter((c) => !c.campoId)
}

// ---- campos personalizados (valores em api/valores-campo; calculados por fórmula ficam só leitura)
interface Personalizado extends DefPersonalizado { Descricao?: string | null; SomenteLeitura: boolean; Formula?: string | null; Visivel: boolean; Ordem: number }
const personalizados = ref<Personalizado[]>([])
const valoresPersonalizados = ref<Record<string, ValorSimples>>({})
const edicaoPersonalizados = ref<Record<string, ValorSimples>>({})
const calculado = (c: Personalizado) => !!c.Formula?.trim() || c.Tipo === 'DataRelativa'
const { idioma } = useIdiomaConta()
/** Título do campo: o traduzido (idioma da conta), senão o do formulário e, por fim, o nome em pt-BR. */
function rotuloPers(p: Personalizado, doForm?: string | null): string {
  const t = rotuloNoIdioma(p, idioma.value)
  return (t !== p.Nome ? t : '') || doForm || p.Nome
}
/** Obrigatório: consentimento só vale aceito; assinatura, existente ou desenhada. */
function vazioPers(c: Personalizado, v: unknown): boolean {
  if (c.Tipo === 'Consentimento') return !(v === true || (ehConsentimento(v) && v.aceito))
  if (c.Tipo === 'Assinatura') return !(ehAssinatura(v) || ehAssinaturaPendente(v))
  return v === '' || v === null || v === undefined || (Array.isArray(v) && !v.length)
}

// ---- regras condicionais (fórmulas de ocultar / obrigatório / bloquear), avaliadas pelo servidor com os dados salvos
interface EstadoCampo { oculto: boolean; obrigatorio: boolean; bloqueado: boolean }
const estados = ref<Record<string, EstadoCampo>>({})
let temRegras = false
async function carregarEstados() {
  if (!props.registro.Id) { estados.value = {}; return }
  estados.value = await apiRequest<Record<string, EstadoCampo>>('GET', `/api/formulas/estado/${props.entidade}/${props.registro.Id}`).catch(() => ({}))
  temRegras = Object.keys(estados.value).length > 0
}

// Ao vivo: durante a edição, reavalia as regras com o que está digitado (sem salvar).
let temporizadorEstado: ReturnType<typeof setTimeout> | null = null
let versaoEstado = 0
function reavaliarEmEdicao() {
  if (!editando.value || !temRegras || !props.registro.Id) return
  if (temporizadorEstado) clearTimeout(temporizadorEstado)
  temporizadorEstado = setTimeout(async () => {
    const atual = ++versaoEstado
    const r = await apiRequest<Record<string, EstadoCampo>>('POST', `/api/formulas/estado/${props.entidade}/${props.registro.Id}`, {
      nativos: alterados.value,
      personalizados: Object.fromEntries(Object.entries(personalizadosAlterados.value).map(([k, v]) => [k, paraEnvio(v)])),
    }).catch(() => null)
    if (r && atual === versaoEstado && editando.value) estados.value = r
  }, 400)
}
const chaveNativo = (nome: string) => `${props.entidade}_${nome}`
const ocultoNativo = (c: CampoDef) => estados.value[chaveNativo(c.nome)]?.oculto === true
// O estado do servidor já combina regra fixa, fórmula e permissão por campo (\"obrigatório para\"); sem estado, vale o formulário.
const obrigNativo = (c: CampoDef) => { const e = estados.value[chaveNativo(c.nome)]; return e ? e.obrigatorio : !!c.obrigatorio }
const bloqNativo = (c: CampoDef) => !!c.somenteLeitura || estados.value[chaveNativo(c.nome)]?.bloqueado === true
const ocultoPers = (c: Personalizado) => estados.value[c.Chave]?.oculto === true
const obrigPers = (c: Personalizado) => { const e = estados.value[c.Chave]; return e ? e.obrigatorio : !ocultoPers(c) && c.Obrigatorio }
const bloqPers = (c: Personalizado) => c.SomenteLeitura || calculado(c) || estados.value[c.Chave]?.bloqueado === true
const personalizadosVisiveis = computed(() => personalizados.value.filter((c) => !ocultoPers(c) && !personalizadosNoForm.value.has(c.Id)))
const persPorId = (id: number | undefined) => personalizados.value.find((p) => p.Id === id)
/** Posicionado pelo formulário: obrigatório pelo campo/estado ou pelo próprio formulário (se o usuário pode editar). */
const obrigNoForm = (p: Personalizado, c: CampoDef) => obrigPers(p) || (!!c.obrigatorio && !bloqPers(p) && !ocultoPers(p))
const estiloLargura = (c: CampoDef, colunas: number) => (c.largura && c.largura > 1 ? { '--dd-span': Math.min(c.largura, colunas) } : undefined)

async function carregarPersonalizados() {
  const q = montarQuery({
    $filter: `EntidadeAlvo eq '${lit(props.entidade)}' and Nativo eq false and Visivel eq true`,
    $select: 'Id,Nome,Chave,Tipo,Nativo,Obrigatorio,TamanhoMaximo,Descricao,SomenteLeitura,Formula,Visivel,Ordem,EntidadeReferencia,Mascara,ExibirComoInterruptor,PermiteMultiplosValores,ArquivoTamanhoMaximoMb,ArquivoTiposPermitidos,FiltroItens,FormulaFiltroItens,RotuloEnUs,RotuloEs,ConsentimentoTexto,ConsentimentoVersao,DataRelativaBase,DataRelativaQuantidade,DataRelativaUnidade,ValorMinimo,ValorMaximo',
    $expand: EXPAND_OPCOES,
    $orderby: 'Ordem asc,Id asc',
  })
  personalizados.value = await odataTodos<Personalizado>(`Campos${q}`).catch(() => [])
  await carregarIdiomaConta()
  await carregarValoresPersonalizados()
}

async function carregarValoresPersonalizados() {
  if (!personalizados.value.length || !props.registro.Id) { valoresPersonalizados.value = {}; return }
  valoresPersonalizados.value = await lerValores(props.entidade, Number(props.registro.Id)).catch(() => ({}))
  edicaoPersonalizados.value = { ...valoresPersonalizados.value }
}

function exibirPersonalizado(c: Personalizado): string {
  const v = valoresPersonalizados.value[String(c.Id)]
  if (c.Tipo === 'Booleano') return v === true ? 'Sim' : v === false ? 'Não' : '-'
  if (v === null || v === undefined || v === '' || (Array.isArray(v) && !v.length)) return '-'
  if (c.Tipo === 'MultiLista' && Array.isArray(v))
    return (c.Opcoes ?? []).filter((o) => (v as unknown[]).includes(o.Id)).map((o) => o.Rotulo).join(', ') || '-'
  if (c.Tipo === 'Referencia') return ehReferencia(v) ? v.nome : '-'
  if (c.Tipo === 'Anexo') return Array.isArray(v) ? (v as unknown[]).map((a) => (a as { nome: string }).nome).join(', ') : '-'
  if (c.Tipo === 'Consentimento') return ehConsentimento(v) && (v.aceito || v.revogado)
    ? resumirConsentimento(v, (iso) => new Date(iso).toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'short' })) : '-'
  if (c.Tipo === 'Assinatura') return ehAssinatura(v)
    ? `Assinado${v.usuarioNome ? ` por ${v.usuarioNome}` : ''} em ${new Date(v.assinadaEm).toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'short' })}` : '-'
  if (c.Tipo === 'Duracao') return typeof v === 'number' ? formatarDuracao(v) : '-'
  if (c.Tipo === 'DataRelativa') return formatarData(String(v))
  // Vários valores (texto, e-mail, telefone, número): separados por vírgula.
  if (Array.isArray(v)) return (v as unknown[]).map((x) => (c.Tipo === 'Numero' ? Number(x).toLocaleString(localeConta()) : String(x))).join(', ')
  switch (c.Tipo) {
    case 'Moeda': return formatarValorMoeda(Number(v), moedaAtual.value?.simbolo, moedaAtual.value?.codigo)
    case 'Percentagem': return `${Number(v).toLocaleString(localeConta(), { maximumFractionDigits: 4 })}%`
    case 'Numero': case 'Decimal': return Number(v).toLocaleString(localeConta(), { maximumFractionDigits: 6 })
    case 'Data': return formatarData(String(v))
    case 'DataHora': return new Date(String(v)).toLocaleString(localeConta(), { dateStyle: 'short', timeStyle: 'short' })
    case 'Lista': return c.Opcoes?.find((o) => o.Id === Number(v))?.Rotulo ?? '-'
    default: return String(v)
  }
}

/** Valor do campo no formato do input (data yyyy-MM-dd, data e hora yyyy-MM-ddTHH:mm). */
function entradaPersonalizado(c: Personalizado): ValorSimples {
  const v = edicaoPersonalizados.value[String(c.Id)]
  if (c.Tipo === 'DataHora' && typeof v === 'string') return v.slice(0, 16)
  if (c.Tipo === 'Data' && typeof v === 'string') return v.slice(0, 10)
  return v ?? null
}

const personalizadosAlterados = computed(() => {
  const dif: Record<string, ValorSimples> = {}
  for (const c of personalizados.value) {
    // Anexo e assinatura: já foram enviados/removidos pelo próprio campo. Data relativa: calculada pelo servidor.
    // Consentimento: só vai o aceite marcado agora (boolean); revogar é feito pelo próprio campo.
    if (bloqPers(c) || ocultoPers(c) || c.Tipo === 'Anexo' || c.Tipo === 'Assinatura' || c.Tipo === 'DataRelativa') continue
    const k = String(c.Id)
    const novo = edicaoPersonalizados.value[k] ?? null
    const antigo = valoresPersonalizados.value[k] ?? null
    if (c.Tipo === 'Consentimento') { if (typeof novo === 'boolean' && !(novo === false && !ehConsentimento(antigo))) dif[k] = novo; continue }
    if (!mesmoValor(novo, antigo)) dif[k] = novo === '' ? null : novo
  }
  return dif
})

/** Valor digitado; anexo já foi gravado pelo próprio campo, então vale também para a leitura. */
function atualizarPersonalizado(c: Personalizado, v: ValorSimples) {
  edicaoPersonalizados.value[String(c.Id)] = v
  // Anexo, assinatura e revogação de consentimento já foram gravados pelo próprio campo: a leitura acompanha.
  if (c.Tipo === 'Anexo' || c.Tipo === 'Assinatura' || (c.Tipo === 'Consentimento' && ehConsentimento(v))) valoresPersonalizados.value = { ...valoresPersonalizados.value, [String(c.Id)]: v }
}

function reiniciarValores() {
  const v: Record<string, any> = {}
  for (const c of todosCampos()) v[c.nome] = paraEntrada(c, props.registro[c.nome])
  valores.value = v
}

function nomeOpcao(def: CampoDef, v: unknown): string {
  return def.opcoes?.find((o) => o.id === Number(v))?.nome ?? '-'
}

/** Moeda do registro; em edição acompanha a moeda escolhida no formulário. */
const moedaAtual = computed(() => {
  const id = editando.value && 'MoedaId' in valores.value ? valores.value.MoedaId : props.registro.MoedaId
  return props.moedas?.find((m) => m.id === Number(id))
})

function exibir(def: CampoDef): string {
  const v = props.registro[def.nome]
  if (def.tipo === 'bool') return v ? 'Sim' : 'Não'
  if (v === null || v === undefined || v === '') return '-'
  if (def.tipo === 'data') return formatarData(String(v))
  if (def.tipo === 'moeda') {
    const m = props.moedas?.find((x) => x.id === Number(props.registro.MoedaId))
    return formatarValorMoeda(Number(v), m?.simbolo, m?.codigo)
  }
  if (def.tipo === 'numero') return Number(v).toLocaleString(localeConta())
  if (def.tipo === 'select') return nomeOpcao(def, v)
  return String(v)
}

// ---- leitura enxuta: sem os campos vazios e sem os que o cabeçalho já mostra ----
// Obrigatório vazio continua à vista: é o que falta preencher.
function escondidoNativo(c: CampoDef): boolean {
  if (editando.value) return false
  if (props.ocultarCampos?.includes(c.nome)) return true
  return !!props.ocultarVazios && !mostrarVazios.value && c.tipo !== 'bool' && !obrigNativo(c) && exibir(c) === '-'
}
function escondidoPers(p: Personalizado): boolean {
  if (editando.value || !props.ocultarVazios || mostrarVazios.value) return false
  return !obrigPers(p) && exibirPersonalizado(p) === '-'
}
/** Campo da seção que aparece agora (nativo ou personalizado). */
function campoAparece(c: CampoDef): boolean {
  if (c.campoId) { const p = persPorId(c.campoId); return !!p && !ocultoPers(p) && !escondidoPers(p) }
  return !ocultoNativo(c) && !escondidoNativo(c)
}
const qtdVazios = computed(() => {
  if (!props.ocultarVazios || editando.value) return 0
  let n = 0
  for (const s of secoes.value) for (const c of s.campos) {
    if (c.campoId) { const p = persPorId(c.campoId); if (p && !ocultoPers(p) && exibirPersonalizado(p) === '-') n++ }
    else if (!ocultoNativo(c) && !props.ocultarCampos?.includes(c.nome) && c.tipo !== 'bool' && exibir(c) === '-') n++
  }
  for (const p of personalizadosVisiveis.value) if (exibirPersonalizado(p) === '-') n++
  return n
})

const nadaVisivel = computed(() => !editando.value && !carregando.value && !!(props.ocultarVazios || props.ocultarCampos?.length)
  && !secoes.value.some((s) => s.campos.some(campoAparece)) && !personalizadosVisiveis.value.some((p) => !escondidoPers(p)))

function toggleSecao(id: number) {
  if (colapsadas.value.has(id)) colapsadas.value.delete(id)
  else colapsadas.value.add(id)
  colapsadas.value = new Set(colapsadas.value)
}

function iniciarEdicao() { reiniciarValores(); edicaoPersonalizados.value = { ...valoresPersonalizados.value }; editando.value = true }
function cancelar() { reiniciarValores(); edicaoPersonalizados.value = { ...valoresPersonalizados.value }; editando.value = false }

const alterados = computed(() => {
  const dif: Record<string, any> = {}
  for (const c of todosCampos()) {
    if (bloqNativo(c) || ocultoNativo(c)) continue
    const novo = valores.value[c.nome]
    const antigo = paraEntrada(c, props.registro[c.nome])
    if (novo === antigo) continue
    let envio: any = novo
    if (c.tipo === 'data') envio = novo ? `${novo}T00:00:00Z` : null
    else if (c.tipo === 'numero' || c.tipo === 'moeda' || c.tipo === 'select') envio = novo === '' || novo === null ? null : Number(novo)
    else if (c.tipo === 'texto' || c.tipo === 'area') envio = novo === '' ? null : novo
    dif[c.nome] = envio
  }
  return dif
})

async function salvar() {
  for (const c of todosCampos()) {
    if (obrigNativo(c) && !ocultoNativo(c) && !bloqNativo(c) && (valores.value[c.nome] === '' || valores.value[c.nome] === null)) {
      toast.error(`Preencha o campo "${c.rotulo}".`)
      return
    }
  }
  for (const c of personalizados.value) {
    const v = edicaoPersonalizados.value[String(c.Id)]
    if (obrigPers(c) && !bloqPers(c) && vazioPers(c, v)) {
      toast.error(`Preencha o campo "${rotuloPers(c)}".`)
      return
    }
  }
  for (const c of secoes.value.flatMap((s) => s.campos).filter((x) => x.campoId)) {
    const p = persPorId(c.campoId)
    if (!p || ocultoPers(p) || bloqPers(p) || !obrigNoForm(p, c)) continue
    const v = edicaoPersonalizados.value[String(p.Id)]
    if (vazioPers(p, v)) {
      toast.error(`Preencha o campo \"${c.rotulo || rotuloPers(p)}\".`)
      return
    }
  }
  const payload = alterados.value
  const extras = personalizadosAlterados.value
  if (!Object.keys(payload).length && !Object.keys(extras).length) { editando.value = false; return }
  salvando.value = true
  try {
    if (Object.keys(payload).length) await odataRequest('PATCH', `${props.endpoint}(${props.registro.Id})`, payload)
    if (Object.keys(extras).length) await salvarValores(props.entidade, Number(props.registro.Id), extras)
    // Recarrega também os campos calculados e as regras condicionais (o servidor reavalia ao salvar).
    await Promise.all([carregarValoresPersonalizados(), carregarEstados()])
    toast.success('Dados salvos.')
    editando.value = false
    emit('salvo')
  } catch (e) {
    toast.error(mensagemErro(e, 'Não foi possível salvar'))
  } finally {
    salvando.value = false
  }
}

watch([valores, edicaoPersonalizados], reavaliarEmEdicao, { deep: true })
watch(editando, (e) => { if (!e) { versaoEstado++; void carregarEstados() } })
watch(() => props.registro, () => {
  if (!editando.value && secoes.value.length) { reiniciarValores(); void carregarValoresPersonalizados(); void carregarEstados() }
})
watch(() => props.formularioId, () => { if (!editando.value) void carregarLayout() })
onMounted(() => { void carregarLayout(); void carregarPersonalizados(); void carregarEstados() })
</script>

<template>
  <DetalheEstado :carregando="carregando" :erro="erro" @tentar="carregarLayout">
    <div class="dd-barra" v-if="!somenteLeitura || qtdVazios">
      <button v-if="qtdVazios" type="button" class="dd-link" :aria-pressed="mostrarVazios" @click="mostrarVazios = !mostrarVazios">
        {{ mostrarVazios ? 'Esconder campos vazios' : `Mostrar campos vazios (${qtdVazios})` }}
      </button>
      <span class="dd-espaco"></span>
      <template v-if="somenteLeitura" />
      <template v-else-if="!editando">
        <button class="dd-btn" @click="iniciarEdicao"><i class="mdi mdi-pencil-outline"></i> Editar</button>
      </template>
      <template v-else>
        <button class="dd-btn" :disabled="salvando" @click="cancelar">Cancelar</button>
        <button class="dd-btn dd-primario" :disabled="salvando" @click="salvar">
          <i class="mdi mdi-check"></i> {{ salvando ? 'Salvando...' : 'Salvar' }}
        </button>
      </template>
    </div>

    <p v-if="nadaVisivel" class="dd-nada">
      {{ ocultarCampos?.length ? 'Os dados preenchidos já aparecem no cabeçalho.' : 'Nenhum dado preenchido.' }} Use <strong>Editar</strong> para completar.
    </p>
    <section v-for="(s, i) in secoes" v-show="editando || s.campos.some(campoAparece)" :key="`${s.id}-${i}`" class="dd-secao">
      <button
        v-if="s.id !== null"
        class="dd-secao-head"
        :aria-expanded="!colapsadas.has(s.id)"
        @click="toggleSecao(s.id)"
      >
        <i class="mdi" :class="colapsadas.has(s.id) ? 'mdi-chevron-right' : 'mdi-chevron-down'"></i> {{ s.nome }}
      </button>
      <h4 v-else-if="secoes.length > 1 || i === 0" class="dd-secao-titulo">{{ s.nome }}</h4>
      <div v-if="s.id === null || !colapsadas.has(s.id)" class="dd-grade" :style="{ '--dd-colunas': s.colunas }">
        <template v-for="c in s.campos.filter((x) => !ocultoNativo(x))" :key="c.nome">
        <div v-if="c.campoId" v-show="persPorId(c.campoId) && !ocultoPers(persPorId(c.campoId)!) && !escondidoPers(persPorId(c.campoId)!)" class="dd-campo" :style="estiloLargura(c, s.colunas)">
          <template v-if="persPorId(c.campoId)">
            <template v-if="editando && !bloqPers(persPorId(c.campoId)!)">
              <CampoDoFormulario
                :campo="{ Id: c.campoId, NomeCampoFixo: null, CampoId: c.campoId, Rotulo: c.rotulo || persPorId(c.campoId)!.Nome, Placeholder: null, Dica: s.dicas[c.nome] || persPorId(c.campoId)!.Descricao || null, Obrigatorio: obrigNoForm(persPorId(c.campoId)!, c), SomenteLeitura: false }"
                :def="persPorId(c.campoId)" :model-value="entradaPersonalizado(persPorId(c.campoId)!)" :entidade="entidade" :registro-id="Number(registro.Id) || null"
                @update:model-value="atualizarPersonalizado(persPorId(c.campoId)!, $event as ValorSimples)"
              />
            </template>
            <template v-else>
              <label>
                {{ rotuloPers(persPorId(c.campoId)!, c.rotulo) }}
                <span v-if="calculado(persPorId(c.campoId)!)" class="dd-calc" title="Calculado automaticamente pela fórmula do campo"><i class="mdi mdi-function-variant" aria-hidden="true"></i> calculado</span>
                <i v-else-if="editando && bloqPers(persPorId(c.campoId)!)" class="mdi mdi-lock-outline dd-cadeado" title="Bloqueado para edição" aria-label="bloqueado"></i>
              </label>
              <CampoAnexo v-if="persPorId(c.campoId)!.Tipo === 'Anexo'" leitura :def="persPorId(c.campoId)!" :rotulo="c.rotulo || persPorId(c.campoId)!.Nome"
                :model-value="valoresPersonalizados[String(c.campoId)]" :entidade="entidade" :registro-id="Number(registro.Id) || null" class="dd-valor" />
              <CampoRaro v-else-if="ehTipoRaro(persPorId(c.campoId)!.Tipo) && persPorId(c.campoId)!.Tipo !== 'Duracao' && persPorId(c.campoId)!.Tipo !== 'DataRelativa'" leitura :def="persPorId(c.campoId)!"
                :rotulo="rotuloPers(persPorId(c.campoId)!, c.rotulo)" :model-value="valoresPersonalizados[String(c.campoId)]" :entidade="entidade" :registro-id="Number(registro.Id) || null" class="dd-valor" />
              <div v-else class="dd-valor">{{ exibirPersonalizado(persPorId(c.campoId)!) }}</div>
            </template>
          </template>
        </div>
        <div v-else v-show="!escondidoNativo(c)" class="dd-campo" :class="{ largo: c.tipo === 'area' }" :style="estiloLargura(c, s.colunas)">
          <label :for="`dd-${c.nome}`" :class="{ obrig: obrigNativo(c) && editando }">{{ c.rotulo }}<i v-if="editando && bloqNativo(c) && !c.somenteLeitura" class="mdi mdi-lock-outline dd-cadeado" title="Bloqueado por uma regra do campo" aria-label="bloqueado"></i></label>
          <template v-if="editando && !bloqNativo(c)">
            <textarea v-if="c.tipo === 'area'" :id="`dd-${c.nome}`" v-model="valores[c.nome]" rows="3"></textarea>
            <select v-else-if="c.tipo === 'select'" :id="`dd-${c.nome}`" v-model="valores[c.nome]">
              <option value="">Sem valor</option>
              <option v-for="o in c.opcoes ?? []" :key="o.id" :value="o.id">{{ o.nome }}</option>
            </select>
            <label v-else-if="c.tipo === 'bool'" class="dd-check"><input :id="`dd-${c.nome}`" v-model="valores[c.nome]" type="checkbox" /> Sim</label>
            <CampoMoeda v-else-if="c.tipo === 'moeda'" :id="`dd-${c.nome}`" v-model="valores[c.nome]" :simbolo="moedaAtual?.simbolo || moedaAtual?.codigo" :aria-label="c.rotulo" />
            <input v-else-if="c.tipo === 'numero'" :id="`dd-${c.nome}`" v-model="valores[c.nome]" type="number" step="any" />
            <input v-else-if="c.tipo === 'data'" :id="`dd-${c.nome}`" v-model="valores[c.nome]" type="date" />
            <input v-else :id="`dd-${c.nome}`" v-model="valores[c.nome]" type="text" />
            <small v-if="s.dicas[c.nome]">{{ s.dicas[c.nome] }}</small>
          </template>
          <div v-else :id="`dd-${c.nome}`" class="dd-valor">{{ exibir(c) }}</div>
        </div>
        </template>
      </div>
    </section>

    <section v-if="personalizadosVisiveis.length" class="dd-secao">
      <h4 class="dd-secao-titulo">Campos personalizados</h4>
      <div class="dd-grade" style="--dd-colunas: 2">
        <div v-for="c in personalizadosVisiveis" v-show="!escondidoPers(c)" :key="c.Id" class="dd-campo" :class="{ largo: c.Tipo === 'TextoLongo' || c.Tipo === 'Html' }">
          <template v-if="editando && !bloqPers(c)">
            <CampoDoFormulario
              :campo="{ Id: c.Id, NomeCampoFixo: null, CampoId: c.Id, Rotulo: c.Nome, Placeholder: null, Dica: c.Descricao ?? null, Obrigatorio: obrigPers(c), SomenteLeitura: false }"
              :def="c" :model-value="entradaPersonalizado(c)" :entidade="entidade" :registro-id="Number(registro.Id) || null"
              @update:model-value="atualizarPersonalizado(c, $event as ValorSimples)"
            />
          </template>
          <template v-else>
            <label>
              {{ rotuloPers(c) }}
              <span v-if="calculado(c)" class="dd-calc" title="Calculado automaticamente pela fórmula do campo"><i class="mdi mdi-function-variant" aria-hidden="true"></i> calculado</span>
              <i v-else-if="editando && bloqPers(c)" class="mdi mdi-lock-outline dd-cadeado" title="Bloqueado para edição" aria-label="bloqueado"></i>
            </label>
            <CampoAnexo v-if="c.Tipo === 'Anexo'" leitura :def="c" :rotulo="c.Nome" :model-value="valoresPersonalizados[String(c.Id)]"
              :entidade="entidade" :registro-id="Number(registro.Id) || null" class="dd-valor" />
            <CampoRaro v-else-if="ehTipoRaro(c.Tipo) && c.Tipo !== 'Duracao' && c.Tipo !== 'DataRelativa'" leitura :def="c" :rotulo="rotuloPers(c)" :model-value="valoresPersonalizados[String(c.Id)]"
              :entidade="entidade" :registro-id="Number(registro.Id) || null" class="dd-valor" />
            <div v-else class="dd-valor">{{ exibirPersonalizado(c) }}</div>
          </template>
        </div>
      </div>
    </section>
  </DetalheEstado>
</template>

<style scoped>
.dd-barra { display: flex; justify-content: flex-end; align-items: center; gap: 8px; margin-bottom: 14px; }
.dd-espaco { flex: 1; }
.dd-nada { margin: 0 0 12px; font-size: 13px; color: var(--text-muted); }
.dd-link { padding: 0; border: 0; background: none; color: var(--accent); font-size: 13px; cursor: pointer; font-family: inherit; }
.dd-link:hover { text-decoration: underline; }
.dd-btn { display: inline-flex; align-items: center; gap: 6px; padding: 7px 14px; border: 1px solid var(--border); border-radius: 8px; background: var(--bg-surface); color: var(--text-secondary); font-size: 13px; cursor: pointer; }
.dd-btn:hover:not(:disabled) { background: var(--bg-elevated); color: var(--text-primary); }
.dd-btn:disabled { opacity: .5; cursor: not-allowed; }
.dd-primario { background: var(--accent); border-color: var(--accent); color: #000; font-weight: 600; }
.dd-primario:hover:not(:disabled) { background: var(--accent-hover); color: #000; }
.dd-secao { margin-bottom: 18px; }
.dd-secao-titulo { margin: 0 0 10px; font-size: 12px; text-transform: uppercase; letter-spacing: .5px; color: var(--text-muted); }
.dd-secao-head { display: flex; align-items: center; gap: 6px; width: 100%; padding: 10px 12px; margin-bottom: 10px; border: 1px solid var(--border); border-radius: 8px; background: var(--bg-secondary); color: var(--text-primary); font-size: 13px; font-weight: 600; cursor: pointer; text-align: left; }
.dd-grade { display: grid; grid-template-columns: repeat(var(--dd-colunas, 2), minmax(0, 1fr)); gap: 14px 18px; }
.dd-campo { display: flex; flex-direction: column; gap: 5px; min-width: 0; grid-column: span var(--dd-span, 1); }
.dd-campo.largo { grid-column: 1 / -1; }
/* No celular a grade tem sempre uma coluna. */
@media (max-width: 640px) {
  .dd-grade { grid-template-columns: minmax(0, 1fr); }
  .dd-campo { grid-column: auto; }
}
.dd-campo > label { font-size: 11px; font-weight: 600; text-transform: uppercase; letter-spacing: .4px; color: var(--text-muted); }
.dd-campo > label.obrig::after { content: ' *'; color: var(--danger); }
.dd-valor { font-size: 14px; color: var(--text-primary); min-height: 20px; overflow-wrap: anywhere; white-space: pre-wrap; }
.dd-campo input[type='text'], .dd-campo input[type='number'], .dd-campo input[type='date'], .dd-campo select, .dd-campo textarea { width: 100%; box-sizing: border-box; padding: 9px 11px; border: 1px solid var(--border); border-radius: 8px; background: var(--bg-surface); color: var(--text-primary); font-size: 14px; font-family: inherit; outline: none; }
.dd-campo input:focus, .dd-campo select:focus, .dd-campo textarea:focus { border-color: var(--accent); }
.dd-check { display: flex; align-items: center; gap: 8px; font-size: 14px; color: var(--text-primary); text-transform: none; letter-spacing: 0; }
.dd-campo small { font-size: 11px; color: var(--text-muted); }
.dd-cadeado { margin-left: 6px; font-size: 12px; color: var(--text-muted); }
.dd-calc { margin-left: 6px; padding: 1px 6px; border-radius: 999px; background: var(--accent-soft); color: var(--accent); font-size: 10px; font-weight: 600; text-transform: none; letter-spacing: 0; }
</style>
