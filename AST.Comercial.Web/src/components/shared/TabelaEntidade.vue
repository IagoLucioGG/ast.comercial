<script setup lang="ts">
import { localeConta } from '@/composables/formatosRegionais'
import { ref, onMounted, onBeforeUnmount, computed, watch } from 'vue'
import { odataGet, type ODataParams } from '@/services/api'
import TabsFiltro from '@/components/shared/TabsFiltro.vue'
import FormModal from '@/components/shared/FormModal.vue'
import ModalColunas from '@/components/shared/ModalColunas.vue'
import ModalFiltro from '@/components/shared/ModalFiltro.vue'
import UiBadge from '@/components/ui/UiBadge.vue'
import { useToast } from '@/composables/useToast'
import { usePermissoes } from '@/composables/usePermissoes'
import { exportarCsv } from '@/components/shared/exportacao/exportarCsv'
import { carregarMoedas, simboloDaMoeda } from '@/components/shared/exportacao/moedas'
import type { MoedaCsv } from '@/components/shared/exportacao/csv'

export interface ColunaConfig {
  campo: string
  label: string
  tipo?: 'texto' | 'data' | 'badge' | 'status' | 'moeda' | 'avatar' | 'booleano' | 'enum'
  largura?: string
  /** Só para `enum`: rótulo e tom (UiBadge) por valor cru. Valor sem mapa vira texto legível automaticamente. */
  mapa?: Record<string, { rotulo: string; tom?: 'neutro' | 'sucesso' | 'perigo' | 'aviso' | 'info' | 'destaque' }>
  /** Texto da célula calculado a partir do registro (ex.: código PRO-252-1); vazio vira '-'. */
  formatar?: (registro: Record<string, any>) => string | null | undefined
  /** Campos a mais para buscar quando a coluna está visível (os que o formatar usa). */
  camposExtras?: string[]
  /** Coluna calculada fora do OData (preenchida por `complementar`): não entra no $select nem ordena. */
  virtual?: boolean
  /** Disponível em Colunas, mas fora das colunas padrão. */
  oculta?: boolean
}

export interface CampoEstaticoConfig {
  nome: string
  tipo: string
}

const emit = defineEmits<{ novo: []; editar: [id: number] }>()

const props = withDefaults(defineProps<{
  entidade: string
  endpoint: string
  titulo: string
  colunas: ColunaConfig[]
  ordenacaoPadrao?: string
  camposBusca?: string[]
  placeholderBusca?: string
  camposEstaticos?: CampoEstaticoConfig[]
  filtroBase?: string
  semFormInterno?: boolean
  /** Campo do registro com o Id da moeda (ex.: 'MoedaId'), usado pelas colunas `moeda`. Sem ele, usa a moeda padrão. */
  campoMoeda?: string
  /** Título da tela (h1), ex.: "Clientes". */
  tituloPagina?: string
  /** Estado vazio sem busca nem filtro: texto e o botão de criar (ex.: "Cadastrar o primeiro cliente"). */
  textoVazio?: string
  acaoVazio?: string
  /** Rota da importação de planilha, mostrada no estado vazio para o administrador. */
  rotaImportar?: string
  /** Completa os registros da página com dados de fora do OData (colunas `virtual`). Erro aqui não derruba a lista. */
  complementar?: (itens: Record<string, any>[]) => Promise<void>
  /** Mude quando as colunas padrão mudarem: quem tinha colunas salvas passa a ver as novas. */
  versaoColunas?: number
  /** Parâmetros extras da consulta (chave=valor, já codificados), ex.: filtros por campos de produto. A lista recarrega quando muda. */
  consultaExtra?: string[]
  /** Ids de registros em destaque (ex.: negócios com atualização não lida): ponto ao lado do título. */
  destaqueIds?: number[]
}>(), {
  ordenacaoPadrao: 'Nome asc',
  placeholderBusca: 'Buscar...',
  semFormInterno: false,
  textoVazio: 'Nenhum registro ainda.',
})

