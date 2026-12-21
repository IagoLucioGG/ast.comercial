<script setup lang="ts">
import { computed, onMounted, ref, watch } from 'vue'
import { apiRequest, odataRequest } from '@/services/api'
import { useToast } from '@/composables/useToast'
import { baixarPdf } from '@/composables/usePropostaApi'
import { aoCarregarIframe } from '@/composables/alturaIframe'

/**
 * Documento da proposta: pré-visualização com o modelo (não grava), "Gerar e salvar" (o que o cliente vê no link)
 * e o documento salvo. Revisão antiga ou proposta já respondida só mostram o salvo.
 */
const props = defineProps<{ propostaId: number; modeloInicial?: number | null; versao: number; somenteLeitura?: boolean; respondida?: boolean }>()
const emit = defineEmits<{ gerado: [modeloId: number | null] }>()

interface Documento { html: string | null; avisos: string[]; modeloId: number | null; geradoEm: string | null; desatualizado: boolean }

const toast = useToast()
const modelos = ref<{ Id: number; Nome: string }[]>([])
const modeloId = ref<number | null>(props.modeloInicial ?? null)
const vista = ref<'previa' | 'salvo'>(props.somenteLeitura || props.respondida ? 'salvo' : 'previa')
const doc = ref<Documento | null>(null)
const salvo = ref<Documento | null>(null)
const carregando = ref(false)
const gerando = ref(false)
const erro = ref('')

const podeGerar = computed(() => !props.somenteLeitura && !props.respondida)
const html = computed(() => (vista.value === 'salvo' ? salvo.value?.html : doc.value?.html) ?? '')
const avisos = computed(() => (vista.value === 'previa' ? doc.value?.avisos ?? [] : []))
const geradoEm = computed(() => salvo.value?.geradoEm ?? doc.value?.geradoEm ?? null)
const desatualizado = computed(() => salvo.value?.desatualizado ?? doc.value?.desatualizado ?? false)

/** Modelos que o usuário pode usar nesta proposta (equipes dele e funil do negócio). */
async function carregarModelos() {
  try {
    const r = await apiRequest<{ id: number; nome: string; padrao: boolean }[]>('GET', `/api/modelos-documento/disponiveis?propostaId=${props.propostaId}`)
    modelos.value = r.map((m) => ({ Id: m.id, Nome: m.nome }))
    // O modelo que a proposta já usa continua na lista mesmo que hoje não esteja disponível para você.
    if (modeloId.value && !modelos.value.some((m) => m.Id === modeloId.value))
      modelos.value.unshift({ Id: modeloId.value, Nome: 'Modelo atual da proposta' })
  } catch { modelos.value = [] }
}
async function pedir(acao: 'RenderizarDocumento' | 'GerarDocumento', corpo: Record<string, unknown>) {
  return odataRequest<Documento>('POST', `Propostas(${props.propostaId})/${acao}`, corpo)
}

async function carregarSalvo() {
  try { salvo.value = await pedir('RenderizarDocumento', { salvo: true }) } catch { salvo.value = null }
}

async function previa() {
  erro.value = ''
  carregando.value = true
  try {
    doc.value = await pedir('RenderizarDocumento', modeloId.value ? { modeloId: modeloId.value } : {})
    // Sem escolha: o servidor usa o modelo da proposta ou o padrão da empresa.
    if (!modeloId.value && doc.value.modeloId) modeloId.value = doc.value.modeloId
  } catch (e) {
    erro.value = e instanceof Error ? e.message : 'Não foi possível montar o documento.'
  } finally {
    carregando.value = false
  }
}

async function gerar() {
  if (!podeGerar.value || gerando.value) return
  gerando.value = true
  try {
    salvo.value = await pedir('GerarDocumento', modeloId.value ? { modeloId: modeloId.value } : {})
    vista.value = 'salvo'
    toast.success('Documento gerado e salvo na proposta.')
    emit('gerado', salvo.value?.modeloId ?? null)
  } catch (e) {
    toast.error(e instanceof Error ? e.message : 'Não foi possível gerar o documento.')
  } finally {
    gerando.value = false
  }
}

const baixando = ref(false)
async function pdf() {
  baixando.value = true
  try { await baixarPdf(`/odata/Propostas(${props.propostaId})/Pdf`) } catch (e) { toast.error(e instanceof Error ? e.message : 'Não foi possível gerar o PDF.') } finally { baixando.value = false }
}

function dataHora(iso: string | null) {
  return iso ? new Date(iso).toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'short' }) : ''
}

onMounted(async () => {
  await Promise.all([carregarModelos(), carregarSalvo()])
  if (vista.value === 'previa' || !salvo.value?.html) { vista.value = podeGerar.value ? 'previa' : 'salvo'; await previa() }
})
// Itens e condições mudaram: atualiza a prévia e o aviso de desatualizado.
watch(() => props.versao, () => { carregarSalvo(); if (vista.value === 'previa') previa() })
</script>

