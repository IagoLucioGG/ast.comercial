<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import UiModal from '@/components/ui/UiModal.vue'
import { formatarValorMoeda } from '@/composables/useEntidadeDetalhe'
import { rotuloParte, type ParteItem } from '@/composables/useKitProduto'

/**
 * Janela do item recém-adicionado ao negócio (opção do funil "Abrir a janela do produto ao adicionar"):
 * descrição, quantidade, preço, desconto, total e as partes do kit.
 */
const props = defineProps<{
  modelValue: boolean
  descricao: string
  quantidade: number
  preco: number
  desconto: number
  partes?: ParteItem[]
  simbolo?: string
  codigo?: string
  salvando?: boolean
}>()
const emit = defineEmits<{
  'update:modelValue': [v: boolean]
  confirmar: [valores: { descricao: string; quantidade: number; preco: number; desconto: number }]
  trocarPartes: []
}>()

const descricao = ref('')
const quantidade = ref(1)
const preco = ref(0)
const desconto = ref(0)
watch(() => props.modelValue, (aberto) => {
  if (!aberto) return
  descricao.value = props.descricao
  quantidade.value = props.quantidade
  preco.value = props.preco
  desconto.value = props.desconto
}, { immediate: true })

const num = (v: unknown, padrao = 0) => {
  const n = typeof v === 'number' ? v : Number(String(v ?? '').replace(',', '.'))
  return Number.isFinite(n) ? n : padrao
}
const total = computed(() => Math.round((num(quantidade.value, 1) * num(preco.value) * (1 - num(desconto.value) / 100) + Number.EPSILON) * 100) / 100)
const dinheiro = (n: number) => formatarValorMoeda(n, props.simbolo, props.codigo)
const invalido = computed(() => !descricao.value.trim() || num(quantidade.value, 1) <= 0 || num(desconto.value) < 0 || num(desconto.value) > 100)

function confirmar() {
  if (invalido.value) return
  emit('confirmar', { descricao: descricao.value.trim(), quantidade: num(quantidade.value, 1), preco: num(preco.value), desconto: num(desconto.value) })
}
</script>

<template>
  <UiModal :model-value="modelValue" titulo="Produto do negócio" largura="480px" @update:model-value="emit('update:modelValue', $event)">
    <form class="ji" @submit.prevent="confirmar">
      <label class="ji-campo ji-largo">
        <span>Descrição</span>
        <input v-model="descricao" type="text" maxlength="300" required />
      </label>
      <label class="ji-campo">
        <span>Quantidade</span>
        <input v-model.number="quantidade" type="number" min="0" step="any" />
      </label>
      <label class="ji-campo">
        <span>Preço unitário</span>
        <input v-model.number="preco" type="number" min="0" step="0.01" />
      </label>
      <label class="ji-campo">
        <span>Desconto (%)</span>
        <input v-model.number="desconto" type="number" min="0" max="100" step="0.01" />
      </label>
      <p class="ji-total"><span>Total</span> <strong>{{ dinheiro(total) }}</strong></p>
      <section v-if="partes?.length" class="ji-largo ji-partes" aria-label="Partes do kit">
        <h3>Partes do kit</h3>
        <ul>
          <li v-for="p in partes" :key="p.id">{{ rotuloParte(p) }}<small v-if="p.grupo"> · {{ p.grupo }}</small></li>
        </ul>
        <button type="button" class="ji-btn" @click="emit('trocarPartes')"><i class="mdi mdi-pencil-outline" aria-hidden="true"></i> Trocar partes</button>
      </section>
      <div class="ji-rodape ji-largo">
        <button type="button" class="ji-btn" @click="emit('update:modelValue', false)">Fechar</button>
        <button type="submit" class="ji-btn ji-prim" :disabled="invalido || salvando">
          <i class="mdi" :class="salvando ? 'mdi-loading mdi-spin' : 'mdi-check'" aria-hidden="true"></i> Salvar
        </button>
      </div>
    </form>
  </UiModal>
</template>

<style scoped>
.ji { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 12px; }
.ji-largo { grid-column: 1 / -1; }
.ji-campo { display: flex; flex-direction: column; gap: 4px; font-size: 12px; color: var(--text-secondary); }
.ji-campo input { padding: 8px 10px; border: 1px solid var(--border); border-radius: 8px; background: var(--bg-primary); color: var(--text-primary); font-size: 13px; min-width: 0; }
.ji-campo input:focus { outline: none; border-color: var(--accent); }
.ji-total { grid-column: 1 / -1; display: flex; justify-content: space-between; align-items: baseline; margin: 0; font-size: 13px; color: var(--text-secondary); }
.ji-total strong { font-size: 18px; color: var(--accent); }
.ji-partes h3 { margin: 0 0 6px; font-size: 12px; text-transform: uppercase; letter-spacing: .5px; color: var(--text-muted); }
.ji-partes ul { list-style: none; margin: 0 0 8px; padding: 0; font-size: 13px; color: var(--text-primary); display: flex; flex-direction: column; gap: 2px; }
.ji-partes small { color: var(--text-muted); }
.ji-rodape { display: flex; justify-content: flex-end; gap: 8px; }
.ji-btn { display: inline-flex; align-items: center; gap: 6px; padding: 8px 14px; border: 1px solid var(--border); border-radius: 8px; background: var(--bg-primary); color: var(--text-secondary); font-size: 13px; font-weight: 600; cursor: pointer; }
.ji-btn:hover:not(:disabled) { background: var(--bg-elevated); color: var(--text-primary); }
.ji-btn:disabled { opacity: .5; cursor: not-allowed; }
.ji-prim { background: var(--accent); border-color: var(--accent); color: #000; }
.ji-prim:hover:not(:disabled) { background: var(--accent-hover); color: #000; }
@media (max-width: 520px) { .ji { grid-template-columns: 1fr; } }
</style>
