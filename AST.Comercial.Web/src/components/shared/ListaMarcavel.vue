<script setup lang="ts">
// Lista de caixas de marcação com busca (escolha de vários itens: usuários, equipes, perfis, funis...).
import { computed, ref } from 'vue'
import { normalizar } from './formulaTexto'

export interface ItemMarcavel { id: number; nome: string }

const props = defineProps<{ itens: ItemMarcavel[]; modelValue: number[]; rotulo: string; vazio?: string }>()
const emit = defineEmits<{ 'update:modelValue': [ids: number[]] }>()

const busca = ref('')
const visiveis = computed(() => {
  const q = normalizar(busca.value.trim())
  return q ? props.itens.filter((i) => normalizar(i.nome).includes(q)) : props.itens
})
const marcados = computed(() => new Set(props.modelValue))

function alternar(id: number, marcado: boolean) {
  const resto = props.modelValue.filter((x) => x !== id)
  emit('update:modelValue', marcado ? [...resto, id] : resto)
}
</script>

<template>
  <fieldset class="lm">
    <legend>{{ rotulo }} <small v-if="modelValue.length">({{ modelValue.length }})</small></legend>
    <input v-if="itens.length > 6" v-model="busca" type="search" class="lm-busca" :aria-label="`Buscar em ${rotulo}`" placeholder="Buscar..." />
    <p v-if="!itens.length" class="lm-vazio">{{ vazio ?? 'Nenhum item cadastrado.' }}</p>
    <ul v-else class="lm-lista">
      <li v-for="i in visiveis" :key="i.id">
        <label>
          <input type="checkbox" :checked="marcados.has(i.id)" @change="alternar(i.id, ($event.target as HTMLInputElement).checked)" />
          <span>{{ i.nome }}</span>
        </label>
      </li>
      <li v-if="!visiveis.length" class="lm-vazio">Nada encontrado.</li>
    </ul>
  </fieldset>
</template>

<style scoped>
.lm { border: 1px solid var(--border); border-radius: 8px; padding: 8px 10px 10px; margin: 0; min-width: 0; }
.lm legend { padding: 0 4px; font-size: 12px; font-weight: 600; color: var(--text-secondary); }
.lm legend small { font-weight: 500; }
.lm-busca { width: 100%; margin: 4px 0 6px; padding: 6px 9px; border: 1px solid var(--border); border-radius: 6px; background: var(--bg-primary); color: var(--text-primary); font-size: 12px; }
.lm-lista { list-style: none; margin: 0; padding: 0; max-height: 168px; overflow-y: auto; display: flex; flex-direction: column; gap: 2px; }
.lm-lista label { display: flex; align-items: center; gap: 8px; padding: 4px 2px; font-size: 13px; color: var(--text-primary); cursor: pointer; }
.lm-vazio { margin: 4px 0 0; font-size: 12px; color: var(--text-secondary); }
</style>
