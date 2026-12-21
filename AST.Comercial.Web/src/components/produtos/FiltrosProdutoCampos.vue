<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { carregarFiltrosProduto, type FiltroProduto } from '@/composables/useFiltrosProduto'

/**
 * Filtros por campos personalizados de produto marcados "Usar como filtro de produto". O valor (v-model) é a lista de
 * filtros no formato do servidor ("campoId:valor"), pronta para a consulta de produtos (parâmetro repetido `campo`).
 */
defineProps<{ rotulo?: string }>()
const modelo = defineModel<string[]>({ default: () => [] })

const filtros = ref<FiltroProduto[]>([])
const valores = ref<Record<number, string>>({})

onMounted(async () => {
  try { filtros.value = await carregarFiltrosProduto() } catch { filtros.value = [] }
})

function mudou(f: FiltroProduto, v: string) {
  valores.value = { ...valores.value, [f.id]: v }
  modelo.value = filtros.value
    .map((x) => ({ id: x.id, valor: (valores.value[x.id] ?? '').trim() }))
    .filter((x) => x.valor !== '')
    .map((x) => `${x.id}:${x.valor}`)
}
const digitou = (f: FiltroProduto, ev: Event) => mudou(f, (ev.target as HTMLInputElement).value)
const escolheu = (f: FiltroProduto, ev: Event) => mudou(f, (ev.target as HTMLSelectElement).value)
function limpar() { valores.value = {}; modelo.value = [] }
</script>

<template>
  <div v-if="filtros.length" class="fpc" role="group" :aria-label="rotulo ?? 'Filtros de produto'">
    <label v-for="f in filtros" :key="f.id" class="fpc-campo">
      <span>{{ f.nome }}</span>
      <select v-if="f.opcoes" :value="valores[f.id] ?? ''" @change="escolheu(f, $event)">
        <option value="">Todos</option>
        <option v-for="o in f.opcoes" :key="o.valor" :value="o.valor">{{ o.rotulo }}</option>
      </select>
      <input v-else type="text" :value="valores[f.id] ?? ''" :inputmode="f.numerico ? 'decimal' : 'text'" placeholder="Todos" @change="digitou(f, $event)" />
    </label>
    <button v-if="modelo.length" type="button" class="fpc-limpar" @click="limpar"><i class="mdi mdi-close" aria-hidden="true"></i> Limpar filtros</button>
  </div>
</template>

<style scoped>
.fpc { display: flex; flex-wrap: wrap; align-items: flex-end; gap: 10px; }
.fpc-campo { display: flex; flex-direction: column; gap: 3px; font-size: 11px; text-transform: uppercase; letter-spacing: .5px; color: var(--text-muted); }
.fpc-campo select, .fpc-campo input { min-width: 140px; padding: 6px 8px; background: var(--bg-primary); border: 1px solid var(--border); border-radius: 8px; color: var(--text-primary); font-size: 13px; text-transform: none; letter-spacing: 0; }
.fpc-campo select:focus, .fpc-campo input:focus { outline: none; border-color: var(--accent); }
.fpc-limpar { padding: 6px 10px; border: 1px solid var(--border); border-radius: 8px; background: transparent; color: var(--text-secondary); font-size: 12px; cursor: pointer; }
.fpc-limpar:hover { color: var(--text-primary); background: var(--bg-elevated); }
</style>
