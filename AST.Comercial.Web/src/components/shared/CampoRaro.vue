<script setup lang="ts">
// Campos Duração, Cor, Data relativa, Consentimento e Assinatura (controle de edição e leitura).
// Duração e cor só emitem o valor. Consentimento e assinatura gravam na hora num registro que já existe (como o Anexo)
// e, no cadastro novo, guardam a escolha na tela até o registro ser criado.
import { computed, onBeforeUnmount, ref, watch } from 'vue'
import { apiRequest, apiUrlDoArquivo } from '@/services/api'
import { rotaAssinatura, rotaConsentimento, type CampoDef } from '@/composables/useValoresCampo'
import {
  BASE_CRIACAO, corDoTextoSobre, descreverDataRelativa, ehAssinatura, ehAssinaturaPendente, ehConsentimento, formatarDuracao, lerDuracao,
  normalizarCor, resumirConsentimento, type ConsentimentoValor, type UnidadeRelativa,
} from '@/composables/camposRaros'
import AssinaturaPad from '@/components/propostas/AssinaturaPad.vue'
import { useToast } from '@/composables/useToast'

const props = defineProps<{
  def: CampoDef
  modelValue: unknown
  rotulo: string
  entidade?: string
  registroId?: number | null
  idControle?: string
  disabled?: boolean
  /** Só leitura (aba Dados fora da edição). */
  leitura?: boolean
  descritoPor?: string
}>()
const emit = defineEmits<{ 'update:modelValue': [valor: unknown] }>()
const toast = useToast()
const tipo = computed(() => props.def.Tipo)
const somenteVer = computed(() => !!props.leitura || !!props.disabled)
const quando = (iso: string | null | undefined) => (iso ? new Date(iso).toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'short' }) : '')

// ---- Duração: o texto digitado vale até sair do campo; o valor emitido são os minutos.
const textoDuracao = ref('')
const erroDuracao = ref('')
watch(() => props.modelValue, (v) => { if (tipo.value === 'Duracao' && lerDuracao(textoDuracao.value) !== (typeof v === 'number' ? v : null)) textoDuracao.value = typeof v === 'number' ? formatarDuracao(v) : '' }, { immediate: true })
function digitarDuracao(e: Event) {
  textoDuracao.value = (e.target as HTMLInputElement).value
  const vazio = !textoDuracao.value.trim()
  const minutos = lerDuracao(textoDuracao.value)
  erroDuracao.value = vazio || minutos !== null ? '' : 'Use o formato 1h30, 1:30 ou o total em minutos.'
  emit('update:modelValue', minutos)
}
function sairDuracao() {
  const minutos = lerDuracao(textoDuracao.value)
  if (minutos !== null) textoDuracao.value = formatarDuracao(minutos)
}

// ---- Cor
const cor = computed(() => normalizarCor(typeof props.modelValue === 'string' ? props.modelValue : null))
const textoCor = ref('')
watch(cor, (c) => { if (normalizarCor(textoCor.value) !== c) textoCor.value = c ?? '' }, { immediate: true })
function digitarCor(e: Event) {
  textoCor.value = (e.target as HTMLInputElement).value
  const c = normalizarCor(textoCor.value)
  if (c) emit('update:modelValue', c)
  else if (!textoCor.value.trim()) emit('update:modelValue', null)
}
const corInvalida = computed(() => !!textoCor.value.trim() && !normalizarCor(textoCor.value))

// ---- Data relativa (calculada pelo servidor)
const dataRelativa = computed(() => (typeof props.modelValue === 'string' ? props.modelValue.slice(0, 10) : ''))
const descricaoRelativa = computed(() => descreverDataRelativa({
  base: props.def.DataRelativaBase || BASE_CRIACAO, quantidade: props.def.DataRelativaQuantidade ?? 0, unidade: (props.def.DataRelativaUnidade as UnidadeRelativa) || 'dias',
}))