const itens = ref<any[]>([])
const total = ref(0)
const carregando = ref(false)
const pagina = ref(1)
const porPagina = ref(20)
const busca = ref('')
const ordenacaoColuna = ref('')
const ordenacaoDirecao = ref<'asc' | 'desc'>('asc')
const filtroAba = ref<string | null>(null)
const ordenacaoAba = ref<string | null>(null)
const formAberto = ref(false)
const formId = ref<number | null>(null)

// Seleção de colunas visíveis
const mostrarSeletorColunas = ref(false)
const mostrarModalColunas = ref(false)
const mostrarFiltroDropdown = ref(false)
const colunasVisiveis = ref<string[]>([])
const STORAGE_KEY = computed(() => `colunas_${props.entidade}${props.versaoColunas ? `_v${props.versaoColunas}` : ''}`)
// O botão Novo só aparece para quem pode criar nesta entidade (o servidor também barra com 403).
const { pode, podeGeral, administrador } = usePermissoes()
const podeCriar = computed(() => pode(props.entidade, 'criar'))
const colunasPadrao = () => props.colunas.filter((c) => !c.oculta).map((c) => c.campo)

function inicializarColunas() {
  const salvas = localStorage.getItem(STORAGE_KEY.value)
  if (salvas) {
    try {
      const parsed = JSON.parse(salvas)
      colunasVisiveis.value = parsed.filter((c: string) => props.colunas.some(col => col.campo === c))
      if (colunasVisiveis.value.length === 0) colunasVisiveis.value = colunasPadrao()
    } catch { colunasVisiveis.value = colunasPadrao() }
  } else {
    colunasVisiveis.value = colunasPadrao()
  }
}

// ---- celular: cartões no lugar da tabela, Novo flutuante e filtros salvos recolhidos
const consultaCelular = typeof window !== 'undefined' && window.matchMedia ? window.matchMedia('(max-width: 640px)') : null
const celular = ref(consultaCelular?.matches ?? false)
const aoMudarTela = (e: MediaQueryListEvent) => { celular.value = e.matches }
consultaCelular?.addEventListener('change', aoMudarTela)
onBeforeUnmount(() => consultaCelular?.removeEventListener('change', aoMudarTela))
const filtrosAbertos = ref(false)
/** Cartão: a primeira coluna é o título; as três seguintes, as linhas do cartão. */
const colunaTitulo = computed(() => colunasAtivas.value[0])
const colunasCartao = computed(() => colunasAtivas.value.slice(1, 4))

// ---- estado vazio
const tabsRef = ref<InstanceType<typeof TabsFiltro> | null>(null)
const filtrado = computed(() => !!busca.value.trim() || !!filtroAba.value)
function limparFiltros() {
  busca.value = ''
  if (tabsRef.value) tabsRef.value.verTodos()
  else { filtroAba.value = null; pesquisar() }
}

function salvarColunas() {
  localStorage.setItem(STORAGE_KEY.value, JSON.stringify(colunasVisiveis.value))
}

function toggleColuna(campo: string) {
  const idx = colunasVisiveis.value.indexOf(campo)
  if (idx >= 0) {
    if (colunasVisiveis.value.length > 1) colunasVisiveis.value.splice(idx, 1)
  } else {
    colunasVisiveis.value.push(campo)
  }
  salvarColunas()
}

const colunasAtivas = computed(() => {
  const resultado: ColunaConfig[] = []
  for (const campo of colunasVisiveis.value) {
    const existente = props.colunas.find(c => c.campo === campo)
    if (existente) {
      resultado.push(existente)
    } else {
      // Coluna de expansão adicionada dinamicamente
      const label = campo.includes('/') ? campo.split('/').pop()! : campo
      resultado.push({ campo, label })
    }
  }
  return resultado
})

