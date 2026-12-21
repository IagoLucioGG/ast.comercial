<script setup lang="ts">
// Campo com vários valores (texto, e-mail, telefone ou número): uma linha por valor, com adicionar e remover.
// O servidor confere cada valor (máscara, tipo, limites) e tira os repetidos.
import { computed } from 'vue'
import { aplicarMascara } from '@/composables/mascaraCampo'

const props = defineProps<{
  modelValue: unknown
  rotulo: string
  tipoInput: string
  mascara?: string
  placeholder?: string
  maxlength?: number
  disabled?: boolean
  idControle?: string
  descritoPor?: string
}>()
const emit = defineEmits<{ 'update:modelValue': [v: (string | number)[]] }>()

/** Sempre ao menos uma linha para digitar. */
const linhas = computed<(string | number)[]>(() => {
  const v = props.modelValue
  const lista = Array.isArray(v) ? (v as (string | number)[]) : v === null || v === undefined || v === '' ? [] : [v as string | number]
  return lista.length ? lista : ['']
})

function mudar(i: number, e: Event) {
  const el = e.target as HTMLInputElement
  let valor = el.value
  if (props.mascara) {
    const apagando = (e as InputEvent).inputType?.startsWith('delete') ?? false
    valor = aplicarMascara(props.mascara, valor, apagando)
    if (el.value !== valor) el.value = valor
  }
  const nova = [...linhas.value]
  nova[i] = valor
  emit('update:modelValue', nova.filter((x, j) => j === i || String(x).trim() !== ''))
}
function adicionar() { emit('update:modelValue', [...linhas.value.filter((x) => String(x).trim() !== ''), '']) }
function remover(i: number) { emit('update:modelValue', linhas.value.filter((_, j) => j !== i)) }
</script>

<template>
  <div class="cmv" role="group" :aria-label="rotulo" :aria-describedby="descritoPor">
    <div v-for="(v, i) in linhas" :key="i" class="cmv-linha">
      <input :id="i === 0 ? idControle : undefined" :type="tipoInput" :value="v" :placeholder="placeholder" :maxlength="maxlength"
        :disabled="disabled" :aria-label="`${rotulo} ${i + 1}`" @input="mudar(i, $event)" />
      <button v-if="!disabled && (linhas.length > 1 || String(v) !== '')" type="button" class="cmv-btn" :aria-label="`Remover ${rotulo} ${i + 1}`" @click="remover(i)">
        <i class="mdi mdi-close" aria-hidden="true"></i>
      </button>
    </div>
    <button v-if="!disabled" type="button" class="cmv-mais" @click="adicionar"><i class="mdi mdi-plus" aria-hidden="true"></i> Adicionar valor</button>
  </div>
</template>

<style scoped>
.cmv { display: flex; flex-direction: column; gap: 6px; }
.cmv-linha { display: flex; gap: 4px; align-items: center; }
.cmv-linha input { flex: 1; min-width: 0; padding: 8px 10px; background: var(--bg-primary); border: 1px solid var(--border); border-radius: 8px; color: var(--text-primary); font-size: 13px; font-family: inherit; }
.cmv-linha input:focus { outline: none; border-color: var(--accent); }
.cmv-btn { width: 28px; height: 28px; border: 1px solid var(--border); border-radius: 6px; background: var(--bg-surface); color: var(--text-muted); cursor: pointer; }
.cmv-btn:hover { color: var(--danger); border-color: var(--danger); }
.cmv-mais { align-self: flex-start; border: 0; background: none; padding: 0; color: var(--accent); font-size: 12px; cursor: pointer; display: inline-flex; align-items: center; gap: 4px; }
.cmv-mais:hover { text-decoration: underline; }
</style>