// ---- Consentimento
const consentimento = computed<ConsentimentoValor | null>(() => (ehConsentimento(props.modelValue) ? props.modelValue : null))
const termoVigente = computed(() => (props.def.ConsentimentoVersao ?? 1))
/** Aceito na versão atual do termo (aceite de versão antiga pede um aceite novo). */
const aceitoVigente = computed(() => consentimento.value?.aceito === true && (consentimento.value.versao ?? 0) === termoVigente.value)
const marcado = computed(() => (typeof props.modelValue === 'boolean' ? props.modelValue : aceitoVigente.value))
const termoAtualizado = computed(() => consentimento.value?.aceito === true && !aceitoVigente.value)
const podeRevogar = computed(() => consentimento.value?.aceito === true && !!props.registroId && !!props.entidade && !somenteVer.value)
const revogando = ref(false)
const historico = ref<{ id: number; evento: string; dataHora: string; versaoTermo: number; origem: string; usuarioNome: string | null; motivo: string | null }[] | null>(null)
async function revogar() {
  if (!props.registroId || !props.entidade) return
  if (!confirm(`Revogar o consentimento "${props.rotulo}"? A revogação fica registrada com data e usuário.`)) return
  const motivo = window.prompt('Motivo da revogação (opcional):') ?? undefined
  if (motivo === undefined) return
  revogando.value = true
  try {
    const novo = await apiRequest<ConsentimentoValor>('POST', `${rotaConsentimento(props.entidade, props.registroId, props.def.Id)}/revogar`, { motivo: motivo.trim() || null })
    emit('update:modelValue', novo)
    historico.value = null
    toast.success('Consentimento revogado.')
  } catch (e) {
    toast.error(e instanceof Error ? e.message : 'Não foi possível revogar.')
  } finally {
    revogando.value = false
  }
}
async function alternarHistorico() {
  if (historico.value) { historico.value = null; return }
  if (!props.registroId || !props.entidade) return
  try { historico.value = await apiRequest('GET', rotaConsentimento(props.entidade, props.registroId, props.def.Id)) }
  catch (e) { toast.error(e instanceof Error ? e.message : 'Não foi possível carregar o histórico.') }
}

// ---- Assinatura
const assinatura = computed(() => (ehAssinatura(props.modelValue) ? props.modelValue : null))
const pendente = computed(() => (ehAssinaturaPendente(props.modelValue) ? props.modelValue.pendente : null))
const desenho = ref<string | null>(null)
const desenhando = ref(false)
const salvandoAssinatura = ref(false)
const imagem = ref('')
function soltarImagem() { if (imagem.value) URL.revokeObjectURL(imagem.value); imagem.value = '' }
watch(() => [assinatura.value?.arquivoId, props.registroId, props.entidade, props.def.Id] as const, async ([arquivoId]) => {
  soltarImagem()
  if (tipo.value !== 'Assinatura' || !arquivoId || !props.registroId || !props.entidade) return
  try { imagem.value = await apiUrlDoArquivo(rotaAssinatura(props.entidade, props.registroId, props.def.Id)) } catch { /* sem imagem: o texto da assinatura continua à vista */ }
}, { immediate: true })
onBeforeUnmount(soltarImagem)
function aoDesenhar(v: string | null) {
  desenho.value = v
  // Cadastro novo: a imagem sobe depois que o registro for criado.
  if (!props.registroId) emit('update:modelValue', v ? { pendente: v } : null)
}
async function salvarAssinatura() {
  if (!desenho.value || !props.registroId || !props.entidade) return
  salvandoAssinatura.value = true
  try {
    const r = await apiRequest('POST', rotaAssinatura(props.entidade, props.registroId, props.def.Id), { imagem: desenho.value })
    emit('update:modelValue', r)
    desenho.value = null
    desenhando.value = false
    toast.success('Assinatura salva.')
  } catch (e) {
    toast.error(e instanceof Error ? e.message : 'Não foi possível salvar a assinatura.')
  } finally {
    salvandoAssinatura.value = false
  }
}
async function removerAssinatura() {
  if (!props.registroId || !props.entidade || !confirm('Remover a assinatura?')) return
  try {
    await apiRequest('DELETE', rotaAssinatura(props.entidade, props.registroId, props.def.Id))
    emit('update:modelValue', null)
    toast.success('Assinatura removida.')
  } catch (e) {
    toast.error(e instanceof Error ? e.message : 'Não foi possível remover a assinatura.')
  }
}
function descartarDesenho() { desenho.value = null; desenhando.value = false; if (!props.registroId) emit('update:modelValue', null) }
</script>