const selectFields = computed(() => {
  const camposDiretos = new Set(['Id'])
  // Navegação → campos dela usados nas colunas: $expand=Nav($select=Campo) traz só o necessário
  // (ex.: o nome do responsável, sem o resto do cadastro do usuário).
  const navegacoes = new Map<string, Set<string> | null>()
  const expands = {
    add(campo: string, caminho: string) {
      const partes = caminho.split('/')
      const atual = navegacoes.get(campo)
      if (partes.length !== 2 || atual === null) { navegacoes.set(campo, null); return }
      navegacoes.set(campo, (atual ?? new Set<string>()).add(partes[1]!))
    },
  }
  
  for (const col of props.colunas.filter((c) => colunasVisiveis.value.includes(c.campo))) for (const extra of col.camposExtras ?? []) camposDiretos.add(extra)
  for (const campo of colunasVisiveis.value) {
    if (props.colunas.find((c) => c.campo === campo)?.virtual) continue
    if (campo.includes('/')) {
      expands.add(campo.split('/')[0] ?? campo, campo)
    } else {
      camposDiretos.add(campo)
    }
  }
  if (props.colunas.some(c => c.tipo === 'status')) camposDiretos.add('Ativo')
  if (props.campoMoeda && props.colunas.some(c => c.tipo === 'moeda')) camposDiretos.add(props.campoMoeda)
  
  const expand = Array.from(navegacoes.entries())
    .map(([nav, campos]) => (campos ? `${nav}($select=${Array.from(campos).join(',')})` : nav)).join(',')
  return { select: Array.from(camposDiretos).join(','), expand }
})

/** Filtro atual (base + aba + busca), usado pela grade e pela exportação. */
function montarFiltro(): string {
  const filtros: string[] = []
  if (props.filtroBase) filtros.push(props.filtroBase)
  if (filtroAba.value) filtros.push(filtroAba.value)
  if (busca.value && props.camposBusca?.length) {
    const buscaFiltros = props.camposBusca.map(c => `contains(${c},'${busca.value}')`)
    filtros.push(`(${buscaFiltros.join(' or ')})`)
  }
  return filtros.join(' and ')
}

function ordenacaoAtual(): string {
  return ordenacaoColuna.value ? `${ordenacaoColuna.value} ${ordenacaoDirecao.value}` : (ordenacaoAba.value ?? props.ordenacaoPadrao)
}

async function carregar() {
  carregando.value = true
  try {
    const { select, expand } = selectFields.value
    const params: ODataParams = {
      top: porPagina.value,
      skip: (pagina.value - 1) * porPagina.value,
      orderby: ordenacaoColuna.value ? `${ordenacaoColuna.value} ${ordenacaoDirecao.value}` : (ordenacaoAba.value ?? props.ordenacaoPadrao),
      count: true,
      select,
    }
    if (expand) params.expand = expand
    const filtro = montarFiltro()
    if (filtro) params.filter = filtro
    if (props.consultaExtra?.length) params.extras = props.consultaExtra
    const res = await odataGet<any>(props.endpoint, params)
    const lista = res.value ?? []
    if (props.complementar && lista.length) {
      try { await props.complementar(lista) } catch { /* colunas calculadas ficam com '-' */ }
    }
    itens.value = lista
    total.value = res['@odata.count'] ?? 0
  } finally { carregando.value = false }
}

const abaAtivaId = ref<number | null>(null)

function onFiltro(f: string | null, o: string | null, pp: number, colunas: string | null, abaId: number | null) {
  filtroAba.value = f; ordenacaoAba.value = o; porPagina.value = pp; abaAtivaId.value = abaId; pagina.value = 1
  if (colunas) {
    colunasVisiveis.value = colunas.split(',').map(c => c.trim()).filter(c => c)
  } else {
    // Sem colunas na aba: as que o usuário escolheu (ou as padrão).
    inicializarColunas()
  }
  carregar()
}
function pg(p: number) { pagina.value = p; carregar() }
const tp = () => Math.ceil(total.value / porPagina.value)
function pesquisar() { pagina.value = 1; carregar() }
// Filtro fixo da tela (ex.: funil escolhido) mudou: recarrega pela primeira página.
watch(() => props.filtroBase, pesquisar)

function ordenarPor(campo: string) {
  if (campo.includes('/') || props.colunas.find((c) => c.campo === campo)?.virtual) return
  if (ordenacaoColuna.value === campo) {
    ordenacaoDirecao.value = ordenacaoDirecao.value === 'asc' ? 'desc' : 'asc'
  } else {
    ordenacaoColuna.value = campo
    ordenacaoDirecao.value = 'asc'
  }
  pagina.value = 1
  carregar()
}
function abrirNovo() { if (props.semFormInterno) { emit('novo') } else { formId.value = null; formAberto.value = true } }
function abrirEditar(id: number) { if (props.semFormInterno) { emit('editar', id) } else { formId.value = id; formAberto.value = true } }
function onSalvo() { formAberto.value = false; carregar() }

