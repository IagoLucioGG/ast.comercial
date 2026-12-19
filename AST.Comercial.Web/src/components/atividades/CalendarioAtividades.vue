<script setup lang="ts">
import { computed, ref } from 'vue'
import {
  chaveDia, formatarHora, iniciais, nomeCurto,
  type Atividade,
} from './atividades'
import { intervaloVisao, type ModoVisao } from './modoVisao'
import { metaTipo } from '@/composables/useTiposAtividade'

const props = defineProps<{
  modo: ModoVisao
  dataRef: Date
  itens: Atividade[]
}>()

const emit = defineEmits<{
  abrir: [a: Atividade]
  novo: [data: Date]
  /** Atividade arrastada para outro dia; `quando` mantém a hora original. */
  reagendar: [a: Atividade, quando: Date]
}>()

const NOMES_DIA = ['Dom', 'Seg', 'Ter', 'Qua', 'Qui', 'Sex', 'Sáb']
const MAX_CHIPS_MES = 3

const dias = computed(() => intervaloVisao(props.modo, props.dataRef).dias)
const hojeChave = chaveDia(new Date())
// Dias do mês com a lista completa aberta ("+N mais").
const expandidos = ref<Set<string>>(new Set())

const porDia = computed(() => {
  const mapa = new Map<string, Atividade[]>()
  for (const a of props.itens) {
    if (!a.DataVencimento) continue
    const k = chaveDia(a.DataVencimento)
    const lista = mapa.get(k)
    if (lista) lista.push(a)
    else mapa.set(k, [a])
  }
  for (const lista of mapa.values()) {
    lista.sort((x, y) => (x.DataVencimento!.getTime() - y.DataVencimento!.getTime()))
  }
  return mapa
})

function doDia(d: Date): Atividade[] { return porDia.value.get(chaveDia(d)) ?? [] }
function foraDoMes(d: Date): boolean { return props.modo === 'mes' && d.getMonth() !== props.dataRef.getMonth() }
function ehHoje(d: Date): boolean { return chaveDia(d) === hojeChave }
function estaExpandido(d: Date): boolean { return expandidos.value.has(chaveDia(d)) }
function visiveis(d: Date): Atividade[] {
  const l = doDia(d)
  return props.modo === 'mes' && !estaExpandido(d) ? l.slice(0, MAX_CHIPS_MES) : l
}
function extras(d: Date): number {
  return props.modo === 'mes' ? Math.max(0, doDia(d).length - MAX_CHIPS_MES) : 0
}
function alternarExpandido(d: Date) {
  const k = chaveDia(d)
  const novo = new Set(expandidos.value)
  if (!novo.delete(k)) novo.add(k)
  expandidos.value = novo
}

function criarNoDia(d: Date) {
  // Dia sem hora definida: sugere 09:00 locais.
  emit('novo', new Date(d.getFullYear(), d.getMonth(), d.getDate(), 9, 0))
}

function atrasada(a: Atividade): boolean {
  return !a.Concluida && !!a.DataVencimento && a.DataVencimento.getTime() < Date.now()
}

function vinculo(a: Atividade): string {
  if (a.NegocioId) return a.NegocioTitulo ?? `Negócio #${a.NegocioId}`
  if (a.PessoaContatoId) return a.ContatoNome ?? `Contato #${a.PessoaContatoId}`
  if (a.ClienteId) return a.ClienteNome ?? `Cliente #${a.ClienteId}`
  return ''
}

/** Dica do item. Precisa terminar no título da atividade (os testes e2e localizam por `[title$=...]`). */
function dica(a: Atividade): string {
  return [formatarHora(a.DataVencimento!), vinculo(a), a.Titulo].filter(Boolean).join(' · ')
}

// --- Modo Dia: agenda do dia, "Sem horário" para atividades à meia-noite ---
function semHorario(a: Atividade): boolean {
  const d = a.DataVencimento
  return !!d && d.getHours() === 0 && d.getMinutes() === 0
}
const agendaDia = computed(() => doDia(dias.value[0]!))
const comHorario = computed(() => agendaDia.value.filter((a) => !semHorario(a)))
const semHora = computed(() => agendaDia.value.filter(semHorario))

// --- Arrastar para outro dia ---
const arrastando = ref<Atividade | null>(null)
const diaAlvo = ref('')

function iniciarArraste(e: DragEvent, a: Atividade) {
  arrastando.value = a
  e.dataTransfer?.setData('text/plain', String(a.Id))
  if (e.dataTransfer) e.dataTransfer.effectAllowed = 'move'
}
function fimArraste() { arrastando.value = null; diaAlvo.value = '' }
function soltarNoDia(d: Date) {
  const a = arrastando.value
  fimArraste()
  if (!a?.DataVencimento || chaveDia(a.DataVencimento) === chaveDia(d)) return
  const o = a.DataVencimento
  emit('reagendar', a, new Date(d.getFullYear(), d.getMonth(), d.getDate(), o.getHours(), o.getMinutes()))
}
</script>

