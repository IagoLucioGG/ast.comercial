<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import TabelaEntidade, { type ColunaConfig } from '@/components/shared/TabelaEntidade.vue'
import KanbanBoard from '@/components/funil/KanbanBoard.vue'
import NovoNegocioModal from '@/components/negocio/NovoNegocioModal.vue'
import NegocioDrawer from '@/components/negocio/NegocioDrawer.vue'
import { useFunisStore } from '@/stores/funis'
import { useAuthStore } from '@/stores/auth'
import { usePermissoes } from '@/composables/usePermissoes'
import { lerCampo } from '@/composables/useFunilFormato'
import { textosFunil } from '@/composables/textosFunil'
import { filtroResponsaveis, type FiltroStatus } from '@/composables/useFunilKanban'
import { montarQuery, odataQuery } from '@/services/api'
import { filtroPorIds, useNegociosNaoLidos } from '@/composables/useNegociosNaoLidos'

type Modo = 'funil' | 'tabela'
type Escopo = 'meus' | 'equipe' | 'todos'

const route = useRoute()
const router = useRouter()
const store = useFunisStore()
const auth = useAuthStore()
const permissoes = usePermissoes()

const colunasTabela: ColunaConfig[] = [
  { campo: 'Titulo', label: 'Título', tipo: 'avatar' },
  { campo: 'Valor', label: 'Valor', tipo: 'moeda' },
  { campo: 'PrevisaoFechamento', label: 'Previsão', tipo: 'data' },
  { campo: 'Ativo', label: 'Situação', tipo: 'status' },
  { campo: 'CriadoEm', label: 'Criado em', tipo: 'data' },
]

// ---- preferências por usuário ----
const chavePrefs = computed(() => `ast.negocios.prefs.${auth.usuario?.usuarioId ?? 'anon'}`)
function lerPrefs(): { modo?: Modo; funilId?: number; escopo?: Escopo; tabelaTodos?: boolean } {
  try { return JSON.parse(localStorage.getItem(chavePrefs.value) ?? '{}') } catch { return {} }
}
const prefs = lerPrefs()
const modo = ref<Modo>(prefs.modo === 'tabela' ? 'tabela' : 'funil')
const funilId = ref<number | null>(prefs.funilId ?? null)
const escopo = ref<Escopo>(prefs.escopo ?? 'equipe')
/** Na tabela, "Todos os funis" lista os negócios de qualquer funil; o funil escolhido (funilId) fica guardado para o quadro. */
const tabelaTodos = ref(prefs.tabelaTodos === true)
const vendedorId = ref<number | null>(null)
watch([modo, funilId, escopo, tabelaTodos], () => {
  localStorage.setItem(chavePrefs.value, JSON.stringify({ modo: modo.value, funilId: funilId.value, escopo: escopo.value, tabelaTodos: tabelaTodos.value }))
})
/** Valor do seletor de funil: 0 = "Todos os funis" (só na tabela). */
const funilSelecionado = computed<number | null>({
  get: () => (modo.value === 'tabela' && tabelaTodos.value ? 0 : funilId.value),
  set: (v) => {
    if (v === 0) { tabelaTodos.value = true; return }
    tabelaTodos.value = false
    funilId.value = v
  },
})
/** Funil que filtra a tabela (nulo = todos). */
const funilDaTabela = computed(() => (tabelaTodos.value ? null : funilId.value))
const filtroTabela = computed(() => {
  const partes = [funilDaTabela.value ? `FunilId eq ${funilDaTabela.value}` : '', filtroNovidades.value ?? ''].filter(Boolean)
  return partes.length ? partes.join(' and ') : undefined
})

// ---- busca com debounce ----
const buscaDigitada = ref('')
const busca = ref('')
let timer: ReturnType<typeof setTimeout> | undefined
watch(buscaDigitada, (v) => { clearTimeout(timer); timer = setTimeout(() => { busca.value = v.trim() }, 300) })
onBeforeUnmount(() => clearTimeout(timer))

const statusSel = ref<FiltroStatus>('abertos')
const opcoesStatus: { valor: FiltroStatus; rotulo: string }[] = [
  { valor: 'abertos', rotulo: 'Abertos' }, { valor: 'ganhos', rotulo: 'Ganhos' },
  { valor: 'perdidos', rotulo: 'Perdidos' }, { valor: 'todos', rotulo: 'Todos' },
]