defineExpose({ carregar })

function onSalvarColunas(novasColunas: string[]) {
  colunasVisiveis.value = novasColunas
  salvarColunas()
  mostrarModalColunas.value = false
  // Salvar na aba ativa se houver
  if (abaAtivaId.value) {
    // Aba travada por outro dono recusa (403): as colunas ficam só para este usuário (salvas acima).
    import('@/services/api')
      .then(({ odataPatch }) => odataPatch('Visualizacoes', abaAtivaId.value!, { Colunas: novasColunas.join(',') }))
      .catch(() => {})
  }
  carregar()
}

function onAplicarFiltro(filtro: string | null) {
  filtroAba.value = filtro
  pagina.value = 1
  carregar()
}

/** Primeira letra do nome, ignorando prefixos entre colchetes como "[Demo]". */
function inicialDe(nome: unknown): string {
  const limpo = String(nome ?? '').replace(/^(\s*\[[^\]]*\]\s*)+/, '').trim()
  const letra = limpo.match(/[\p{L}\p{N}]/u)?.[0]
  return (letra ?? '?').toUpperCase()
}

function formatarValor(item: any, col: ColunaConfig): string {
  if (col.formatar) return col.formatar(item) || '-'
  let val: any
  if (col.campo.includes('/')) {
    const partes = col.campo.split('/')
    val = item
    for (const p of partes) {
      val = val?.[p]
      if (val === undefined || val === null) break
    }
  } else {
    val = item[col.campo]
  }
  if (val === null || val === undefined) return '-'
  switch (col.tipo) {
    case 'data': return new Date(val).toLocaleDateString(localeConta())
    case 'moeda': return `${simboloDaMoeda(moedas.value, props.campoMoeda ? item[props.campoMoeda] : null)} ${Number(val).toLocaleString(localeConta(), { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`
    case 'enum': return rotuloEnum(val, col)
    case 'status': return val ? 'Ativo' : 'Inativo'
    case 'booleano': return val ? 'Sim' : 'Não'
    default: return String(val)
  }
}

const moedas = ref<MoedaCsv[]>([])

function humanizar(v: string): string {
  const s = v.replace(/([a-z0-9])([A-Z])/g, '$1 $2').replace(/_/g, ' ').trim()
  return s ? s.charAt(0).toUpperCase() + s.slice(1).toLowerCase() : s
}
function rotuloEnum(val: unknown, col: ColunaConfig): string {
  const chave = String(val)
  return col.mapa?.[chave]?.rotulo ?? humanizar(chave)
}
function tomEnum(val: unknown, col: ColunaConfig) {
  return col.mapa?.[String(val)]?.tom ?? 'neutro'
}

// ---- exportação CSV
const toast = useToast()
const exportando = ref(false)
async function exportar() {
  if (exportando.value) return
  exportando.value = true
  try {
    const { select, expand } = selectFields.value
    const r = await exportarCsv({
      entidade: props.entidade,
      endpoint: props.endpoint,
      colunas: colunasAtivas.value.filter(c => !c.virtual).map(c => ({
        campo: c.campo, label: c.label, tipo: c.tipo,
        rotulos: c.mapa ? Object.fromEntries(Object.entries(c.mapa).map(([k, v]) => [k, v.rotulo])) : undefined,
      })),
      filtro: montarFiltro(),
      orderby: ordenacaoAtual(),
      select,
      expand,
      campoMoeda: props.campoMoeda,
    })
    if (r.truncado) toast.warning(`Exportados apenas os primeiros ${r.total.toLocaleString(localeConta())} registros (limite). Refine o filtro para exportar o restante.`)
    else toast.success(`Exportados ${r.total.toLocaleString(localeConta())} registro(s) em ${r.arquivo}.`)
  } catch (e) {
    toast.error(e instanceof Error && e.message ? `Não foi possível exportar: ${e.message}` : 'Não foi possível exportar.')
  } finally { exportando.value = false }
}

