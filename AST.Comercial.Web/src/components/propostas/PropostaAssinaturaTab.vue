<script setup lang="ts">
import { computed, ref } from 'vue'
import UiBadge from '@/components/ui/UiBadge.vue'
import { apiBaixarArquivo } from '@/services/api'
import { useToast } from '@/composables/useToast'
import {
  atualizarAssinatura, cancelarAssinatura, statusAssinatura, PAPEL_ASSINATURA, type AssinaturaProposta, type EnvelopeAssinatura,
} from '@/composables/useAssinaturaApi'

/** Assinatura eletrônica da proposta: situação por signatário, atualizar, cancelar o envio e baixar o PDF assinado. */
const props = defineProps<{ propostaId: number; assinatura: AssinaturaProposta | null; podeEnviar: boolean; bloqueio?: string; somenteLeitura?: boolean }>()
const emit = defineEmits<{ mudou: [AssinaturaProposta]; enviar: [] }>()

const toast = useToast()
const ocupado = ref(false)
const confirmandoCancelamento = ref(false)
const atual = computed(() => props.assinatura?.atual ?? null)
const emAndamento = computed(() => atual.value?.status === 'Aguardando')

const quando = (iso: string | null) => (iso ? new Date(iso).toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'short' }) : '—')

async function executar(acao: () => Promise<AssinaturaProposta>, ok: string) {
  ocupado.value = true
  try {
    emit('mudou', await acao())
    if (ok) toast.success(ok)
  } catch (e) {
    toast.error(e instanceof Error ? e.message : 'Não foi possível concluir a ação.')
  } finally {
    ocupado.value = false
    confirmandoCancelamento.value = false
  }
}
const atualizar = () => executar(() => atualizarAssinatura(props.propostaId), 'Situação atualizada.')
const cancelar = () => executar(() => cancelarAssinatura(props.propostaId), 'Envio cancelado.')

async function baixar() {
  try { await apiBaixarArquivo(`/odata/Propostas(${props.propostaId})/AssinaturaPdf`, 'proposta-assinada.pdf') }
  catch (e) { toast.error(e instanceof Error ? e.message : 'Não foi possível baixar o PDF assinado.') }
}

function resumo(e: EnvelopeAssinatura) {
  const assinaram = e.signatarios.filter((s) => s.status === 'Assinado').length
  return `${assinaram} de ${e.signatarios.length} assinaram`
}
</script>