// ---- escopo e vendedores ----
const eu = computed(() => auth.usuario?.usuarioId ?? null)
const idsEscopo = computed<number[] | null>(() => {
  if (escopo.value === 'meus') return eu.value ? [eu.value] : []
  if (escopo.value === 'equipe') return permissoes.equipe.value
  return null
})
/** Vendedores que aparecem como filtro: os do escopo (equipe) ou todos os usuários. */
const vendedores = computed(() => {
  const ids = idsEscopo.value
  const lista = ids === null ? store.usuarios : store.usuarios.filter((u) => ids.includes(u.id))
  return lista.map((u) => ({ ...u, qtd: contagens.value[u.id] ?? 0 }))
    .filter((u) => escopo.value !== 'todos' || u.qtd > 0 || u.id === vendedorId.value)
    .sort((a, b) => (a.id === eu.value ? -1 : b.id === eu.value ? 1 : b.qtd - a.qtd || a.nome.localeCompare(b.nome)))
})
const responsaveis = computed<number[] | null>(() => (vendedorId.value !== null ? [vendedorId.value] : idsEscopo.value))
watch(escopo, () => { vendedorId.value = null })

// No toque não há arrastar: o caminho é o menu ⋮ do card.
const toque = typeof window !== 'undefined' && !!window.matchMedia && window.matchMedia('(hover: none)').matches
const textoEscopo = computed(() => {
  const v = vendedores.value.find((x) => x.id === vendedorId.value)
  const t = textos.value
  const base = v ? `Mostrando ${t.feminino ? 'as' : 'os'} ${t.pluralMin} de ${v.nome}.` : ({
    meus: `Mostrando ${t.feminino ? 'as suas' : 'os seus'} ${t.pluralMin}.`,
    equipe: `Mostrando ${t.feminino ? 'as' : 'os'} ${t.pluralMin} da sua equipe.`,
    todos: `Mostrando ${t.feminino ? 'todas as' : 'todos os'} ${t.pluralMin} que você pode ver.`,
  })[escopo.value]
  if (modo.value !== 'funil') return base
  return `${base} ${toque ? 'Use o menu ⋮ do card para mudar de etapa.' : `Arraste os cards para avançar ${t.feminino ? 'uma' : 'um'} ${t.singularMin} de etapa.`}`
})

// Negócios abertos por vendedor no funil (para o número ao lado do nome).
const contagens = ref<Record<number, number>>({})
async function carregarContagens() {
  if (!funilId.value) return
  const f = [`FunilId eq ${funilId.value}`, 'FechadoEm eq null', filtroResponsaveis(idsEscopo.value)].filter(Boolean).join(' and ')
  try {
    const r = await odataQuery<unknown>(`Negocios${montarQuery({ $apply: `filter(${f})/groupby((ResponsavelId),aggregate($count as Qtd))` })}`)
    const m: Record<number, number> = {}
    for (const l of r.value ?? []) { const id = lerCampo<number | null>(l, 'ResponsavelId'); if (id) m[id] = Number(lerCampo(l, 'Qtd') ?? 0) }
    contagens.value = m
  } catch { contagens.value = {} }
}
watch([funilId, () => (idsEscopo.value ?? []).join(',')], carregarContagens)

// ---- visualizações permitidas pelo funil (Kanban e/ou Tabela; ao menos uma) ----
const funilAtual = computed(() => store.funilPorId(funilId.value))
/** Textos da tela: do funil selecionado (na tabela com "Todos os funis" valem os padrões). */
const nomesFunil = computed(() => (modo.value === 'tabela' && tabelaTodos.value ? null : funilAtual.value))
const textos = computed(() => textosFunil(nomesFunil.value))
// O botão "Novo" do topo usa o nome do funil escolhido aqui.
watch(nomesFunil, (f) => { store.funilSelecionadoId = f?.id ?? null }, { immediate: true })
// ---- negócios com atualização não lida (opção do funil) e filtro "Com novidades" ----
const naoLidos = useNegociosNaoLidos()
/** Na tabela com "Todos os funis" vale se algum funil destaca; no resto, o funil escolhido. */
const destaqueAtivo = computed(() => (modo.value === 'tabela' && tabelaTodos.value
  ? store.funis.some((f) => f.destacarNaoLidos)
  : funilAtual.value?.destacarNaoLidos === true))
