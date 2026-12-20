<script setup lang="ts">
// "Mesclar com…" nas telas de cliente, contato e negócio: só aparece para quem tem a permissão Mesclar no perfil.
// O servidor confere a permissão, o escopo de edição dos dois registros e, nos negócios, a regra do funil.
import { computed, ref } from 'vue'
import { usePermissoes } from '@/composables/usePermissoes'
import MesclarRegistrosModal from './MesclarRegistrosModal.vue'
import { ENTIDADE_PERMISSAO, type TipoMesclagem } from './mesclagemApi'

defineOptions({ inheritAttrs: false })
const props = defineProps<{
  tipo: TipoMesclagem
  registroId: number
  /** Contatos: cliente do contato (só se mesclam contatos do mesmo cliente). */
  clienteId?: number | null
  /** Negócios: funil do negócio (só se mesclam negócios do mesmo funil). */
  funilId?: number | null
  /** Esconde o botão (ex.: o funil não permite mesclar negócios). */
  oculto?: boolean
}>()
defineEmits<{ mesclado: [mantemId: number] }>()

const { pode } = usePermissoes()
const aberto = ref(false)
const visivel = computed(() => !props.oculto && props.registroId > 0 && pode(ENTIDADE_PERMISSAO[props.tipo], 'mesclar'))
</script>

<template>
  <template v-if="visivel">
    <button v-bind="$attrs" type="button" class="bm-btn" aria-haspopup="dialog" @click="aberto = true">
      <i class="mdi mdi-call-merge" aria-hidden="true"></i> Mesclar com…
    </button>
    <MesclarRegistrosModal
      v-model="aberto" :tipo="tipo" :registro-id="registroId" :cliente-id="clienteId" :funil-id="funilId"
      @mesclado="$emit('mesclado', $event)"
    />
  </template>
</template>

<style scoped>
.bm-btn { display: inline-flex; align-items: center; gap: 6px; padding: 7px 12px; border-radius: 8px; border: 1px solid var(--border); background: var(--bg-elevated); color: var(--text-primary); font-size: 13px; cursor: pointer; font-family: inherit; white-space: nowrap; }
.bm-btn:hover { border-color: var(--accent); }
</style>