<template>
  <div class="assinatura">
    <p v-if="!assinatura" class="mudo" role="status">Carregando...</p>
    <template v-else>
      <p v-if="!atual && !assinatura.disponivel" class="mudo">
        A assinatura eletrônica não está ligada. Um administrador liga em Configurações &gt; Integrações &gt; Assinatura eletrônica.
      </p>
      <p v-else-if="!atual" class="mudo">Esta proposta ainda não foi enviada para assinatura.</p>

      <section v-if="atual" class="envio" aria-label="Envio para assinatura">
        <div class="cab">
          <UiBadge :tom="statusAssinatura(atual.status).tom">{{ statusAssinatura(atual.status).rotulo }}</UiBadge>
          <span>{{ atual.provedor }} · enviado {{ quando(atual.criadoEm) }}<template v-if="atual.enviadoPor"> por {{ atual.enviadoPor }}</template></span>
          <span class="mudo">{{ resumo(atual) }}</span>
        </div>
        <p v-if="atual.status === 'Recusado'" class="recusa" role="note"><strong>Motivo da recusa:</strong> {{ atual.motivoRecusa || 'Não informado' }}</p>
        <p v-if="atual.status === 'Concluido'" class="ok" role="note">Todos assinaram em {{ quando(atual.concluidoEm) }}. A proposta foi aceita.</p>
        <table class="tabela" aria-label="Signatários">
          <thead><tr><th>Signatário</th><th>E-mail</th><th>Papel</th><th>Situação</th><th>Quando</th></tr></thead>
          <tbody>
            <tr v-for="s in atual.signatarios" :key="s.id">
              <td>{{ s.nome }}</td>
              <td class="email">{{ s.email }}</td>
              <td>{{ PAPEL_ASSINATURA[s.papel] ?? s.papel }}</td>
              <td><UiBadge :tom="statusAssinatura(s.status).tom">{{ statusAssinatura(s.status).rotulo }}</UiBadge></td>
              <td>{{ s.assinadoEm ? quando(s.assinadoEm) : '—' }}</td>
            </tr>
          </tbody>
        </table>
        <div class="acoes">
          <button v-if="atual.temPdfAssinado" type="button" class="btn primario" @click="baixar"><i class="mdi mdi-download" aria-hidden="true"></i> Baixar PDF assinado</button>
          <template v-if="emAndamento && !somenteLeitura">
            <button type="button" class="btn" :disabled="ocupado" @click="atualizar"><i class="mdi mdi-refresh" aria-hidden="true"></i> Atualizar situação</button>
            <button v-if="!confirmandoCancelamento" type="button" class="btn perigo" :disabled="ocupado" @click="confirmandoCancelamento = true">Cancelar envio</button>
            <template v-else>
              <span class="mudo">Cancelar o envio no provedor?</span>
              <button type="button" class="btn perigo" :disabled="ocupado" @click="cancelar">Sim, cancelar</button>
              <button type="button" class="btn" :disabled="ocupado" @click="confirmandoCancelamento = false">Voltar</button>
            </template>
          </template>
        </div>
      </section>

      <div v-if="assinatura.disponivel && !somenteLeitura" class="novo">
        <button type="button" class="btn" :class="{ primario: !atual }" :disabled="!podeEnviar" :title="bloqueio" @click="emit('enviar')">
          <i class="mdi mdi-draw-pen" aria-hidden="true"></i> {{ atual ? 'Enviar de novo para assinatura' : 'Enviar para assinatura' }}
        </button>
        <span v-if="bloqueio" class="mudo">{{ bloqueio }}</span>
      </div>

      <section v-if="assinatura.anteriores.length" class="anteriores" aria-label="Envios anteriores">
        <h3>Envios anteriores</h3>
        <ul>
          <li v-for="e in assinatura.anteriores" :key="e.id">
            {{ quando(e.criadoEm) }} · {{ e.provedor }} · <UiBadge :tom="statusAssinatura(e.status).tom">{{ statusAssinatura(e.status).rotulo }}</UiBadge>
            <span class="mudo"> · {{ resumo(e) }}</span><span v-if="e.motivoRecusa" class="mudo"> · {{ e.motivoRecusa }}</span>
          </li>
        </ul>
      </section>
    </template>
  </div>
</template>

<style scoped>
.assinatura { display: flex; flex-direction: column; gap: 14px; font-size: 13px; }
.mudo { color: var(--text-muted); margin: 0; }
.envio { display: flex; flex-direction: column; gap: 10px; }
.cab { display: flex; flex-wrap: wrap; align-items: center; gap: 6px 14px; }
.recusa, .ok { margin: 0; padding: 8px 12px; border-radius: 8px; background: var(--bg-elevated); }
.recusa { color: var(--danger); }
.tabela { width: 100%; border-collapse: collapse; }
.tabela th { text-align: left; font-size: 11px; font-weight: 600; color: var(--text-muted); text-transform: uppercase; letter-spacing: .04em; padding: 6px 8px; border-bottom: 1px solid var(--border); }
.tabela td { padding: 8px; border-bottom: 1px solid var(--border); vertical-align: top; }
.email { overflow-wrap: anywhere; }
.acoes, .novo { display: flex; flex-wrap: wrap; align-items: center; gap: 8px; }
.anteriores h3 { margin: 0 0 6px; font-size: 13px; }
.anteriores ul { margin: 0; padding-left: 18px; color: var(--text-secondary); display: flex; flex-direction: column; gap: 4px; }
.btn { display: inline-flex; align-items: center; gap: 6px; padding: 7px 14px; border-radius: 6px; border: 1px solid var(--border); background: var(--bg-elevated); color: var(--text-primary); font-size: 13px; cursor: pointer; font-family: inherit; }
.btn:hover:not(:disabled) { border-color: var(--accent); }
.btn:disabled { opacity: .5; cursor: default; }
.btn.primario { background: var(--accent); border-color: var(--accent); color: #000; font-weight: 600; }
.btn.perigo { color: var(--danger); }
</style>