<template>
  <!-- Duração -->
  <template v-if="tipo === 'Duracao'">
    <span v-if="leitura" class="cr-valor">{{ typeof modelValue === 'number' ? formatarDuracao(modelValue) : '-' }}</span>
    <template v-else>
      <input :id="idControle" type="text" inputmode="text" autocomplete="off" placeholder="Ex.: 1h30" :value="textoDuracao" :disabled="disabled"
        :aria-invalid="!!erroDuracao" :aria-describedby="descritoPor" @input="digitarDuracao" @blur="sairDuracao" />
      <small v-if="erroDuracao" class="cr-erro" role="alert">{{ erroDuracao }}</small>
    </template>
  </template>

  <!-- Cor -->
  <template v-else-if="tipo === 'Cor'">
    <span v-if="leitura" class="cr-valor">
      <template v-if="cor"><span class="cr-amostra" :style="{ background: cor, color: corDoTextoSobre(cor) }" aria-hidden="true"></span> {{ cor }}</template>
      <template v-else>-</template>
    </span>
    <div v-else class="cr-cor">
      <input type="color" :value="cor ?? '#000000'" :disabled="disabled" :aria-label="`Escolher cor de ${rotulo}`" @input="emit('update:modelValue', ($event.target as HTMLInputElement).value.toUpperCase())" />
      <input :id="idControle" type="text" maxlength="7" placeholder="#RRGGBB" :value="textoCor" :disabled="disabled" :aria-invalid="corInvalida" :aria-describedby="descritoPor" @input="digitarCor" />
      <button v-if="cor && !disabled" type="button" class="cr-link" @click="emit('update:modelValue', null)">Limpar</button>
      <small v-if="corInvalida" class="cr-erro" role="alert">Use o formato #RRGGBB.</small>
    </div>
  </template>

  <!-- Data relativa: sempre calculada -->
  <template v-else-if="tipo === 'DataRelativa'">
    <span v-if="leitura" class="cr-valor">{{ dataRelativa ? new Date(`${dataRelativa}T00:00:00`).toLocaleDateString('pt-BR') : '-' }}</span>
    <template v-else>
      <input :id="idControle" type="date" :value="dataRelativa" disabled :aria-describedby="descritoPor" />
      <small class="cr-dica"><i class="mdi mdi-function-variant" aria-hidden="true"></i> Calculada: {{ descricaoRelativa }}.</small>
    </template>
  </template>

  <!-- Consentimento -->
  <div v-else-if="tipo === 'Consentimento'" class="cr-consent">
    <template v-if="leitura">
      <span class="cr-valor">{{ resumirConsentimento(consentimento, quando) }}</span>
    </template>
    <template v-else>
      <p v-if="def.ConsentimentoTexto" class="cr-termo">{{ def.ConsentimentoTexto }}</p>
      <label class="cr-check">
        <input :id="idControle" type="checkbox" :checked="marcado" :disabled="disabled || aceitoVigente" :aria-describedby="descritoPor"
          @change="emit('update:modelValue', ($event.target as HTMLInputElement).checked)" />
        <span>Li e aceito o termo<template v-if="def.ConsentimentoVersao"> (versão {{ def.ConsentimentoVersao }})</template></span>
      </label>
      <small v-if="termoAtualizado" class="cr-aviso">O termo mudou desde o último aceite (versão {{ consentimento?.versao }}). Marque para aceitar a versão atual.</small>
      <small class="cr-dica">{{ resumirConsentimento(consentimento, quando) }}</small>
      <div v-if="registroId" class="cr-acoes">
        <button v-if="podeRevogar" type="button" class="cr-link cr-perigo" :disabled="revogando" @click="revogar">Revogar consentimento</button>
        <button v-if="consentimento" type="button" class="cr-link" @click="alternarHistorico">{{ historico ? 'Esconder histórico' : 'Ver histórico' }}</button>
      </div>
      <ul v-if="historico" class="cr-historico">
        <li v-for="h in historico" :key="h.id">
          <strong>{{ h.evento === 'Aceite' ? 'Aceite' : 'Revogação' }}</strong> em {{ quando(h.dataHora) }} · termo v{{ h.versaoTermo }} · {{ h.origem }}<template v-if="h.usuarioNome"> · {{ h.usuarioNome }}</template><template v-if="h.motivo"> · {{ h.motivo }}</template>
        </li>
      </ul>
    </template>
  </div>

  <!-- Assinatura -->
  <div v-else-if="tipo === 'Assinatura'" class="cr-assina">
    <template v-if="assinatura">
      <img v-if="imagem" :src="imagem" :alt="`Assinatura de ${assinatura.usuarioNome ?? 'usuário'}`" class="cr-imagem" />
      <small class="cr-dica">Assinado{{ assinatura.usuarioNome ? ` por ${assinatura.usuarioNome}` : '' }} em {{ quando(assinatura.assinadaEm) }}.</small>
    </template>
    <span v-else-if="leitura" class="cr-valor">-</span>
    <template v-if="!somenteVer">
      <div v-if="desenhando || pendente || !assinatura" class="cr-pad">
        <AssinaturaPad :model-value="desenho ?? pendente" @update:model-value="aoDesenhar" />
        <div class="cr-acoes">
          <button v-if="registroId" type="button" class="cr-btn" :disabled="!desenho || salvandoAssinatura" @click="salvarAssinatura">{{ salvandoAssinatura ? 'Salvando…' : 'Salvar assinatura' }}</button>
          <button v-if="assinatura" type="button" class="cr-link" @click="descartarDesenho">Cancelar</button>
          <small v-if="!registroId && pendente" class="cr-dica">A assinatura é salva junto com o cadastro.</small>
        </div>
      </div>
      <div v-else class="cr-acoes">
        <button type="button" class="cr-link" @click="desenhando = true">Assinar de novo</button>
        <button type="button" class="cr-link cr-perigo" @click="removerAssinatura">Remover</button>
      </div>
    </template>
  </div>
