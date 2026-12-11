<script setup lang="ts">
import { computed, useId } from 'vue'
import type { CampoDef } from '@/composables/useValoresCampo'

/** Um campo do formulário dinâmico: campo do sistema (texto) ou campo personalizado (conforme o tipo). */
export interface CampoDoFormularioDados {
  Id: number
  NomeCampoFixo: string | null
  CampoId?: number | null
  Rotulo: string | null
  Placeholder: string | null
  Dica: string | null
  Obrigatorio: boolean
  SomenteLeitura: boolean
}

const props = defineProps<{ campo: CampoDoFormularioDados; def?: CampoDef; modelValue: unknown }>()
const emit = defineEmits<{ 'update:modelValue': [valor: unknown] }>()

const rotulo = computed(() => props.campo.Rotulo || props.def?.Nome || props.campo.NomeCampoFixo || '')
const tipo = computed(() => props.def?.Tipo ?? 'Texto')
const obrigatorio = computed(() => props.campo.Obrigatorio || !!props.def?.Obrigatorio)

const tipoInput = computed(() => {
  switch (tipo.value) {
    case 'Numero': case 'Decimal': case 'Moeda': case 'Percentagem': return 'number'
    case 'Data': return 'date'
    case 'DataHora': return 'datetime-local'
    case 'Email': return 'email'
    case 'Telefone': return 'tel'
    default: return 'text'
  }
})

function atualizar(valor: unknown) { emit('update:modelValue', valor) }

// Liga o rótulo ao controle (leitor de tela e clique no rótulo).
const idControle = `cf-${useId()}`
</script>

<template>
  <div class="cf-campo">
    <label :for="tipo === 'Booleano' ? undefined : idControle" :class="{ obrig: obrigatorio }">{{ rotulo }}</label>

    <textarea
      v-if="tipo === 'TextoLongo' || tipo === 'Html'" :id="idControle" rows="3" :value="(modelValue as string) ?? ''"
      :placeholder="campo.Placeholder || rotulo" :disabled="campo.SomenteLeitura"
      @input="atualizar(($event.target as HTMLTextAreaElement).value)"
    ></textarea>

    <select
      v-else-if="tipo === 'Lista'" :id="idControle" :value="modelValue ?? ''" :disabled="campo.SomenteLeitura"
      @change="atualizar(($event.target as HTMLSelectElement).value === '' ? null : Number(($event.target as HTMLSelectElement).value))"
    >
      <option value="">Selecione</option>
      <option v-for="o in def?.Opcoes ?? []" :key="o.Id" :value="o.Id">{{ o.Rotulo }}</option>
    </select>

    <label v-else-if="tipo === 'Booleano'" class="cf-check">
      <input type="checkbox" :aria-label="rotulo" :checked="modelValue === true" :disabled="campo.SomenteLeitura" @change="atualizar(($event.target as HTMLInputElement).checked)" />
      <span>Sim</span>
    </label>

    <input
      v-else :id="idControle" :type="tipoInput" :step="tipoInput === 'number' && tipo !== 'Numero' ? '0.01' : undefined"
      :value="(modelValue as string | number) ?? ''" :placeholder="campo.Placeholder || rotulo"
      :maxlength="def?.TamanhoMaximo ?? undefined" :disabled="campo.SomenteLeitura" :required="obrigatorio"
      @input="atualizar(($event.target as HTMLInputElement).value)"
    />
    <small v-if="campo.Dica" class="cf-dica">{{ campo.Dica }}</small>
  </div>
</template>

<style scoped>
.cf-campo { display: flex; flex-direction: column; gap: 5px; }
.cf-campo > label { font-size: 12px; color: var(--text-secondary); }
.cf-campo > label.obrig::after { content: ' *'; color: var(--danger); }
.cf-campo input:not([type='checkbox']), .cf-campo select, .cf-campo textarea {
  padding: 8px 10px; background: var(--bg-primary); border: 1px solid var(--border); border-radius: 8px;
  color: var(--text-primary); font-size: 13px; font-family: inherit;
}
.cf-campo input:focus, .cf-campo select:focus, .cf-campo textarea:focus { outline: none; border-color: var(--accent); }
.cf-check { display: inline-flex; align-items: center; gap: 8px; font-size: 13px; color: var(--text-primary); }
.cf-dica { color: var(--text-muted); font-size: 11px; }
</style>