const idsNaoLidos = computed(() => (destaqueAtivo.value ? naoLidos.ids.value : []))
const comNovidades = ref(false)
const apenasNovidades = computed(() => destaqueAtivo.value && comNovidades.value)
const filtroNovidades = computed(() => (apenasNovidades.value ? filtroPorIds(idsNaoLidos.value) : undefined))
function carregarNaoLidos() {
  if (!destaqueAtivo.value) { naoLidos.ids.value = []; return }
  naoLidos.carregar(modo.value === 'tabela' && tabelaTodos.value ? null : funilId.value)
}
watch([funilId, modo, tabelaTodos, destaqueAtivo], carregarNaoLidos, { immediate: true })
watch(destaqueAtivo, (v) => { if (!v) comNovidades.value = false })
const permiteKanban = computed(() => funilAtual.value?.permiteKanban !== false)
const permiteTabela = computed(() => funilAtual.value?.permiteTabela !== false)
const trocaDeModo = computed(() => permiteKanban.value && permiteTabela.value)
/** Abre na visualização preferida se o funil permitir; senão, na que ele permite. */
function ajustarModo() {
  if (modo.value === 'funil' && !permiteKanban.value) modo.value = 'tabela'
  else if (modo.value === 'tabela' && !permiteTabela.value && !tabelaTodos.value) modo.value = 'funil'
}
watch([funilId, permiteKanban, permiteTabela, () => store.carregado], ajustarModo)

// ---- funis ----
function garantirFunil() {
  if (!store.funis.length) { funilId.value = null; return }
  if (!store.funis.some((f) => f.id === funilId.value)) funilId.value = store.funis[0]?.id ?? null
}
async function iniciar(forcar = false) {
  await Promise.all([store.carregar(forcar), permissoes.carregar()])
  garantirFunil()
  ajustarModo()
  carregarContagens()
}

// ---- novo negócio ----
const quadro = ref<InstanceType<typeof KanbanBoard> | null>(null)
const tabela = ref<InstanceType<typeof TabelaEntidade> | null>(null)
const novoAberto = ref(false)
const etapaInicial = ref<number | null>(null)
function abrirNovo(etapaId: number | null = null) { etapaInicial.value = etapaId; novoAberto.value = true }
function aoCriar(etapaId: number) {
  if (modo.value === 'funil') quadro.value?.recarregarEtapa(etapaId)
  else tabela.value?.carregar?.()
  carregarContagens()
}
/** Cliente já escolhido no novo negócio (atalho do detalhe do cliente: ?novo=1&clienteId=ID). */
const clienteInicial = ref<{ id: number; nome: string } | null>(null)
async function abrirPorAtalho() {
  if (route.query.novo !== '1') return
  const clienteId = Number(route.query.clienteId)
  clienteInicial.value = null
  if (Number.isInteger(clienteId) && clienteId > 0) {
    try {
      const r = await odataQuery<unknown>(`Clientes${montarQuery({ $select: 'Id,Nome', $filter: `Id eq ${clienteId}` })}`)
      const c = (r.value ?? [])[0]
      if (c) clienteInicial.value = { id: clienteId, nome: String(lerCampo(c, 'Nome') ?? '') }
    } catch { /* abre sem o cliente */ }
  }
  abrirNovo(null)
  const { novo: _descartado, clienteId: _c, ...resto } = route.query
  router.replace({ query: resto })
}

// ---- drawer de detalhe (?negocio=ID) ----
const negocioAberto = computed<number | null>(() => {
  const n = Number(route.query.negocio)
  return Number.isFinite(n) && n > 0 ? n : null
})
const indicadorAberto = computed(() => (negocioAberto.value ? quadro.value?.indicadores?.[negocioAberto.value] ?? null : null))
function fecharDrawer() {
  carregarNaoLidos()
  const { negocio: _x, ...resto } = route.query
  router.replace({ query: resto })
}

onMounted(async () => { await iniciar(); abrirPorAtalho() })
watch(() => route.query.novo, abrirPorAtalho)
</script>