<template>
  <!-- Dia: agenda -->
  <div v-if="modo === 'dia'" class="cal dia" :aria-label="dias[0]!.toLocaleDateString('pt-BR', { weekday: 'long', day: 'numeric', month: 'long' })">
    <div class="agenda">
      <p v-if="!agendaDia.length" class="agenda-vazio">Nenhuma atividade neste dia.</p>
      <template v-else>
        <div v-for="a in comHorario" :key="a.Id" class="ag-linha">
          <span class="ag-hora" :class="{ atrasada: atrasada(a) }">{{ formatarHora(a.DataVencimento!) }}</span>
          <button type="button" class="chip" :class="{ feita: a.Concluida, atrasada: atrasada(a) }"
            :style="{ '--cor': metaTipo(a.TipoAtividadeId).cor }" :title="dica(a)" @click="emit('abrir', a)">
            <i class="mdi" :class="metaTipo(a.TipoAtividadeId).icone"></i>
            <span class="tit">{{ a.Titulo }}</span>
            <span v-if="vinculo(a)" class="vinc">{{ vinculo(a) }}</span>
            <span v-if="a.ResponsavelNome" class="ini" :title="'Responsável: ' + nomeCurto(a.ResponsavelNome)">{{ iniciais(a.ResponsavelNome) }}</span>
          </button>
        </div>
        <template v-if="semHora.length">
          <h4 class="ag-grupo">Sem horário</h4>
          <div v-for="a in semHora" :key="a.Id" class="ag-linha">
            <span class="ag-hora">—</span>
            <button type="button" class="chip" :class="{ feita: a.Concluida, atrasada: atrasada(a) }"
              :style="{ '--cor': metaTipo(a.TipoAtividadeId).cor }" :title="[vinculo(a), a.Titulo].filter(Boolean).join(' · ')" @click="emit('abrir', a)">
              <i class="mdi" :class="metaTipo(a.TipoAtividadeId).icone"></i>
              <span class="tit">{{ a.Titulo }}</span>
              <span v-if="vinculo(a)" class="vinc">{{ vinculo(a) }}</span>
              <span v-if="a.ResponsavelNome" class="ini" :title="'Responsável: ' + nomeCurto(a.ResponsavelNome)">{{ iniciais(a.ResponsavelNome) }}</span>
            </button>
          </div>
        </template>
      </template>
      <button type="button" class="ag-novo" @click="criarNoDia(dias[0]!)"><i class="mdi mdi-plus" aria-hidden="true"></i> Nova atividade neste dia</button>
    </div>
  </div>

  <!-- Mês e Semana: grade -->
  <div v-else class="cal" :class="modo">
    <div class="cal-cab" role="row">
      <div v-for="n in NOMES_DIA" :key="n" class="cab-dia" role="columnheader">{{ n }}</div>
    </div>
    <div class="cal-grade" role="grid">
      <div v-for="d in dias" :key="d.toISOString()" class="cel" role="gridcell"
        :class="{ fora: foraDoMes(d), hoje: ehHoje(d), alvo: diaAlvo === chaveDia(d) && arrastando }"
        :aria-label="d.toLocaleDateString('pt-BR', { weekday: 'long', day: 'numeric', month: 'long' })"
        tabindex="0"
        @click="criarNoDia(d)" @keydown.enter.self="criarNoDia(d)"
        @dragover.prevent="diaAlvo = chaveDia(d)" @dragleave="diaAlvo === chaveDia(d) && (diaAlvo = '')"
        @drop.prevent="soltarNoDia(d)">
        <div class="num">
          <span>{{ d.getDate() }}</span>
        </div>
        <div class="chips">
          <button v-for="a in visiveis(d)" :key="a.Id" type="button" class="chip"
            :class="{ feita: a.Concluida, atrasada: atrasada(a) }"
            :style="{ '--cor': metaTipo(a.TipoAtividadeId).cor }"
            :title="dica(a)"
            draggable="true"
            @dragstart="iniciarArraste($event, a)" @dragend="fimArraste"
            @click.stop="emit('abrir', a)">
            <i class="mdi" :class="metaTipo(a.TipoAtividadeId).icone"></i>
            <span class="hora">{{ formatarHora(a.DataVencimento!) }}</span>
            <span class="tit">{{ a.Titulo }}</span>
            <span v-if="a.ResponsavelNome" class="ini" :title="'Responsável: ' + nomeCurto(a.ResponsavelNome)">{{ iniciais(a.ResponsavelNome) }}</span>
          </button>
          <button v-if="extras(d)" type="button" class="mais" :aria-expanded="estaExpandido(d)" @click.stop="alternarExpandido(d)">
            {{ estaExpandido(d) ? 'mostrar menos' : `+${extras(d)} mais` }}
          </button>
        </div>
      </div>
    </div>
  </div>
