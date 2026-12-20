<script setup lang="ts">
// Ações de dado pessoal (LGPD) de cliente pessoa física e contato. Só o administrador vê.
// Exportar: baixa os campos marcados como dado pessoal, os consentimentos e o histórico desses campos.
// Anonimizar: troca os campos marcados por um marcador, apaga anexos e assinaturas marcados e limpa o histórico. Não tem volta.
import { computed, ref } from 'vue'
import { apiBaixarArquivo, apiRequest } from '@/services/api'
import UiModal from '@/components/ui/UiModal.vue'
import { usePermissoes } from '@/composables/usePermissoes'
import { useToast } from '@/composables/useToast'

defineOptions({ inheritAttrs: false })
const props = defineProps<{
  tipo: 'cliente' | 'contato'
  registroId: number
  /** Nome atual do registro: é o que a pessoa digita para confirmar a anonimização. */
  nome: string
  /** Cliente: só pessoa física (documento diferente de CNPJ). */
  pessoaFisica?: boolean
}>()
const emit = defineEmits<{ anonimizado: [] }>()
const toast = useToast()
const { administrador } = usePermissoes()
const visivel = computed(() => administrador.value && props.registroId > 0 && (props.tipo === 'contato' || props.pessoaFisica !== false))

const rota = computed(() => `/api/lgpd/${props.tipo}/${props.registroId}`)
const exportando = ref(false)
async function exportar(formato: 'json' | 'csv') {
  exportando.value = true
  try { await apiBaixarArquivo(`${rota.value}/exportar?formato=${formato}`, `dados-pessoais-${props.tipo}-${props.registroId}.${formato}`) }
  catch (e) { toast.error(e instanceof Error ? e.message : 'Não foi possível exportar.') }
  finally { exportando.value = false }
}

const aberto = ref(false)
const confirmacao = ref('')
const anonimizando = ref(false)
const confere = computed(() => confirmacao.value.trim().toLowerCase() === props.nome.trim().toLowerCase() && props.nome.trim().length > 0)
function abrir() { confirmacao.value = ''; aberto.value = true }
async function anonimizar() {
  if (!confere.value || anonimizando.value) return
  anonimizando.value = true
  try {
    await apiRequest('POST', `${rota.value}/anonimizar`, { confirmacao: confirmacao.value.trim() })
    toast.success('Dados anonimizados.')
    aberto.value = false
    emit('anonimizado')
  } catch (e) {
    toast.error(e instanceof Error ? e.message : 'Não foi possível anonimizar.')
  } finally {
    anonimizando.value = false
  }
}
</script>

<template>
  <template v-if="visivel">
    <button v-bind="$attrs" type="button" :disabled="exportando" title="Baixa os dados pessoais (JSON)" @click="exportar('json')">
      <i class="mdi mdi-download-outline" aria-hidden="true"></i> Exportar dados pessoais
    </button>
    <button v-bind="$attrs" type="button" title="Baixa os dados pessoais (CSV)" :disabled="exportando" @click="exportar('csv')">
      <i class="mdi mdi-file-delimited-outline" aria-hidden="true"></i> CSV
    </button>
    <button v-bind="$attrs" type="button" class="lg-perigo" @click="abrir">
      <i class="mdi mdi-incognito" aria-hidden="true"></i> Anonimizar
    </button>
    <UiModal v-model="aberto" titulo="Anonimizar dados pessoais" largura="480px">
      <p class="lg-texto">
        Os campos marcados como <strong>dado pessoal</strong> de <strong>{{ nome }}</strong> serão substituídos por <code>[ANONIMIZADO]</code>,
        anexos e assinaturas marcados serão apagados e os valores antigos sairão do histórico.
        <strong>Não dá para desfazer.</strong> Consentimentos ficam guardados como prova do aceite.
      </p>
      <label class="lg-rotulo" for="lg-conf">Para confirmar, digite o nome do registro: <strong>{{ nome }}</strong></label>
      <input id="lg-conf" v-model="confirmacao" class="lg-input" autocomplete="off" @keydown.enter.prevent="anonimizar" />
      <template #rodape>
        <button type="button" class="lg-btn" @click="aberto = false">Cancelar</button>
        <button type="button" class="lg-btn lg-perigo" :disabled="!confere || anonimizando" @click="anonimizar">{{ anonimizando ? 'Anonimizando…' : 'Anonimizar definitivamente' }}</button>
      </template>
    </UiModal>
  </template>
</template>

<style scoped>
.lg-texto { margin: 0 0 12px; font-size: 13px; line-height: 1.5; color: var(--text-primary); }
.lg-rotulo { display: block; font-size: 12px; color: var(--text-secondary); margin-bottom: 6px; }
.lg-input { width: 100%; padding: 8px 10px; border: 1px solid var(--border); border-radius: 8px; background: var(--bg-primary); color: var(--text-primary); font-size: 13px; }
.lg-btn { padding: 7px 14px; border-radius: 8px; border: 1px solid var(--border); background: var(--bg-elevated); color: var(--text-primary); font-size: 13px; cursor: pointer; }
.lg-btn:disabled { opacity: .5; cursor: default; }
.lg-perigo { color: var(--danger); }
.lg-btn.lg-perigo { background: var(--danger); border-color: var(--danger); color: #fff; }
</style>