<template>
  <div class="nv">
    <div class="nv-barra">
      <h1>Fluxo de {{ textos.pluralMin }}</h1>
      <span v-if="store.funis.length" class="nv-funil-wrap">
        <i v-if="nomesFunil && (textos.icone || textos.cor)" class="mdi nv-funil-ico" :class="textos.icone ?? 'mdi-filter-variant'" :style="textos.cor ? { color: textos.cor } : undefined" aria-hidden="true"></i>
        <select v-model="funilSelecionado" class="nv-funil" aria-label="Funil" title="Etapas e regras do funil são configuradas pelo gestor">
          <option v-if="modo === 'tabela'" :value="0">Todos os funis</option>
          <option v-for="f in store.funis" :key="f.id" :value="f.id">{{ f.nome }}</option>
        </select>
      </span>
      <label class="nv-busca">
        <i class="mdi mdi-magnify" aria-hidden="true"></i>
        <input v-model="buscaDigitada" type="search" placeholder="Pesquisar título ou cliente" :aria-label="`Pesquisar ${textos.pluralMin}`" />
      </label>
      <span class="nv-espaco"></span>
      <select v-model="statusSel" class="nv-funil nv-status" aria-label="Situação">
        <option v-for="o in opcoesStatus" :key="o.valor" :value="o.valor">{{ o.rotulo }}</option>
      </select>
      <div v-if="trocaDeModo" class="nv-seg nv-modos" role="group" aria-label="Modo de visualização">
        <button type="button" :class="{ on: modo === 'funil' }" title="Funil" aria-label="Funil" @click="modo = 'funil'"><i class="mdi mdi-view-column-outline"></i></button>
        <button type="button" :class="{ on: modo === 'tabela' }" title="Tabela" aria-label="Tabela" @click="modo = 'tabela'"><i class="mdi mdi-table"></i></button>
      </div>
      <button v-if="permissoes.pode('Negocio', 'criar')" class="nv-criar" type="button" :title="textos.novo" @click="abrirNovo(null)"><i class="mdi mdi-plus" aria-hidden="true"></i> Criar</button>
    </div>

    <!-- Recorte e responsável numa linha só: os vendedores ficam num seletor (com a quantidade), não em botões que quebram a linha. -->
    <div class="nv-filtros">
      <div class="nv-seg" role="group" aria-label="Recorte">
        <button v-for="o in ([['meus', textos.meus], ['equipe', 'Minha equipe'], ['todos', 'Todos']] as const)" :key="o[0]"
          type="button" :class="{ on: escopo === o[0] }" :aria-pressed="escopo === o[0]" @click="escopo = o[0]">{{ o[1] }}</button>
      </div>
      <button
        v-if="destaqueAtivo" type="button" class="nv-chip" :class="{ on: comNovidades }" :aria-pressed="comNovidades"
        title="Só os negócios com atualização que você ainda não viu" @click="comNovidades = !comNovidades"
      >
        <i class="mdi mdi-bell-badge-outline" aria-hidden="true"></i> Com novidades
        <span class="nv-chip-qtd">{{ idsNaoLidos.length }}</span>
      </button>
      <label v-if="escopo !== 'meus' && vendedores.length > 1" class="nv-resp">
        <i class="mdi mdi-account-outline" aria-hidden="true"></i>
        <select v-model="vendedorId" aria-label="Responsável">
          <option :value="null">Todos os responsáveis ({{ vendedores.reduce((s, v) => s + v.qtd, 0) }})</option>
          <option v-for="v in vendedores" :key="v.id" :value="v.id">{{ v.nome }}{{ v.id === eu ? ' (você)' : '' }} ({{ v.qtd }})</option>
        </select>
      </label>
      <p class="nv-dica">{{ textoEscopo }}</p>
    </div>

    <template v-if="modo === 'funil'">
      <div v-if="store.carregando && !store.carregado" class="nv-esqueleto" aria-busy="true"><div v-for="n in 4" :key="n"></div></div>
      <div v-else-if="store.erro" class="nv-estado" role="alert">
        <p>{{ store.erro }}</p>
        <button type="button" class="nv-criar" @click="iniciar(true)">Tentar de novo</button>
      </div>
      <div v-else-if="!store.funis.length" class="nv-estado"><p>Nenhum funil cadastrado. Crie um funil em Configurações → Funis.</p></div>
      <KanbanBoard
        v-else ref="quadro" :funil-id="funilId" :busca="busca" :status="statusSel" :responsaveis="responsaveis"
        :nao-lidos="idsNaoLidos" :apenas-ids="apenasNovidades ? idsNaoLidos : null" @novo="abrirNovo"
      />
    </template>

    <TabelaEntidade
      v-else-if="store.carregado || store.erro" ref="tabela" entidade="Negocio" endpoint="Negocios" :titulo="textos.singular" :colunas="colunasTabela"
      :filtro-base="filtroTabela" :campos-busca="['Titulo']" :placeholder-busca="`Buscar ${textos.singularMin}...`" ordenacao-padrao="CriadoEm desc" sem-form-interno :destaque-ids="idsNaoLidos"
      @novo="abrirNovo(null)" @editar="(id: number) => router.push(`/negocios/${id}`)"
    />

    <NovoNegocioModal v-model="novoAberto" :funil-id="funilId" :etapa-id="etapaInicial" :cliente-inicial="clienteInicial" @criado="aoCriar" @update:model-value="(v) => { if (!v) clienteInicial = null }" />
    <NegocioDrawer
      :negocio-id="negocioAberto" :indicador="indicadorAberto" @fechar="fecharDrawer"
      @ganhar="(id) => quadro?.ganhar(id)" @perder="(id) => quadro?.perder(id)" @etiquetas="(id) => quadro?.atualizarIndicador(id)"
    />
  </div>
