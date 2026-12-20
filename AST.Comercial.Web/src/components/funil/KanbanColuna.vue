<script setup lang="ts">
import { computed, ref } from 'vue'
import NegocioCard, { type CamposDoCard } from '@/components/funil/NegocioCard.vue'
import { useFunisStore, type EtapaItem } from '@/stores/funis'
import { formatarValor } from '@/composables/useFunilFormato'
import type { EstadoColuna, TotalMoeda } from '@/composables/useFunilKanban'
import type { IndicadorNegocio } from '@/composables/useIndicadoresNegocio'
import { textosFunil, type TextosFunil } from '@/composables/textosFunil'

const props = defineProps<{
  /** Etapa da coluna; null na coluna de ganhos do mês. */
  etapa: EtapaItem | null
  titulo: string
  etapas: EtapaItem[]
  estado: EstadoColuna
  totais: TotalMoeda[]
  parcial: boolean
  arrastandoId: number | null
  buscando: boolean
  vazioTexto?: string
  indicadores?: Record<number, IndicadorNegocio>
  ganhos?: boolean
  /** Nome da unidade do funil ("negócio", "oportunidade"...); sem ele valem os padrões. */
  textos?: TextosFunil
  /** Negócios com atualização não lida e campos do card configurados no funil. */
  naoLidos?: number[]
  camposDoCard?: CamposDoCard
}>()

const emit = defineEmits<{
  mais: []
  novo: [etapaId: number]
  soltar: [etapaId: number]
  abrir: [id: number]
  mover: [id: number, etapaId: number]
  ganhar: [id: number]
  perder: [id: number]
  reabrir: [id: number]
  iniciarArraste: [id: number, ev: DragEvent]
  fimArraste: []
  recarregar: []
}>()

const store = useFunisStore()
const sobre = ref(false)
const nomes = computed(() => props.textos ?? textosFunil())

/** Total da coluna (por moeda) e quantidade, ex.: "R$ 85.700,00 · 5 negócios". */
const resumo = computed(() => {
  const valores = props.totais.map((t) => formatarValor(t.total, store.moedaDe(t.moedaId)))
  const qtd = props.estado.qtd
  return `${valores.length ? valores.join(' + ') : formatarValor(0, store.moedaDe(null))} · ${nomes.value.contagem(qtd)}`
})

function aoSoltar() {
  sobre.value = false
  if (props.etapa) emit('soltar', props.etapa.id)
}
</script>

<template>
  <section class="kc" :class="{ sobre, ganhos }" :aria-label="`Etapa ${titulo}`"
    @dragover.prevent="etapa && (sobre = true)" @dragleave.self="sobre = false" @drop.prevent="aoSoltar">
    <header class="kc-cab">
      <div class="kc-linha">
        <h3 class="kc-nome">{{ titulo }}</h3>
        <button v-if="etapa" class="kc-add" type="button" :aria-label="`${nomes.novo} em ${titulo}`" @click="emit('novo', etapa.id)">
          <i class="mdi mdi-plus" aria-hidden="true"></i>
        </button>
      </div>
      <p class="kc-resumo">
        <span v-if="estado.carregando && !totais.length" class="kc-sk-total"></span>
        <template v-else>{{ resumo }}<span v-if="parcial" class="kc-parcial" title="Soma apenas dos cartões carregados"> (parcial)</span></template>
      </p>
    </header>

    <div class="kc-corpo">
      <template v-if="estado.carregando">
        <div v-for="n in 3" :key="n" class="kc-sk" aria-hidden="true"></div>
      </template>
      <div v-else-if="estado.erro" class="kc-estado" role="alert">
        <span>{{ estado.erro }}</span>
        <button type="button" class="kc-link" @click="emit('recarregar')">Tentar de novo</button>
      </div>
      <template v-else>
        <NegocioCard
          v-for="c in estado.cards" :key="c.id" :card="c" :etapas="etapas" :arrastando="arrastandoId === c.id"
          :indicador="indicadores?.[c.id]" :ganho="ganhos" :nao-lido="naoLidos?.includes(c.id)" :campos-do-card="camposDoCard"
          @abrir="emit('abrir', $event)" @mover="(id, e) => emit('mover', id, e)" @ganhar="emit('ganhar', $event)"
          @perder="emit('perder', $event)" @reabrir="emit('reabrir', $event)"
          @dragstart="(id, ev) => emit('iniciarArraste', id, ev)" @dragend="emit('fimArraste')"
        />
        <p v-if="!estado.cards.length" class="kc-vazio">{{ buscando ? 'Nenhum resultado.' : (vazioTexto ?? `${nomes.nenhum} nesta etapa.`) }}</p>
        <button v-if="!estado.fim && estado.cards.length" type="button" class="kc-mais" :disabled="estado.carregandoMais" @click="emit('mais')">
          {{ estado.carregandoMais ? 'Carregando…' : `Ver mais (${estado.qtd - estado.cards.length})` }}
        </button>
      </template>
    </div>
  </section>
</template>

<style scoped>
.kc { min-width: 0; display: flex; flex-direction: column; background: var(--coluna-bg); border: 1px solid var(--border); border-radius: var(--raio); transition: border-color .12s, background .12s; }
.kc.ganhos { background: var(--coluna-ganho); }
.kc.sobre { border-color: var(--accent); background: var(--accent-soft); }
.kc-cab { padding: 9px 10px 8px; border-bottom: 2px solid var(--accent); margin: 0 2px; }
.kc.ganhos .kc-cab { border-bottom-color: var(--ok); }
.kc-linha { display: flex; align-items: center; gap: 6px; }
.kc-nome { flex: 1; min-width: 0; font-size: 13.5px; font-weight: 700; color: var(--text-primary); overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.kc-add { width: 22px; height: 22px; border: 0; border-radius: 6px; background: transparent; color: var(--text-muted); cursor: pointer; display: flex; align-items: center; justify-content: center; font-size: 16px; }
.kc-add:hover, .kc-add:focus-visible { color: var(--accent); background: var(--bg-surface); outline: none; }
.kc-resumo { margin-top: 1px; font-size: 11.5px; color: var(--text-secondary); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.kc-parcial { color: var(--text-muted); }
.kc-corpo { padding: 8px; display: flex; flex-direction: column; gap: 6px; min-height: 70px; }
.kc-vazio { text-align: center; font-size: 12px; color: var(--text-muted); padding: 18px 6px; }
.kc-estado { display: flex; flex-direction: column; align-items: center; gap: 6px; padding: 16px 6px; font-size: 12px; color: var(--danger); text-align: center; }
.kc-link { background: none; border: 0; color: var(--accent); font-size: 12px; cursor: pointer; text-decoration: underline; }
.kc-mais { margin-top: 2px; padding: 6px; border: 1px dashed var(--border-forte); border-radius: 8px; background: transparent; color: var(--text-secondary); font-size: 12px; cursor: pointer; }
.kc-mais:hover { color: var(--accent); border-color: var(--accent); }
.kc-sk, .kc-sk-total { background: linear-gradient(90deg, var(--bg-surface) 25%, var(--bg-elevated) 50%, var(--bg-surface) 75%); background-size: 200% 100%; animation: kc-brilho 1.2s infinite linear; border-radius: 8px; }
.kc-sk { height: 76px; }
.kc-sk-total { display: inline-block; width: 120px; height: 12px; border-radius: 4px; }
@keyframes kc-brilho { from { background-position: 200% 0; } to { background-position: -200% 0; } }
@media (prefers-reduced-motion: reduce) { .kc-sk, .kc-sk-total { animation: none; } }
</style>
