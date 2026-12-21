<script setup lang="ts">
// "Para quem vale" de uma permissão do campo (visível para, editável por, obrigatório para):
// todos ou só os usuários, equipes e perfis escolhidos. Listas vazias = todos.
import { computed, ref, watch } from 'vue'
import ListaMarcavel, { type ItemMarcavel } from '@/components/shared/ListaMarcavel.vue'

export interface Quem { usuarios: number[]; equipes: number[]; perfis: number[] }

const props = defineProps<{
  modelValue: Quem
  rotulo: string
  /** Texto quando vale para todos. */
  todos: string
  usuarios: ItemMarcavel[]
  equipes: ItemMarcavel[]
  perfis: ItemMarcavel[]
}>()
const emit = defineEmits<{ 'update:modelValue': [v: Quem] }>()

const temLista = computed(() => props.modelValue.usuarios.length + props.modelValue.equipes.length + props.modelValue.perfis.length > 0)
const alguns = ref(temLista.value)
watch(temLista, (t) => { if (t) alguns.value = true })

function escolherTodos() {
  alguns.value = false
  emit('update:modelValue', { usuarios: [], equipes: [], perfis: [] })
}
function atualizar(parte: keyof Quem, ids: number[]) {
  emit('update:modelValue', { ...props.modelValue, [parte]: ids })
}
const nome = `qc-${Math.random().toString(36).slice(2, 8)}`
</script>

<template>
  <fieldset class="qc">
    <legend>{{ rotulo }}</legend>
    <label class="qc-op"><input type="radio" :name="nome" :checked="!alguns" @change="escolherTodos" /> {{ todos }}</label>
    <label class="qc-op"><input type="radio" :name="nome" :checked="alguns" @change="alguns = true" /> Só usuários, equipes ou perfis escolhidos</label>
    <template v-if="alguns">
      <p v-if="!temLista" class="qc-aviso">Marque ao menos um item; enquanto nada estiver marcado, vale para todos.</p>
      <div class="qc-listas">
        <ListaMarcavel :model-value="modelValue.usuarios" :rotulo="`${rotulo}: usuários`" :itens="usuarios" @update:model-value="atualizar('usuarios', $event)" />
        <ListaMarcavel :model-value="modelValue.equipes" :rotulo="`${rotulo}: equipes`" :itens="equipes" vazio="Nenhuma equipe cadastrada." @update:model-value="atualizar('equipes', $event)" />
        <ListaMarcavel :model-value="modelValue.perfis" :rotulo="`${rotulo}: perfis`" :itens="perfis" @update:model-value="atualizar('perfis', $event)" />
      </div>
    </template>
  </fieldset>
</template>

<style scoped>
.qc { border: 0; margin: 10px 0 0; padding: 0; min-width: 0; display: flex; flex-direction: column; gap: 6px; }
.qc legend { padding: 0; margin-bottom: 4px; font-size: 13px; font-weight: 600; color: var(--text-primary); }
.qc-op { display: flex; align-items: center; gap: 8px; font-size: 13px; color: var(--text-secondary); cursor: pointer; }
.qc-aviso { margin: 2px 0; font-size: 12px; color: var(--warning, #f59e0b); }
.qc-listas { display: grid; grid-template-columns: repeat(auto-fit, minmax(170px, 1fr)); gap: 8px; }
</style>
