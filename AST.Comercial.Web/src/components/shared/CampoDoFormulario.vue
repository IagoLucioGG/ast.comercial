<script setup lang="ts">
import { computed, useId } from 'vue'
import { ehReferencia, type CampoDef } from '@/composables/useValoresCampo'
import CampoReferencia from './CampoReferencia.vue'
import UiSwitch from '@/components/ui/UiSwitch.vue'
import { aplicarMascara, exemploMascara } from '@/composables/mascaraCampo'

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
// Quem usa o componente já combina a regra fixa com o estado do servidor (fórmula e \"obrigatório para\").
const obrigatorio = computed(() => props.campo.Obrigatorio)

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

// Máscara de preenchimento (campo Texto): formata ao digitar; o servidor confere o valor de novo.
const mascara = computed(() => (tipo.value === 'Texto' ? props.def?.Mascara?.trim() || '' : ''))
function digitarComMascara(e: Event) {
  const el = e.target as HTMLInputElement
  const apagando = (e as InputEvent).inputType?.startsWith('delete') ?? false
  const formatado = aplicarMascara(mascara.value, el.value, apagando)
  if (el.value !== formatado) el.value = formatado
  atualizar(formatado)
}
const placeholder = computed(() => props.campo.Placeholder || (mascara.value ? exemploMascara(mascara.value) : undefined))
const maxlength = computed(() => (mascara.value ? [...mascara.value].length : props.def?.TamanhoMaximo ?? undefined))

// Dica: a do formulário e, na falta dela, o texto informativo do campo.
const dica = computed(() => props.campo.Dica || props.def?.Descricao || '')

const interruptor = computed(() => tipo.value === 'Booleano' && !!props.def?.ExibirComoInterruptor)

// MultiLista: lista de ids das opções marcadas.
const marcadas = computed<number[]>(() => (Array.isArray(props.modelValue) ? (props.modelValue as number[]) : []))
function alternar(id: number, marcado: boolean) {
  const atual = marcadas.value.filter((x) => x !== id)
  atualizar(marcado ? [...atual, id] : atual)
}

// Liga o rótulo ao controle (leitor de tela e clique no rótulo).
const idControle = `cf-${useId()}`
const idDica = `${idControle}-dica`
const descritoPor = computed(() => (dica.value ? idDica : undefined))
</script>

<template>
  <div class="cf-campo">
    <label v-if="tipo !== 'MultiLista'" :for="tipo === 'Booleano' && !interruptor ? undefined : idControle" :class="{ obrig: obrigatorio }">{{ rotulo }}</label>

    <textarea
      v-if="tipo === 'TextoLongo' || tipo === 'Html'" :id="idControle" rows="3" :value="(modelValue as string) ?? ''"
      :placeholder="campo.Placeholder || undefined" :disabled="campo.SomenteLeitura" :aria-describedby="descritoPor"
      @input="atualizar(($event.target as HTMLTextAreaElement).value)"
    ></textarea>

    <select
      v-else-if="tipo === 'Lista'" :id="idControle" :value="modelValue ?? ''" :disabled="campo.SomenteLeitura" :aria-describedby="descritoPor"
      @change="atualizar(($event.target as HTMLSelectElement).value === '' ? null : Number(($event.target as HTMLSelectElement).value))"
    >
      <option value="">Selecione</option>
      <option v-for="o in def?.Opcoes ?? []" :key="o.Id" :value="o.Id">{{ o.Rotulo }}</option>
    </select>

    <fieldset v-else-if="tipo === 'MultiLista'" class="cf-multi" :disabled="campo.SomenteLeitura" :aria-describedby="descritoPor">
      <legend :class="{ obrig: obrigatorio }">{{ rotulo }}</legend>
      <label v-for="o in def?.Opcoes ?? []" :key="o.Id" class="cf-check">
        <input type="checkbox" :checked="marcadas.includes(o.Id)" @change="alternar(o.Id, ($event.target as HTMLInputElement).checked)" />
        <span>{{ o.Rotulo }}</span>
      </label>
      <span v-if="!def?.Opcoes?.length" class="cf-dica">Nenhuma opção cadastrada.</span>
    </fieldset>

    <CampoReferencia v-else-if="tipo === 'Referencia'" :id-controle="idControle" :rotulo="rotulo" :entidade="def?.EntidadeReferencia"
      :model-value="ehReferencia(modelValue) ? modelValue : null" :disabled="campo.SomenteLeitura" @update:model-value="atualizar" />

    <span v-else-if="interruptor" class="cf-check">
      <UiSwitch :id="idControle" :model-value="modelValue === true" :disabled="campo.SomenteLeitura" :aria-describedby="descritoPor" @update:model-value="atualizar" />
      <span aria-hidden="true">{{ modelValue === true ? 'Sim' : 'Não' }}</span>
    </span>

    <label v-else-if="tipo === 'Booleano'" class="cf-check">
      <input type="checkbox" :aria-label="rotulo" :checked="modelValue === true" :disabled="campo.SomenteLeitura" :aria-describedby="descritoPor" @change="atualizar(($event.target as HTMLInputElement).checked)" />
      <span>Sim</span>
    </label>

    <input
      v-else :id="idControle" :type="tipoInput" :step="tipoInput === 'number' && tipo !== 'Numero' ? '0.01' : undefined"
      :value="(modelValue as string | number) ?? ''" :placeholder="placeholder"
      :maxlength="maxlength" :disabled="campo.SomenteLeitura" :required="obrigatorio" :aria-describedby="descritoPor"
      @input="mascara ? digitarComMascara($event) : atualizar(($event.target as HTMLInputElement).value)"
    />
    <small v-if="dica" :id="idDica" class="cf-dica">{{ dica }}</small>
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
.cf-multi { display: flex; flex-wrap: wrap; gap: 6px 16px; border: 0; margin: 0; padding: 0; min-width: 0; }
.cf-multi legend { width: 100%; padding: 0; margin-bottom: 4px; font-size: 12px; color: var(--text-secondary); }
.cf-multi legend.obrig::after { content: ' *'; color: var(--danger); }
</style>