watch(() => props.colunas, inicializarColunas, { immediate: true })
watch(() => (props.consultaExtra ?? []).join('&'), () => pesquisar())
onMounted(() => {
  carregar()
  if (props.colunas.some(c => c.tipo === 'moeda')) carregarMoedas().then(m => { moedas.value = m })
})
</script>

<template>
  <div class="te-container" @click="mostrarSeletorColunas = false">
    <div class="te-header">
      <h1 v-if="tituloPagina" class="te-titulo">{{ tituloPagina }}</h1>
      <div class="search-inline">
        <i class="mdi mdi-magnify"></i>
        <input v-model="busca" :placeholder="placeholderBusca" @keyup.enter="pesquisar" />
      </div>
      <div class="te-header-right">
        <div class="te-filtro-wrap">
          <button class="btn-icon" title="Filtros" @click.stop="mostrarFiltroDropdown = !mostrarFiltroDropdown"><i class="mdi mdi-filter-variant"></i></button>
          <ModalFiltro :aberto="mostrarFiltroDropdown" :entidade="entidade" :filtros-salvos="[]" @fechar="mostrarFiltroDropdown = false" @aplicar="onAplicarFiltro" />
        </div>
        <button v-if="!celular && podeGeral('configurarGrades')" class="btn-colunas" @click="mostrarModalColunas = true"><i class="mdi mdi-view-column-outline" aria-hidden="true"></i> Colunas</button>
        <button v-if="podeGeral('exportar')" class="btn-colunas" :disabled="exportando" aria-label="Exportar CSV" title="Exportar CSV com o filtro e as colunas atuais" @click="exportar"><i class="mdi" :class="exportando ? 'mdi-loading mdi-spin' : 'mdi-download'" aria-hidden="true"></i><span class="te-rotulo-botao"> {{ exportando ? 'Exportando...' : 'Exportar' }}</span></button>
        <span class="total">{{ total }} {{ total === 1 ? 'registro' : 'registros' }}</span>
        <!-- No celular o mesmo botão fica flutuando no canto (sempre à vista). -->
        <button v-if="podeCriar" class="btn-novo" @click="abrirNovo"><i class="mdi mdi-plus" aria-hidden="true"></i> Novo</button>
      </div>
    </div>

    <div class="te-body">
      <button v-if="celular" type="button" class="te-filtros-toggle" :aria-expanded="filtrosAbertos" @click="filtrosAbertos = !filtrosAbertos">
        <i class="mdi mdi-filter-variant" aria-hidden="true"></i> Filtros salvos <i class="mdi" :class="filtrosAbertos ? 'mdi-chevron-up' : 'mdi-chevron-down'" aria-hidden="true"></i>
      </button>
      <!-- Fica montado mesmo recolhido: o TabsFiltro dispara o primeiro filtro ao montar. -->
      <aside v-show="!celular || filtrosAbertos" class="te-sidebar">
        <p class="te-sidebar-tit">Filtros salvos</p>
        <TabsFiltro ref="tabsRef" :entidade="entidade" :campos-estaticos="camposEstaticos" vertical @filtro-alterado="onFiltro" />
      </aside>
      <div class="te-main">
        <!-- Estado vazio (tabela e cartões): com filtro, oferece limpar; sem, o primeiro cadastro e a importação. -->
        <div v-if="!carregando && !itens.length" class="te-vazio" role="status">
          <template v-if="filtrado">
            <i class="mdi mdi-filter-remove-outline" aria-hidden="true"></i>
            <p>Nenhum resultado com a busca ou o filtro atual.</p>
            <button type="button" class="btn-colunas" @click="limparFiltros">Limpar filtros</button>
          </template>
          <template v-else>
            <i class="mdi mdi-tray-plus" aria-hidden="true"></i>
            <p>{{ textoVazio }}</p>
            <div class="te-vazio-acoes">
              <button v-if="podeCriar && acaoVazio" type="button" class="btn-primeiro" @click="abrirNovo">{{ acaoVazio }}</button>
              <router-link v-if="rotaImportar && administrador" :to="rotaImportar" class="btn-colunas">
                <i class="mdi mdi-file-upload-outline" aria-hidden="true"></i> Importar planilha
              </router-link>
            </div>
          </template>
        </div>
        <ul v-else-if="celular" class="te-cartoes" :aria-label="tituloPagina ?? titulo">
          <li v-if="carregando && !itens.length" class="te-cartao-msg">Carregando...</li>
          <li v-for="item in itens" :key="item.Id">
            <button type="button" class="te-cartao" @click="abrirEditar(item.Id)">
              <span v-if="destaqueIds?.includes(item.Id)" class="te-novo" title="Atualização não lida" role="img" aria-label="Atualização não lida"></span>
              <strong v-if="colunaTitulo">{{ colunaTitulo.tipo === 'avatar' ? (item[colunaTitulo.campo] ?? '-') : formatarValor(item, colunaTitulo) }}</strong>
              <span v-for="col in colunasCartao" :key="col.campo" class="te-cartao-linha">
                <small>{{ col.label }}</small>
                <template v-if="col.tipo === 'status'">{{ item[col.campo] ? 'Ativo' : 'Inativo' }}</template>
                <template v-else-if="col.tipo === 'avatar'">{{ item[col.campo] ?? '-' }}</template>
                <template v-else>{{ formatarValor(item, col) }}</template>
              </span>
            </button>
          </li>
        </ul>
        <div v-else class="te-table-wrap">
          <table>
            <thead>
              <tr>
                <th v-for="col in colunasAtivas" :key="col.campo" :style="col.largura ? { width: col.largura } : {}" @click="ordenarPor(col.campo)">
                  {{ col.label }}<i v-if="ordenacaoColuna === col.campo" class="mdi" :class="ordenacaoDirecao === 'asc' ? 'mdi-arrow-up' : 'mdi-arrow-down'"></i>
                </th>
              </tr>
            </thead>
            <tbody>
              <tr v-if="carregando && !itens.length"><td :colspan="colunasAtivas.length" class="msg">Carregando...</td></tr>
              <tr v-for="item in itens" :key="item.Id" class="row-click" :class="{ 'row-novo': destaqueIds?.includes(item.Id) }" @click="abrirEditar(item.Id)">
                <td v-for="col in colunasAtivas" :key="col.campo">
                  <div v-if="col.tipo === 'avatar'" class="cell-avatar">
                    <span v-if="destaqueIds?.includes(item.Id)" class="te-novo" title="Atualização não lida" role="img" aria-label="Atualização não lida"></span>
                    <div class="avatar-mini">{{ inicialDe(item[col.campo]) }}</div>
                    <span>{{ item[col.campo] ?? '-' }}</span>
                  </div>
                  <span v-else-if="col.tipo === 'status'"><span class="dot" :class="{ on: item[col.campo] }"></span>{{ item[col.campo] ? 'Ativo' : 'Inativo' }}</span>
                  <UiBadge v-else-if="col.tipo === 'enum' && item[col.campo] != null" :tom="tomEnum(item[col.campo], col)">{{ rotuloEnum(item[col.campo], col) }}</UiBadge>
                  <span v-else-if="col.tipo === 'badge'" class="badge">{{ item[col.campo] ?? '-' }}</span>
                  <span v-else>{{ formatarValor(item, col) }}</span>
                </td>
              </tr>
            </tbody>
          </table>
        </div>
        <div v-if="tp() > 1" class="paginacao">
          <span class="pag-info">Mostrando {{ (pagina-1)*porPagina + 1 }} - {{ Math.min(pagina*porPagina, total) }} de {{ total }}</span>
          <button :disabled="pagina <= 1" @click="pg(pagina - 1)"><i class="mdi mdi-chevron-left"></i></button>
          <span>{{ pagina }} / {{ tp() }}</span>
          <button :disabled="pagina >= tp()" @click="pg(pagina + 1)"><i class="mdi mdi-chevron-right"></i></button>
        </div>
      </div>
    </div>

    <FormModal v-if="formAberto" :entidade="entidade" :endpoint="endpoint" :id="formId" :titulo="titulo" @fechar="formAberto = false" @salvo="onSalvo" />
    <ModalColunas v-if="mostrarModalColunas" :colunas="colunas" :colunas-visiveis="colunasVisiveis" :entidade="entidade" @fechar="mostrarModalColunas = false" @salvar="onSalvarColunas" />
  </div>