</template>

<style scoped>
.cal { display: flex; flex-direction: column; border: 1px solid var(--border); border-radius: 10px; overflow: hidden; background: var(--bg-surface); }
.cal-cab { display: grid; grid-template-columns: repeat(7, 1fr); background: var(--bg-secondary); border-bottom: 1px solid var(--border); }
.cab-dia { padding: 8px; text-align: center; font-size: 11px; font-weight: 600; color: var(--text-muted); text-transform: uppercase; letter-spacing: .04em; }
.cal-grade { display: grid; grid-template-columns: repeat(7, 1fr); }
.cel { min-height: 104px; padding: 4px 5px 6px; border-right: 1px solid var(--border); border-bottom: 1px solid var(--border); cursor: pointer; min-width: 0; outline: none; }
.cel:nth-child(7n) { border-right: 0; }
.cel:hover { background: var(--bg-elevated); }
.cel:focus-visible { box-shadow: inset 0 0 0 2px var(--accent); }
.cel.alvo { box-shadow: inset 0 0 0 2px var(--accent); background: var(--bg-elevated); }
.cel.fora { background: var(--bg-secondary); }
.cel.fora .num { opacity: .45; }
.num { display: flex; justify-content: flex-end; font-size: 12px; color: var(--text-secondary); margin-bottom: 3px; }
.cel.hoje .num span { background: var(--accent); color: #000; font-weight: 700; border-radius: 50%; min-width: 22px; height: 22px; display: inline-flex; align-items: center; justify-content: center; }
.semana .cel { min-height: 420px; }
.chips { display: flex; flex-direction: column; gap: 3px; }
.chip {
  display: flex; align-items: center; gap: 4px; width: 100%; padding: 2px 6px; font-size: 11px;
  border: 0; border-left: 3px solid var(--cor); border-radius: 4px; cursor: pointer; text-align: left;
  background: color-mix(in srgb, var(--cor) 18%, transparent); color: var(--text-primary); min-width: 0;
}
.chip[draggable="true"] { cursor: grab; }
.chip:hover { background: color-mix(in srgb, var(--cor) 32%, transparent); }
.chip .mdi { color: var(--cor); font-size: 13px; flex-shrink: 0; }
.chip .hora { color: var(--text-secondary); flex-shrink: 0; }
.chip .tit { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.chip .ini { margin-left: auto; flex-shrink: 0; font-size: 9px; font-weight: 700; color: var(--text-secondary); background: var(--bg-elevated); border-radius: 8px; padding: 0 4px; }
.chip.feita { opacity: .55; }
.chip.feita .tit { text-decoration: line-through; }
.chip.atrasada { background: var(--danger-soft); }
.chip.atrasada:hover { background: color-mix(in srgb, var(--danger) 28%, transparent); }
.chip.atrasada .hora { color: var(--danger); font-weight: 600; }
.mais { align-self: flex-start; border: 0; background: none; font-size: 11px; color: var(--accent); padding: 1px 4px; border-radius: 4px; cursor: pointer; }
.mais:hover { background: var(--bg-elevated); text-decoration: underline; }

.agenda { display: flex; flex-direction: column; gap: 6px; padding: 14px; }
.agenda-vazio { font-size: 13px; color: var(--text-muted); padding: 8px 0; }
.ag-linha { display: flex; align-items: center; gap: 12px; }
.ag-hora { width: 52px; flex-shrink: 0; font-size: 12px; font-weight: 600; color: var(--text-secondary); text-align: right; }
.ag-hora.atrasada { color: var(--danger); }
.dia .chip { font-size: 13px; padding: 7px 10px; gap: 8px; }
.dia .chip .vinc { color: var(--text-muted); font-size: 12px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.ag-grupo { margin: 10px 0 2px; font-size: 11px; font-weight: 600; text-transform: uppercase; letter-spacing: .04em; color: var(--text-muted); }
.ag-novo { align-self: flex-start; margin-top: 8px; padding: 6px 12px; border: 1px dashed var(--border); border-radius: 8px; background: none; color: var(--text-secondary); font-size: 12px; cursor: pointer; }
.ag-novo:hover { border-color: var(--accent); color: var(--accent); }
</style>
