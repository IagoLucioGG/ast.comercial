<script setup lang="ts">
// Campo personalizado do tipo Anexo: lista os arquivos do registro, envia e remove na hora (não espera o "Salvar"),
// e baixa pelo servidor (que confere a permissão). Registro novo: guarda os arquivos escolhidos e quem salva
// (enviarArquivosPendentes) os envia logo depois de criar o registro.
import { computed, ref } from 'vue'
import { apiBaixarArquivo, apiEnviarArquivo, apiRequest } from '@/services/api'
import { ehArquivos, formatarTamanho, rotaArquivos, type ArquivoValor, type CampoDef } from '@/composables/useValoresCampo'
import { useToast } from '@/composables/useToast'

const props = defineProps<{
  def: CampoDef
  modelValue: unknown
  rotulo: string
  entidade?: string
  registroId?: number | null
  idControle?: string
  disabled?: boolean
  /** Só leitura (aba Dados fora da edição): mostra os arquivos para baixar. */
  leitura?: boolean
}>()
const emit = defineEmits<{ 'update:modelValue': [v: ArquivoValor[]] }>()
const toast = useToast()

const arquivos = computed<ArquivoValor[]>(() => (ehArquivos(props.modelValue) ? props.modelValue : []))
const varios = computed(() => !!props.def.PermiteMultiplosValores)
const limiteMb = computed(() => props.def.ArquivoTamanhoMaximoMb || 10)
const aceitos = computed(() => (props.def.ArquivoTiposPermitidos ?? []).map((e) => `.${e}`).join(','))
const dica = computed(() => `Até ${limiteMb.value} MB${aceitos.value ? ` · ${aceitos.value.replace(/,/g, ', ')}` : ''}`)
const enviando = ref(false)
const podeEnviar = computed(() => !!props.entidade && !!props.registroId && !props.disabled && !props.leitura)
/** Cadastro novo: o arquivo fica na tela até o registro existir. */
const adiar = computed(() => !!props.entidade && !props.registroId && !props.disabled && !props.leitura)
let seqPendente = 0

async function escolher(e: Event) {
  const input = e.target as HTMLInputElement
  const lista = Array.from(input.files ?? [])
  input.value = ''
  if (!lista.length || !props.entidade) return
  if (!props.registroId) { escolherAdiado(lista); return }
  enviando.value = true
  let atual = varios.value ? [...arquivos.value] : []
  try {
    for (const f of varios.value ? lista : lista.slice(0, 1)) {
      if (f.size > limiteMb.value * 1024 * 1024) { toast.error(`"${f.name}" passa do limite de ${limiteMb.value} MB.`); continue }
      const novo = await apiEnviarArquivo<ArquivoValor>(rotaArquivos(props.entidade, props.registroId, props.def.Id), f)
      atual = varios.value ? [...atual, novo] : [novo]
      emit('update:modelValue', atual)
    }
  } catch (err) {
    toast.error(err instanceof Error ? err.message : 'Não foi possível enviar o arquivo.')
  } finally {
    enviando.value = false
  }
}

function escolherAdiado(lista: File[]) {
  let atual = varios.value ? [...arquivos.value] : []
  for (const f of varios.value ? lista : lista.slice(0, 1)) {
    if (f.size > limiteMb.value * 1024 * 1024) { toast.error(`"${f.name}" passa do limite de ${limiteMb.value} MB.`); continue }
    const novo: ArquivoValor = { id: --seqPendente, nome: f.name, tamanho: f.size, tipo: f.type, pendente: f }
    atual = varios.value ? [...atual, novo] : [novo]
  }
  emit('update:modelValue', atual)
}

async function baixar(a: ArquivoValor) {
  if (a.pendente || !props.entidade || !props.registroId) return
  try { await apiBaixarArquivo(rotaArquivos(props.entidade, props.registroId, props.def.Id, a.id), a.nome) }
  catch (err) { toast.error(err instanceof Error ? err.message : 'Não foi possível baixar o arquivo.') }
}

async function remover(a: ArquivoValor) {
  if (a.pendente) { emit('update:modelValue', arquivos.value.filter((x) => x.id !== a.id)); return }
  if (!props.entidade || !props.registroId || !confirm(`Remover o arquivo "${a.nome}"?`)) return
  try {
    await apiRequest('DELETE', rotaArquivos(props.entidade, props.registroId, props.def.Id, a.id))
    emit('update:modelValue', arquivos.value.filter((x) => x.id !== a.id))
  } catch (err) {
    toast.error(err instanceof Error ? err.message : 'Não foi possível remover o arquivo.')
  }
}
</script>

<template>
  <div class="ca">
    <ul v-if="arquivos.length" class="ca-lista" :aria-label="`Arquivos de ${rotulo}`">
      <li v-for="a in arquivos" :key="a.id">
        <i class="mdi mdi-paperclip" aria-hidden="true"></i>
        <button type="button" class="ca-nome" :title="`Baixar ${a.nome}`" @click="baixar(a)">{{ a.nome }}</button>
        <span class="ca-tam">{{ formatarTamanho(a.tamanho) }}</span>
        <button v-if="podeEnviar || adiar" type="button" class="ca-remover" :aria-label="`Remover ${a.nome}`" @click="remover(a)">
          <i class="mdi mdi-close" aria-hidden="true"></i>
        </button>
      </li>
    </ul>
    <span v-else-if="leitura" class="ca-vazio">-</span>
    <template v-if="!leitura">
      <label v-if="podeEnviar || adiar" class="ca-enviar" :class="{ ocupado: enviando }">
        <input :id="idControle" type="file" :multiple="varios" :accept="aceitos || undefined" :disabled="enviando" :aria-label="`Enviar arquivo em ${rotulo}`" @change="escolher" />
        <i class="mdi mdi-upload" aria-hidden="true"></i>
        {{ enviando ? 'Enviando…' : arquivos.length && !varios ? 'Trocar arquivo' : 'Enviar arquivo' }}
      </label>
      <small v-if="podeEnviar || adiar" class="ca-dica">{{ dica }}{{ adiar && arquivos.length ? ' · Será enviado ao salvar' : '' }}</small>
    </template>
  </div>
</template>

<style scoped>
.ca { display: flex; flex-direction: column; gap: 6px; }
.ca-lista { list-style: none; margin: 0; padding: 0; display: flex; flex-direction: column; gap: 4px; }
.ca-lista li { display: flex; align-items: center; gap: 6px; font-size: 13px; color: var(--text-primary); min-width: 0; }
.ca-nome { flex: 1; min-width: 0; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; text-align: left; border: 0; background: none; padding: 0; color: var(--accent); cursor: pointer; font: inherit; }
.ca-nome:hover { text-decoration: underline; }
.ca-tam { font-size: 11px; color: var(--text-muted); }
.ca-remover { border: 0; background: none; color: var(--text-muted); cursor: pointer; display: flex; padding: 0; font-size: 15px; }
.ca-remover:hover { color: var(--danger); }
.ca-enviar { position: relative; display: inline-flex; align-items: center; gap: 6px; align-self: flex-start; padding: 7px 12px; border: 1px dashed var(--border); border-radius: 8px; font-size: 13px; color: var(--text-secondary); cursor: pointer; }
.ca-enviar:hover { border-color: var(--accent); color: var(--accent); }
.ca-enviar.ocupado { opacity: .6; cursor: progress; }
.ca-enviar input { position: absolute; inset: 0; opacity: 0; cursor: pointer; }
.ca-dica, .ca-vazio { font-size: 11px; color: var(--text-muted); }
.ca-vazio { font-size: 14px; color: var(--text-primary); }
</style>
