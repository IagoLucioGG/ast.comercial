<script setup lang="ts">
import { computed, ref, useId, watch } from 'vue'
import { buscarOpcoesCampo, ehMultiplo, ehReferencia, temFiltroItens, type CampoDef, type OpcaoCampoDef } from '@/composables/useValoresCampo'
import CampoReferencia from './CampoReferencia.vue'
import CampoAnexo from './CampoAnexo.vue'
import CampoMultiplosValores from './CampoMultiplosValores.vue'
import CampoRaro from './CampoRaro.vue'
import { ehTipoRaro } from '@/composables/camposRaros'
import { useIdiomaConta } from '@/composables/useIdiomaConta'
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

const props = defineProps<{
  campo: CampoDoFormularioDados; def?: CampoDef; modelValue: unknown
  /** Registro em edição (anexos e filtro de itens). Sem id = registro novo. */
  entidade?: string; registroId?: number | null
}>()
const emit = defineEmits<{ 'update:modelValue': [valor: unknown] }>()

const { rotuloDoCampo } = useIdiomaConta()
// Título no idioma da conta (quando o campo tem tradução); senão o do formulário e, por fim, o nome em pt-BR.
const rotulo = computed(() => {
  const traduzido = props.def && !props.def.Nativo ? rotuloDoCampo(props.def) : ''
  return (traduzido && traduzido !== props.def?.Nome ? traduzido : '') || props.campo.Rotulo || props.def?.Nome || props.campo.NomeCampoFixo || ''
})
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

const multiplo = computed(() => ehMultiplo(props.def))

// Opções de Lista/MultiLista: as inativas só aparecem para quem já as tem escolhidas. Com filtro de itens,
// o servidor diz quais valem para este registro (as já escolhidas continuam à vista).
const permitidasServidor = ref<Set<number> | null>(null)
const comFiltro = computed(() => temFiltroItens(props.def) && !!props.entidade)
watch(() => [props.def?.Id, comFiltro.value, props.registroId], async () => {
  permitidasServidor.value = null
  if (!comFiltro.value || !props.def || (tipo.value !== 'Lista' && tipo.value !== 'MultiLista')) return
  try {
    const r = await buscarOpcoesCampo(props.entidade!, props.registroId ?? 0, props.def.Id)
    permitidasServidor.value = new Set(r.map((x) => x.id))
  } catch { permitidasServidor.value = new Set() }
}, { immediate: true })
const escolhidas = computed(() => new Set<number>(tipo.value === 'Lista' ? (props.modelValue == null || props.modelValue === '' ? [] : [Number(props.modelValue)]) : marcadas.value))
const opcoes = computed<OpcaoCampoDef[]>(() => (props.def?.Opcoes ?? []).filter((o) =>
  escolhidas.value.has(o.Id) || (!o.Inativa && (!permitidasServidor.value || permitidasServidor.value.has(o.Id)))))

// Referência com filtro de itens: a busca vai ao servidor (que aplica o filtro).
const buscaReferencia = computed(() => (comFiltro.value && tipo.value === 'Referencia' && props.def
  ? (q: string) => buscarOpcoesCampo(props.entidade!, props.registroId ?? 0, props.def!.Id, q)
  : undefined))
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
      <option v-for="o in opcoes" :key="o.Id" :value="o.Id">{{ o.Rotulo }}{{ o.Inativa ? ' (inativa)' : '' }}</option>
    </select>

    <fieldset v-else-if="tipo === 'MultiLista'" class="cf-multi" :disabled="campo.SomenteLeitura" :aria-describedby="descritoPor">
      <legend :class="{ obrig: obrigatorio }">{{ rotulo }}</legend>
      <label v-for="o in opcoes" :key="o.Id" class="cf-check">
        <input type="checkbox" :checked="marcadas.includes(o.Id)" @change="alternar(o.Id, ($event.target as HTMLInputElement).checked)" />
        <span>{{ o.Rotulo }}{{ o.Inativa ? ' (inativa)' : '' }}</span>
      </label>
      <span v-if="!opcoes.length" class="cf-dica">Nenhuma opção cadastrada.</span>
    </fieldset>

    <CampoReferencia v-else-if="tipo === 'Referencia'" :id-controle="idControle" :rotulo="rotulo" :entidade="def?.EntidadeReferencia"
      :model-value="ehReferencia(modelValue) ? modelValue : null" :disabled="campo.SomenteLeitura" :buscar="buscaReferencia" @update:model-value="atualizar" />

    <CampoAnexo v-else-if="tipo === 'Anexo' && def" :id-controle="idControle" :rotulo="rotulo" :def="def" :model-value="modelValue"
      :entidade="entidade" :registro-id="registroId" :disabled="campo.SomenteLeitura" @update:model-value="atualizar" />

    <CampoRaro v-else-if="ehTipoRaro(tipo) && def" :id-controle="idControle" :rotulo="rotulo" :def="def" :model-value="modelValue" :entidade="entidade"
      :registro-id="registroId" :disabled="campo.SomenteLeitura" :descrito-por="descritoPor" @update:model-value="atualizar" />
    <CampoMultiplosValores v-else-if="multiplo" :id-controle="idControle" :rotulo="rotulo" :tipo-input="tipoInput" :mascara="mascara || undefined"
      :placeholder="placeholder" :maxlength="maxlength" :disabled="campo.SomenteLeitura" :descrito-por="descritoPor" :model-value="modelValue"
      @update:model-value="atualizar" />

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
