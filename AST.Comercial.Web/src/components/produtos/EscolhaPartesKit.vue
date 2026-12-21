<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import UiModal from '@/components/ui/UiModal.vue'
import { escolhaInicial, validarEscolha, type Kit, type ParteKit } from '@/composables/useKitProduto'

/** Escolha das partes de um kit ao adicioná-lo ao negócio ou à proposta (respeita "apenas um" e as partes opcionais). */
const props = defineProps<{
  modelValue: boolean
  produtoNome: string
  kit: Kit | null
  /** Partes já escolhidas (edição); vazio = padrão do kit. */
  atuais?: number[]
  salvando?: boolean
  /** Símbolo da moeda, para o preço de tabela de cada parte. */
  simbolo?: string
}>()
const emit = defineEmits<{ 'update:modelValue': [v: boolean]; confirmar: [ids: number[]] }>()

const marcadas = ref<Set<number>>(new Set())
const erro = ref('')

watch(() => [props.modelValue, props.kit] as const, ([aberto, kit]) => {
  if (!aberto || !kit) return
  marcadas.value = new Set(props.atuais?.length ? props.atuais : escolhaInicial(kit))
  erro.value = ''
}, { immediate: true })

interface Bloco { chave: string; titulo: string; apenasUm: boolean; partes: ParteKit[] }
const blocos = computed<Bloco[]>(() => {
  const kit = props.kit
  if (!kit) return []
  const r: Bloco[] = []
  const soltas = kit.partes.filter((p) => p.grupoId == null)
  if (soltas.length) r.push({ chave: 'soltas', titulo: 'Itens do kit', apenasUm: false, partes: soltas })
  for (const g of [...kit.grupos].sort((a, b) => a.ordem - b.ordem))
    r.push({ chave: `g${g.id}`, titulo: g.apenasUm ? `${g.nome} (escolha uma)` : g.nome, apenasUm: g.apenasUm, partes: kit.partes.filter((p) => p.grupoId === g.id) })
  return r
})

const dinheiro = (n: number) => `${props.simbolo ? `${props.simbolo} ` : ''}${n.toLocaleString('pt-BR', { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`
const qtd = (n: number) => n.toLocaleString('pt-BR', { maximumFractionDigits: 4 })

/** Parte fixa (não opcional, fora de "apenas um"): entra sempre. */
const fixa = (b: Bloco, p: ParteKit) => !b.apenasUm && !p.opcional

function alternar(p: ParteKit, ligado: boolean) {
  const novo = new Set(marcadas.value)
  if (ligado) novo.add(p.id)
  else novo.delete(p.id)
  marcadas.value = novo
  erro.value = ''
}
function escolherUma(b: Bloco, p: ParteKit) {
  const novo = new Set(marcadas.value)
  for (const x of b.partes) novo.delete(x.id)
  novo.add(p.id)
  marcadas.value = novo
  erro.value = ''
}

function confirmar() {
  if (!props.kit) return
  const ids = [...marcadas.value]
  const problema = validarEscolha(props.kit, ids)
  if (problema) { erro.value = problema; return }
  emit('confirmar', ids)
}
</script>

<template>
  <UiModal :model-value="modelValue" :titulo="`Partes de ${produtoNome}`" largura="520px" @update:model-value="emit('update:modelValue', $event)">
    <div v-if="kit" class="ek">
      <section v-for="b in blocos" :key="b.chave" class="ek-bloco" :aria-label="b.titulo">
        <h3>{{ b.titulo }}</h3>
        <ul>
          <li v-for="p in b.partes" :key="p.id">
            <label v-if="b.apenasUm" class="ek-linha">
              <input type="radio" :name="`ek-${b.chave}`" :checked="marcadas.has(p.id)" @change="escolherUma(b, p)" />
              <span class="ek-nome">{{ qtd(p.quantidade) }}× {{ p.nome }}</span>
              <small>{{ dinheiro(p.preco) }}</small>
            </label>
            <label v-else class="ek-linha">
              <input type="checkbox" :checked="fixa(b, p) || marcadas.has(p.id)" :disabled="fixa(b, p)" @change="alternar(p, ($event.target as HTMLInputElement).checked)" />
              <span class="ek-nome">{{ qtd(p.quantidade) }}× {{ p.nome }}</span>
              <small v-if="p.opcional" class="ek-opc">opcional</small>
              <small>{{ dinheiro(p.preco) }}</small>
            </label>
          </li>
        </ul>
      </section>
      <p v-if="kit.precoPelasPartes" class="ek-dica">O preço do kit é a soma das partes escolhidas.</p>
      <p v-if="erro" class="ek-erro" role="alert">{{ erro }}</p>
    </div>
    <template #rodape>
      <button type="button" class="ek-btn" @click="emit('update:modelValue', false)">Cancelar</button>
      <button type="button" class="ek-btn ek-prim" :disabled="salvando || !kit" @click="confirmar">
        <i class="mdi" :class="salvando ? 'mdi-loading mdi-spin' : 'mdi-check'" aria-hidden="true"></i> Confirmar
      </button>
    </template>
  </UiModal>
</template>

<style scoped>
.ek { display: flex; flex-direction: column; gap: 14px; }
.ek-bloco h3 { margin: 0 0 6px; font-size: 12px; text-transform: uppercase; letter-spacing: .5px; color: var(--text-muted); }
.ek-bloco ul { list-style: none; margin: 0; padding: 0; display: flex; flex-direction: column; gap: 4px; }
.ek-linha { display: flex; align-items: center; gap: 8px; padding: 6px 8px; border: 1px solid var(--border); border-radius: 8px; font-size: 13px; color: var(--text-primary); cursor: pointer; }
.ek-linha:hover { border-color: var(--accent); }
.ek-nome { flex: 1; min-width: 0; overflow-wrap: anywhere; }
.ek-linha small { color: var(--text-muted); white-space: nowrap; }
.ek-opc { border: 1px solid var(--border); border-radius: 10px; padding: 0 6px; }
.ek-dica { margin: 0; font-size: 12px; color: var(--text-muted); }
.ek-erro { margin: 0; font-size: 12px; color: var(--danger); }
.ek-btn { padding: 7px 14px; border: 1px solid var(--border); border-radius: 8px; background: var(--bg-primary); color: var(--text-secondary); font-size: 13px; cursor: pointer; display: inline-flex; align-items: center; gap: 6px; }
.ek-btn:hover:not(:disabled) { background: var(--bg-elevated); color: var(--text-primary); }
.ek-btn:disabled { opacity: .6; cursor: default; }
.ek-prim { background: var(--accent); border-color: var(--accent); color: #000; font-weight: 600; }
</style>
