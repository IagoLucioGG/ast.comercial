<script setup lang="ts">
import { computed, ref, toRef, watch } from 'vue'
import { useRouter } from 'vue-router'
import KanbanColuna from '@/components/funil/KanbanColuna.vue'
import PerderNegocioModal from '@/components/negocio/PerderNegocioModal.vue'
import GanharNegocioModal from '@/components/negocio/GanharNegocioModal.vue'
import { useFunisStore } from '@/stores/funis'
import { useFunilKanban, type FiltroStatus } from '@/composables/useFunilKanban'
import { useAcoesNegocio } from '@/composables/useAcoesNegocio'
import { textosFunil } from '@/composables/textosFunil'
import { useIndicadoresNegocio } from '@/composables/useIndicadoresNegocio'

import { useCamposCardValores } from '@/composables/useCamposCardValores'

const props = defineProps<{
  funilId: number | null; busca: string; status: FiltroStatus; responsaveis: number[] | null
  /** Negócios com atualização não lida (ponto no card). */
  naoLidos?: number[]
  /** Filtro "Com novidades": só estes negócios (nulo = todos). */
  apenasIds?: number[] | null
}>()
const emit = defineEmits<{ novo: [etapaId: number | null]; abrir: [id: number] }>()

const router = useRouter()
const store = useFunisStore()
const acoes = useAcoesNegocio()
const indicadores = useIndicadoresNegocio()

const etapas = computed(() => store.funilPorId(props.funilId)?.etapas ?? [])
const camposCard = computed(() => store.funilPorId(props.funilId)?.camposCard ?? [])
const camposValores = useCamposCardValores(camposCard)
const kanban = useFunilKanban(toRef(props, 'funilId'), etapas, toRef(props, 'busca'), toRef(props, 'status'), toRef(props, 'responsaveis'), {
  camposCard, apenasIds: computed(() => props.apenasIds ?? null),
})
/** Campos do card do funil e os valores dos personalizados (card padrão: lista vazia). */
const camposDoCard = computed(() => ({ chaves: camposCard.value, nomes: camposValores.nomes.value, valores: camposValores.valores.value }))
const comGanhos = computed(() => props.status === 'abertos')
const qtdColunas = computed(() => etapas.value.length + (comGanhos.value ? 1 : 0))

const textos = computed(() => textosFunil(store.funilPorId(props.funilId)))
const vazioTexto = computed(() => ({
  abertos: `${textos.value.nenhum} ${textos.value.flexionar('aberto')} nesta etapa.`,
  ganhos: `${textos.value.nenhum} ${textos.value.flexionar('ganho')} nesta etapa.`,
  perdidos: `${textos.value.nenhum} ${textos.value.flexionar('perdido')} nesta etapa.`,
  todos: `${textos.value.nenhum} nesta etapa.`,
})[props.status])

const estadoVazio = { cards: [], qtd: 0, carregando: true, carregandoMais: false, fim: false, erro: null, totaisServidor: null }

// Indicadores (saúde, dias, etiquetas) de todos os cards visíveis: uma consulta por lote.
const idsVisiveis = computed(() => [
  ...Object.values(kanban.colunas).flatMap((c) => c.cards.map((x) => x.id)),
  ...kanban.ganhos.cards.map((x) => x.id),
])
watch(() => idsVisiveis.value.join(','), () => { indicadores.carregar(idsVisiveis.value); camposValores.carregar(idsVisiveis.value) }, { immediate: true })
watch(() => camposCard.value.join(','), async () => { await camposValores.reiniciar(); camposValores.carregar(idsVisiveis.value) }, { immediate: true })

async function mover(id: number, etapaId: number) {
  if (await kanban.mover(id, etapaId)) indicadores.recarregar([id])
}

function abrir(id: number) {
  emit('abrir', id)
  if (!router.currentRoute.value.query.negocio) router.push({ query: { ...router.currentRoute.value.query, negocio: String(id) } })
}

function iniciarArraste(id: number, ev: DragEvent) {
  const de = Object.entries(kanban.colunas).find(([, c]) => c.cards.some((x) => x.id === id))
  kanban.arrastando.value = { id, deEtapaId: Number(de?.[0]) }
  if (ev.dataTransfer) {
    ev.dataTransfer.effectAllowed = 'move'
    ev.dataTransfer.setData('text/plain', String(id))
  }
}

function fimArraste() { kanban.arrastando.value = null }

async function soltar(etapaId: number) {
  const a = kanban.arrastando.value
  kanban.arrastando.value = null
  if (a && a.deEtapaId !== etapaId) await mover(a.id, etapaId)
}

