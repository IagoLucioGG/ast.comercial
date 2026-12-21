<script setup lang="ts">
// Interruptor acessível (role="switch"): um checkbox nativo com a aparência de interruptor.
// Dê o nome por aria-label ou por um <label for> / aria-labelledby apontando para o id.
defineProps<{ modelValue: boolean; disabled?: boolean; id?: string; ariaLabel?: string; ariaDescribedby?: string }>()
const emit = defineEmits<{ 'update:modelValue': [valor: boolean] }>()
</script>

<template>
  <label class="ui-sw">
    <input
      :id="id" type="checkbox" role="switch" :checked="modelValue" :aria-checked="modelValue" :disabled="disabled"
      :aria-label="ariaLabel" :aria-describedby="ariaDescribedby"
      @change="emit('update:modelValue', ($event.target as HTMLInputElement).checked)"
    />
    <span aria-hidden="true"></span>
  </label>
</template>

<style scoped>
.ui-sw { position: relative; display: inline-block; width: 42px; height: 24px; flex-shrink: 0; cursor: pointer }
.ui-sw input { opacity: 0; width: 100%; height: 100%; margin: 0; position: absolute; inset: 0; cursor: inherit }
.ui-sw span { position: absolute; inset: 0; background: var(--bg-elevated); border: 1px solid var(--border); border-radius: 24px; transition: .2s; pointer-events: none }
.ui-sw span::before { content: ''; position: absolute; height: 18px; width: 18px; left: 2px; bottom: 2px; background: var(--text-muted); border-radius: 50%; transition: .2s }
.ui-sw input:checked + span { background: var(--accent); border-color: var(--accent) }
.ui-sw input:checked + span::before { transform: translateX(18px); background: #000 }
.ui-sw input:focus-visible + span { outline: 2px solid var(--accent); outline-offset: 2px }
.ui-sw input:disabled + span { opacity: .5 }
.ui-sw input:disabled { cursor: not-allowed }
</style>