</template>

<style scoped>
.te-container{display:flex;flex-direction:column;height:100%;overflow:hidden}
.te-header{display:flex;align-items:center;gap:16px;flex-shrink:0;padding:12px 20px;background:var(--bg-primary);border-bottom:1px solid var(--border)}
.search-inline{display:flex;align-items:center;gap:8px;background:var(--bg-surface);border:1px solid var(--border);border-radius:8px;padding:8px 14px;width:280px;transition:border-color .15s}
.search-inline:focus-within{border-color:var(--accent)}
.search-inline .mdi{color:var(--text-muted);font-size:16px}
.search-inline input{border:none;background:transparent;color:var(--text-primary);font-size:13px;outline:none;width:100%}
.search-inline input::placeholder{color:var(--text-muted)}
.te-header-right{display:flex;align-items:center;gap:12px;margin-left:auto}
.btn-icon{display:flex;align-items:center;justify-content:center;width:34px;height:34px;border:1px solid var(--border);border-radius:8px;background:var(--bg-surface);color:var(--text-secondary);font-size:16px;cursor:pointer;transition:all .15s}
.btn-icon:hover{background:var(--bg-elevated);color:var(--accent);border-color:var(--accent)}
.te-filtro-wrap{position:relative}
.btn-colunas{display:flex;align-items:center;gap:6px;padding:7px 14px;border:1px solid var(--border);border-radius:8px;background:var(--bg-surface);color:var(--text-secondary);font-size:12px;cursor:pointer;transition:all .15s}
.btn-colunas:hover{background:var(--bg-elevated);color:var(--text-primary);border-color:var(--text-muted)}
.btn-novo{display:flex;align-items:center;gap:5px;padding:8px 16px;border:none;border-radius:8px;background:var(--accent);color:#000;font-size:12px;font-weight:600;cursor:pointer;transition:background .15s}
.btn-novo:hover{background:var(--accent-hover)}
.total{color:var(--text-muted);font-size:12px;white-space:nowrap}
.te-body{display:flex;flex:1;overflow:hidden}
.te-sidebar{width:200px;border-right:1px solid var(--border);background:var(--bg-secondary);padding:16px;overflow:visible;flex-shrink:0;display:flex;flex-direction:column}
.te-sidebar :deep(.tabs-filtro){margin-bottom:0}
.te-main{flex:1;display:flex;flex-direction:column;overflow:hidden}
.te-table-wrap{flex:1;overflow:auto;background:var(--bg-surface);border-left:1px solid var(--border)}
table{width:100%;border-collapse:collapse;font-size:13px}
thead{position:sticky;top:0;z-index:1}
th{background:var(--bg-secondary);color:var(--text-muted);font-weight:600;text-transform:uppercase;font-size:10px;letter-spacing:.6px;padding:12px 16px;text-align:left;border-bottom:1px solid var(--border);cursor:pointer;user-select:none;white-space:nowrap}
th:hover{color:var(--text-primary)}
th .mdi{font-size:12px;color:var(--accent);margin-left:4px}
td{padding:11px 16px;border-bottom:1px solid var(--border);color:var(--text-secondary)}
tr:hover td{background:var(--bg-elevated)}
.msg{text-align:center;padding:60px 20px;color:var(--text-muted);font-size:14px}
.te-novo{flex-shrink:0;width:8px;height:8px;border-radius:50%;background:var(--accent)}
.row-novo td{font-weight:600}
.cell-avatar{display:flex;align-items:center;gap:10px;color:var(--text-primary);font-weight:500}
.avatar-mini{width:30px;height:30px;border-radius:50%;background:var(--accent);color:#000;display:flex;align-items:center;justify-content:center;font-size:12px;font-weight:700;flex-shrink:0}
.badge{background:var(--bg-elevated);border:1px solid var(--border);padding:3px 10px;border-radius:4px;font-size:11px;color:var(--text-secondary)}
.dot{display:inline-block;width:8px;height:8px;border-radius:50%;background:#ef4444;margin-right:6px}.dot.on{background:#22c55e}
.row-click{cursor:pointer;transition:background .1s}
.paginacao{display:flex;align-items:center;justify-content:center;gap:12px;padding:12px 16px;flex-shrink:0;border-top:1px solid var(--border);background:var(--bg-primary)}
.paginacao button{width:32px;height:32px;border-radius:6px;border:1px solid var(--border);background:var(--bg-surface);color:var(--text-secondary);cursor:pointer;display:flex;align-items:center;justify-content:center;transition:all .15s}
.paginacao button:hover:not(:disabled){background:var(--bg-elevated);border-color:var(--text-muted)}
.paginacao button:disabled{opacity:.3;cursor:not-allowed}
.paginacao span{color:var(--text-muted);font-size:12px}
.pag-info{font-size:11px;color:var(--text-muted);margin-right:auto}

.te-titulo{margin:0;font-size:18px;font-weight:650;color:var(--text-primary);white-space:nowrap}
.te-sidebar-tit{margin:0 0 8px;font-size:10.5px;font-weight:700;letter-spacing:.08em;text-transform:uppercase;color:var(--text-muted)}
.te-vazio{flex:1;display:flex;flex-direction:column;align-items:center;justify-content:center;gap:10px;padding:48px 20px;text-align:center;color:var(--text-secondary);background:var(--bg-surface);border-left:1px solid var(--border)}
.te-vazio>.mdi{font-size:34px;color:var(--text-muted)}
.te-vazio p{margin:0;font-size:14px}
.te-vazio-acoes{display:flex;gap:10px;flex-wrap:wrap;justify-content:center}
.te-vazio .btn-colunas{text-decoration:none}
.btn-primeiro{display:inline-flex;align-items:center;gap:6px;padding:8px 16px;border:none;border-radius:8px;background:var(--accent);color:#000;font-size:13px;font-weight:600;cursor:pointer}
.btn-primeiro:hover{background:var(--accent-hover)}
.te-filtros-toggle{display:flex;align-items:center;gap:6px;width:100%;padding:10px 14px;border:0;border-bottom:1px solid var(--border);background:var(--bg-secondary);color:var(--text-secondary);font-size:13px;cursor:pointer;font-family:inherit}
.te-filtros-toggle .mdi:last-child{margin-left:auto}
.te-cartoes{list-style:none;margin:0;padding:10px;display:flex;flex-direction:column;gap:8px;overflow:auto;flex:1}
.te-cartao{width:100%;display:flex;flex-direction:column;gap:4px;padding:12px 14px;border:1px solid var(--border);border-radius:10px;background:var(--bg-surface);color:var(--text-secondary);text-align:left;font-size:13px;cursor:pointer;font-family:inherit}
.te-cartao strong{color:var(--text-primary);font-size:14px;overflow-wrap:anywhere}
.te-cartao-linha{display:flex;gap:8px;justify-content:space-between}
.te-cartao-linha small{color:var(--text-muted)}
.te-cartao-msg{padding:24px;text-align:center;color:var(--text-muted)}

@media (max-width: 768px) {
  .te-body{flex-direction:column}
  .te-sidebar{width:100%;border-right:none;border-bottom:1px solid var(--border);padding:12px;max-height:200px;overflow:auto}
  .te-main{padding-left:0}
  .search-inline{width:100%}
  .te-header{flex-wrap:wrap}
}
@media (max-width: 640px) {
  .te-header{gap:10px;padding:10px 12px}
  .te-header-right{gap:8px}
  .te-rotulo-botao{display:none}
  /* Novo sempre à vista no canto da tela. */
  .btn-novo{position:fixed;right:16px;bottom:16px;z-index:60;padding:14px 18px;border-radius:999px;font-size:14px;box-shadow:0 6px 20px rgba(0,0,0,.3)}
  .te-cartoes{padding-bottom:84px}
}
</style>