<template>
  <div class="doc">
    <div class="barra">
      <label v-if="podeGerar">
        <span>Modelo de documento</span>
        <select v-model="modeloId" aria-label="Modelo de documento" @change="vista = 'previa'; previa()">
          <option :value="null">Padrão (do funil ou da empresa)</option>
          <option v-for="m in modelos" :key="m.Id" :value="m.Id">{{ m.Nome }}</option>
        </select>
      </label>
      <div class="vistas" role="group" aria-label="O que mostrar">
        <button v-if="podeGerar" type="button" class="btn" :class="{ ativo: vista === 'previa' }" @click="vista = 'previa'; previa()">Pré-visualização</button>
        <button type="button" class="btn" :class="{ ativo: vista === 'salvo' }" :disabled="!salvo?.html" @click="vista = 'salvo'">Documento salvo</button>
      </div>
      <button v-if="podeGerar" type="button" class="btn primario" :disabled="gerando || carregando" @click="gerar">
        <i aria-hidden="true" class="mdi mdi-content-save-outline"></i> {{ gerando ? 'Gerando...' : 'Gerar e salvar' }}
      </button>
      <button type="button" class="btn" :disabled="baixando" :title="salvo?.html ? 'PDF do documento salvo' : 'PDF com o modelo (o documento ainda não foi salvo)'" @click="pdf">
        <i aria-hidden="true" class="mdi mdi-file-pdf-box"></i> {{ baixando ? 'Gerando PDF...' : 'Baixar PDF' }}
      </button>
    </div>

    <p class="situacao" role="status">
      <template v-if="geradoEm">
        Documento salvo em {{ dataHora(geradoEm) }}<template v-if="!respondida">. É ele que o cliente vê no link.</template><template v-else>: é o documento que o cliente respondeu.</template>
        <strong v-if="desatualizado && !respondida" class="desatualizado"> A proposta mudou depois disso: gere de novo (ao compartilhar ele é gerado automaticamente).</strong>
      </template>
      <template v-else>Ainda não há documento salvo. Ao compartilhar, ele é gerado com o modelo escolhido.</template>
    </p>

    <details v-if="avisos.length" class="avisos" open>
      <summary>{{ avisos.length === 1 ? '1 aviso do modelo' : `${avisos.length} avisos do modelo` }}</summary>
      <ul><li v-for="a in avisos" :key="a">{{ a }}</li></ul>
    </details>

    <p v-if="erro" class="aviso erro" role="alert">{{ erro }}</p>
    <p v-else-if="carregando" class="aviso">Montando o documento...</p>
    <p v-else-if="!html" class="aviso">{{ vista === 'salvo' ? 'Nenhum documento salvo.' : 'O modelo não gerou conteúdo para esta proposta.' }}</p>
    <!-- sandbox sem allow-scripts: o HTML do servidor nunca executa script -->
    <iframe v-if="html && !carregando" class="frame" sandbox="allow-same-origin" :srcdoc="html" @load="aoCarregarIframe($event, 480)" :title="vista === 'salvo' ? 'Documento salvo' : 'Pré-visualização do documento'"></iframe>
  </div>
</template>

<style scoped>
.doc { display: flex; flex-direction: column; gap: 12px; }
.barra { display: flex; align-items: flex-end; gap: 10px; flex-wrap: wrap; }
.barra label { display: flex; flex-direction: column; gap: 5px; font-size: 12px; color: var(--text-secondary); min-width: 240px; }
.vistas { display: inline-flex; gap: 0; }
.vistas .btn { border-radius: 0; }
.vistas .btn:first-child { border-radius: 6px 0 0 6px; }
.vistas .btn:last-child { border-radius: 0 6px 6px 0; }
.vistas .btn.ativo { border-color: var(--accent); color: var(--accent); }
select { padding: 7px 10px; background: var(--bg-surface); border: 1px solid var(--border); border-radius: 6px; color: var(--text-primary); font-size: 13px; }
.btn { display: inline-flex; align-items: center; gap: 6px; padding: 7px 14px; border-radius: 6px; border: 1px solid var(--border); background: var(--bg-elevated); color: var(--text-primary); font-size: 13px; cursor: pointer; }
.btn:disabled { opacity: .6; cursor: default; }
.btn.primario { background: var(--accent); border-color: var(--accent); color: #000; font-weight: 600; }
.situacao { margin: 0; font-size: 13px; color: var(--text-secondary); }
.desatualizado { color: #f59e0b; font-weight: 600; }
.avisos { font-size: 12px; color: #f59e0b; border: 1px solid color-mix(in srgb, #f59e0b 40%, transparent); border-radius: 8px; padding: 8px 12px; }
.avisos summary { cursor: pointer; font-weight: 600; }
.avisos ul { margin: 6px 0 0; padding-left: 18px; color: var(--text-secondary); }
.aviso { margin: 0; font-size: 13px; color: var(--text-muted); }
.aviso.erro { color: var(--danger); }
.frame { width: 100%; height: 75vh; min-height: 480px; border: 1px solid var(--border); border-radius: 8px; background: #fff; }
</style>