function acharTitulo(id: number): string | null {
  for (const c of [...Object.values(kanban.colunas), kanban.ganhos]) {
    const card = c.cards.find((x) => x.id === id)
    if (card) return card.titulo
  }
  return null
}

const ganhando = ref<{ id: number; titulo: string } | null>(null)
const ganharAberto = computed({ get: () => ganhando.value !== null, set: (v: boolean) => { if (!v) ganhando.value = null } })
const perdendo = ref<{ id: number; titulo: string } | null>(null)
const perderAberto = computed({ get: () => perdendo.value !== null, set: (v: boolean) => { if (!v) perdendo.value = null } })

function ganhar(id: number) { const t = acharTitulo(id); if (t !== null) ganhando.value = { id, titulo: t } }
function perder(id: number) { const t = acharTitulo(id); if (t !== null) perdendo.value = { id, titulo: t } }

async function aposFechamento(id: number) {
  await kanban.aposFechamento(id)
  indicadores.recarregar([id])
}

async function reabrir(id: number) {
  if (await acoes.reabrir(id)) { await kanban.carregarTudo(); indicadores.recarregar([id]) }
}

defineExpose({
  recarregar: () => kanban.carregarTudo(),
  recarregarEtapa: (etapaId: number) => kanban.recarregarColunas(etapaId),
  /** Ganhar/perder/reabrir feitos fora do quadro (ex.: no drawer). */
  aposFechamento,
  atualizarIndicador: (id: number) => indicadores.recarregar([id]),
  ganhar,
  perder,
  indicadores: indicadores.porId,
  etapas,
})
</script>

<template>
  <div v-if="!etapas.length" class="kb-vazio">
    <i class="mdi mdi-view-column-outline" aria-hidden="true"></i>
    <p>Este funil ainda não tem etapas. O gestor configura as etapas em Configurações → Funis.</p>
  </div>
  <div v-else class="kb" :style="{ '--colunas': qtdColunas }" role="region" aria-label="Quadro do funil">
    <KanbanColuna
      v-for="e in etapas" :key="e.id" :etapa="e" :titulo="e.nome" :etapas="etapas"
      :estado="kanban.colunas[e.id] ?? estadoVazio"
      :totais="kanban.totaisDaColuna(e.id)" :parcial="kanban.totaisParciais.value"
      :arrastando-id="kanban.arrastando.value?.id ?? null" :buscando="!!busca.trim()" :vazio-texto="vazioTexto"
      :indicadores="indicadores.porId.value" :textos="textos" :nao-lidos="naoLidos" :campos-do-card="camposDoCard"
      @mais="kanban.carregarMais(e.id)" @novo="emit('novo', $event)" @soltar="soltar"
      @abrir="abrir" @mover="mover" @ganhar="ganhar" @perder="perder" @reabrir="reabrir"
      @iniciar-arraste="iniciarArraste" @fim-arraste="fimArraste" @recarregar="kanban.recarregarColunas(e.id)"
    />
    <KanbanColuna
      v-if="comGanhos" :etapa="null" titulo="Ganhos no mês" ganhos :etapas="etapas" :estado="kanban.ganhos"
      :totais="kanban.totaisDosGanhos()" :parcial="false" :arrastando-id="null" :buscando="!!busca.trim()"
      :vazio-texto="`${textos.nenhum} ${textos.flexionar('ganho')} neste mês.`" :indicadores="indicadores.porId.value" :textos="textos" :nao-lidos="naoLidos" :campos-do-card="camposDoCard"
      @mais="kanban.carregarMaisGanhos()" @abrir="abrir" @reabrir="reabrir" @recarregar="kanban.carregarTudo()"
    />
  </div>
  <PerderNegocioModal v-model="perderAberto" :negocio-id="perdendo?.id ?? null" :titulo="perdendo?.titulo" :funil-id="funilId" :funil="store.funilPorId(funilId)" @perdido="aposFechamento" />
  <GanharNegocioModal v-model="ganharAberto" :negocio-id="ganhando?.id ?? null" :titulo="ganhando?.titulo" :funil="store.funilPorId(funilId)" @ganho="aposFechamento" />
</template>

<style scoped>
/* Colunas dividem a largura (sem rolagem horizontal); com muitas etapas, ficam com mínimo de 210px. */
.kb { display: grid; grid-template-columns: repeat(var(--colunas), minmax(210px, 1fr)); gap: 10px; align-items: start; overflow-x: auto; }
.kb-vazio { display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 8px; padding: 48px 16px; color: var(--text-muted); font-size: 13px; text-align: center; }
.kb-vazio i { font-size: 36px; }
@media (max-width: 900px) { .kb { grid-template-columns: 1fr; overflow-x: visible; } }
</style>
