<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { estiloAcao, textosFunil, type AparenciaFunil } from '@/composables/textosFunil'
import UiModal from '@/components/ui/UiModal.vue'
import { useAcoesNegocio } from '@/composables/useAcoesNegocio'
import { odataRequest } from '@/services/api'
import { useToast } from '@/composables/useToast'

/** funil: nome da unidade e verbo do botão do funil do negócio (sem ele, valem os padrões). */
const props = defineProps<{ modelValue: boolean; negocioId: number | null; titulo?: string; funil?: AparenciaFunil | null }>()
const textos = computed(() => textosFunil(props.funil))
const emit = defineEmits<{ 'update:modelValue': [v: boolean]; ganho: [id: number] }>()

const { ganhar, processando } = useAcoesNegocio()
const verificando = ref(false)
const pendencias = ref<string[]>([])
const erro = ref('')
/** Regra de aprovação de negócio: o servidor diz se dá para pedir a aprovação agora. */
const podeSolicitar = ref(false)
const solicitando = ref(false)
const toast = useToast()

// Ao abrir, pergunta ao servidor o que falta (regras do funil e de aprovação) para avisar antes de tentar ganhar.
async function verificar() {
  if (props.negocioId === null) return
  verificando.value = true
  pendencias.value = []
  podeSolicitar.value = false
  erro.value = ''
  try {
    const r = await odataRequest<{ pendencias: string[]; podeSolicitarAprovacao?: boolean }>('GET', `Negocios(${props.negocioId})/PendenciasGanho`)
    pendencias.value = r.pendencias ?? []
    podeSolicitar.value = r.podeSolicitarAprovacao === true
  } catch (e) {
    erro.value = e instanceof Error ? e.message : 'Não foi possível verificar o negócio.'
  } finally {
    verificando.value = false
  }
}
watch(() => props.modelValue, (aberto) => { if (aberto) verificar() })

async function solicitarAprovacao() {
  if (props.negocioId === null) return
  solicitando.value = true
  try {
    await odataRequest('POST', `Negocios(${props.negocioId})/SolicitarAprovacao`, {})
    toast.success('Aprovação solicitada. Os aprovadores veem o pedido em Aprovações.')
    await verificar()
  } catch (e) {
    toast.error(e instanceof Error ? e.message : 'Não foi possível solicitar a aprovação.')
  } finally {
    solicitando.value = false
  }
}

async function confirmar() {
  if (props.negocioId === null) return
  if (await ganhar(props.negocioId)) {
    emit('ganho', props.negocioId)
    emit('update:modelValue', false)
  }
}
</script>

<template>
  <UiModal :model-value="modelValue" :titulo="textos.tituloGanhar" largura="460px" @update:model-value="emit('update:modelValue', $event)">
    <p v-if="titulo" class="gn-nome">{{ titulo }}</p>

    <p v-if="verificando" class="gn-info"><i class="mdi mdi-loading mdi-spin" aria-hidden="true"></i> Verificando {{ textos.artigo }} {{ textos.singularMin }}...</p>
    <p v-else-if="erro" class="gn-erro" role="alert">{{ erro }}</p>
    <div v-else-if="pendencias.length" class="gn-alerta" role="alert">
      <strong>Antes de {{ textos.ganhar.toLocaleLowerCase('pt-BR') }}, resolva:</strong>
      <ul><li v-for="p in pendencias" :key="p">{{ p }}</li></ul>
      <small>Essas exigências vêm das regras do funil (Administração → Funis) e das regras de aprovação.</small>
      <button v-if="podeSolicitar" type="button" class="gn-btn gn-solicitar" :disabled="solicitando" @click="solicitarAprovacao">
        <i class="mdi mdi-account-check-outline" aria-hidden="true"></i> {{ solicitando ? 'Solicitando...' : 'Solicitar aprovação' }}
      </button>
    </div>
    <p v-else-if="textos.verboGanharProprio" class="gn-info">{{ textos.confirmarGanhar }} As integrações configuradas (como o ERP) serão acionadas.</p>
    <p v-else class="gn-info">Confirma que este negócio foi ganho? As integrações configuradas (como o ERP) serão acionadas.</p>

    <template #rodape>
      <button class="gn-btn" type="button" @click="emit('update:modelValue', false)">{{ textos.verboGanharProprio ? 'Voltar' : 'Cancelar' }}</button>
      <button class="gn-btn gn-ok" :style="estiloAcao(textos.corGanhar, 'cheio')" type="button" :disabled="verificando || processando || pendencias.length > 0 || !!erro" @click="confirmar">
        {{ processando ? 'Salvando...' : (textos.verboGanharProprio ? textos.ganhar : 'Marcar como ganho') }}
      </button>
    </template>
  </UiModal>
</template>

<style scoped>
.gn-nome { font-size: 13px; color: var(--text-secondary); margin-bottom: 14px; }
.gn-info { font-size: 13px; color: var(--text-primary); }
.gn-erro { font-size: 13px; color: var(--danger); }
.gn-alerta { border: 1px solid rgba(245, 158, 11, .5); background: rgba(245, 158, 11, .08); border-radius: 8px; padding: 12px 14px; font-size: 13px; color: var(--text-primary); }
.gn-alerta ul { margin: 8px 0; padding-left: 18px; }
.gn-alerta small { color: var(--text-muted); display: block; }
.gn-solicitar { margin-top: 10px; display: inline-flex; align-items: center; gap: 6px; }
.gn-btn { padding: 8px 16px; border-radius: 8px; border: 1px solid var(--border); background: var(--bg-surface); color: var(--text-secondary); font-size: 12px; font-weight: 600; cursor: pointer; }
.gn-btn:hover:not(:disabled) { background: var(--bg-elevated); color: var(--text-primary); }
.gn-btn:disabled { opacity: .5; cursor: not-allowed; }
.gn-ok { background: #16a34a; border-color: #16a34a; color: #fff; }
.gn-ok:hover:not(:disabled) { background: #16a34a; color: #fff; filter: brightness(1.1); }
</style>