</template>

<style scoped>
.nv { display: flex; flex-direction: column; gap: 8px; }
.nv-filtros { display: flex; align-items: center; gap: 6px; flex-wrap: wrap; }
.nv-seg { display: inline-flex; padding: 3px; border: 1px solid var(--border); border-radius: 10px; background: var(--bg-surface); }
.nv-seg button { height: 30px; padding: 0 12px; border: 0; border-radius: 7px; background: none; color: var(--text-secondary); font-size: 13px; font-weight: 500; cursor: pointer; white-space: nowrap; }
.nv-seg button.on { background: var(--bg-elevated); color: var(--text-primary); font-weight: 600; box-shadow: inset 0 0 0 1px var(--border); }
.nv-chip { display: inline-flex; align-items: center; gap: 6px; height: 32px; padding: 0 10px 0 6px; border: 1px solid var(--border); border-radius: 999px; background: var(--bg-surface); color: var(--text-primary); font-size: 13px; cursor: pointer; white-space: nowrap; }
.nv-chip:first-of-type { padding-left: 12px; }
.nv-chip.on { background: var(--accent); border-color: var(--accent); color: var(--accent-contrast); font-weight: 600; }
.nv-chip.on .nv-av { background: rgba(255, 255, 255, .22); color: #fff; }
.nv-av { width: 22px; height: 22px; font-size: 9px; }
.nv-chip-qtd { min-width: 20px; padding: 0 6px; border-radius: 999px; background: var(--bg-elevated); color: var(--text-secondary); font-size: 11px; font-weight: 700; text-align: center; }
.nv-chip.on .nv-chip-qtd { background: rgba(255, 255, 255, .22); color: #fff; }
.nv-dica { font-size: 12.5px; color: var(--text-secondary); }
.nv-barra { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; margin: 4px 0 2px; }
.nv-barra h1 { font-size: 18px; font-weight: 750; margin-right: 4px; white-space: nowrap; }
.nv-funil { height: 34px; padding: 0 10px; border: 1px solid var(--border); border-radius: 9px; background: var(--bg-surface); color: var(--text-primary); font-size: 13px; font-weight: 600; cursor: pointer; }
.nv-funil-wrap { display: inline-flex; align-items: center; gap: 6px; }
.nv-funil-ico { font-size: 20px; line-height: 1; color: var(--text-secondary); }
.nv-busca { display: flex; align-items: center; gap: 6px; height: 34px; width: 280px; max-width: 100%; padding: 0 10px; border: 1px solid var(--border); border-radius: 9px; background: var(--bg-surface); color: var(--text-muted); }
.nv-busca:focus-within { border-color: var(--accent); }
.nv-busca input { flex: 1; min-width: 0; border: 0; background: none; color: var(--text-primary); font-size: 13px; outline: none; }
.nv-espaco { flex: 1; }
.nv-resp { display: inline-flex; align-items: center; gap: 6px; height: 36px; padding: 0 4px 0 10px; border: 1px solid var(--border); border-radius: 10px; background: var(--bg-surface); color: var(--text-muted); }
.nv-resp select { height: 30px; border: 0; background: none; color: var(--text-primary); font-size: 13px; font-weight: 500; cursor: pointer; max-width: 260px; }
.nv-filtros .nv-dica { margin-left: 4px; }
.nv-modos button { width: 34px; padding: 0; font-size: 16px; }
.nv-criar { height: 34px; display: inline-flex; align-items: center; gap: 4px; padding: 0 14px; border: 0; border-radius: 9px; background: var(--accent); color: var(--accent-contrast); font-size: 13px; font-weight: 600; cursor: pointer; }
.nv-criar:hover { background: var(--accent-hover); }
.nv-esqueleto { display: grid; grid-template-columns: repeat(4, 1fr); gap: 10px; }
.nv-esqueleto div { height: 360px; border-radius: var(--raio); background: var(--coluna-bg); }
.nv-estado { padding: 40px 16px; text-align: center; color: var(--text-muted); display: flex; flex-direction: column; align-items: center; gap: 10px; }
@media (max-width: 900px) {
  .nv-filtros .nv-dica { flex-basis: 100%; margin-left: 0; }
  .nv-filtros > .nv-seg { max-width: 100%; overflow-x: auto; }
  .nv-resp { flex: 1 1 100%; }
  .nv-resp select { max-width: none; flex: 1; }
  .nv-busca { width: 100%; order: 5; }
  .nv-esqueleto { grid-template-columns: 1fr; }
}
</style>