</template>

<style scoped>
.cr-valor { display: inline-flex; align-items: center; gap: 8px; font-size: 13px; }
.cr-amostra { display: inline-block; width: 22px; height: 22px; border-radius: 6px; border: 1px solid var(--border); }
.cr-cor { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; }
.cr-cor input[type='color'] { width: 40px; height: 34px; padding: 2px; border: 1px solid var(--border); border-radius: 8px; background: var(--bg-primary); cursor: pointer; }
.cr-cor input[type='text'] { width: 110px; }
.cr-erro { color: var(--danger); font-size: 11px; }
.cr-aviso { color: var(--warning, #b45309); font-size: 11px; }
.cr-dica { color: var(--text-muted); font-size: 11px; }
.cr-consent, .cr-assina { display: flex; flex-direction: column; gap: 6px; }
.cr-termo { margin: 0; padding: 8px 10px; background: var(--bg-secondary, var(--bg-primary)); border: 1px solid var(--border); border-radius: 8px; font-size: 12px; white-space: pre-wrap; max-height: 140px; overflow: auto; }
.cr-check { display: inline-flex; align-items: center; gap: 8px; font-size: 13px; color: var(--text-primary); }
.cr-acoes { display: flex; align-items: center; gap: 12px; flex-wrap: wrap; }
.cr-link { background: none; border: 0; padding: 0; color: var(--accent); font-size: 12px; cursor: pointer; text-decoration: underline; }
.cr-link:disabled { opacity: .5; cursor: default; }
.cr-perigo { color: var(--danger); }
.cr-btn { padding: 6px 12px; border-radius: 8px; border: 1px solid var(--accent); background: var(--accent); color: #fff; font-size: 12px; cursor: pointer; }
.cr-btn:disabled { opacity: .5; cursor: default; }
.cr-historico { margin: 0; padding-left: 18px; font-size: 12px; color: var(--text-secondary); display: flex; flex-direction: column; gap: 2px; }
.cr-imagem { max-width: 320px; max-height: 120px; background: #fff; border: 1px solid var(--border); border-radius: 8px; padding: 4px; align-self: flex-start; }
.cr-pad { display: flex; flex-direction: column; gap: 6px; }
</style>
