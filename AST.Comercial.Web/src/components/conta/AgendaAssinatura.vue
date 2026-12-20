<script setup lang="ts">
// "Assinar minha agenda": link pessoal secreto (.ics) que o Google Agenda e o Outlook assinam, sem login.
import { computed, onMounted, ref } from 'vue'
import { useToast } from '@/composables/useToast'
import { ApiError } from '@/services/api'
import { agendaApi, paraWebcal, urlPublica, type LinkAgenda } from '@/components/admin/integracoesProntas/integracoesProntas'
const toast = useToast()
const link = ref<LinkAgenda | null>(null)
const carregando = ref(true)
const ocupado = ref(false)
const erro = ref('')
const confirmandoNova = ref(false)
const msg = (e: unknown, padrao: string) => (e instanceof ApiError || e instanceof Error ? e.message || padrao : padrao)
const url = computed(() => (link.value?.ativo && link.value.caminho ? urlPublica(link.value.caminho) : ''))
const webcal = computed(() => (url.value ? paraWebcal(url.value) : ''))
async function carregar() {
  carregando.value = true
  erro.value = ''
  try { link.value = await agendaApi.obter() } catch (e) { erro.value = msg(e, 'Não foi possível carregar o link da agenda.') } finally { carregando.value = false }
}
onMounted(carregar)
async function gerar() {
  ocupado.value = true
  try {
    link.value = await agendaApi.gerar()
    confirmandoNova.value = false
    toast.success('Link da agenda gerado.')
  } catch (e) { toast.error(msg(e, 'Não foi possível gerar o link.')) } finally { ocupado.value = false }
}
async function revogar() {
  ocupado.value = true
  try {
    await agendaApi.revogar()
    link.value = { ativo: false, caminho: null, token: null }
    toast.success('Link revogado. Quem assinou deixa de receber atualizações.')
  } catch (e) { toast.error(msg(e, 'Não foi possível revogar o link.')) } finally { ocupado.value = false }
}
async function copiar() {
  try { await navigator.clipboard.writeText(url.value); toast.success('Link copiado.') } catch { toast.error('Não foi possível copiar. Selecione o texto e copie manualmente.') }
}
</script>
<template>
  <section class="ag-card" aria-labelledby="ag-titulo">
    <h2 id="ag-titulo">Assinar minha agenda</h2>
    <p class="ag-nota">Veja suas atividades no Google Agenda ou no Outlook. O calendário traz as atividades abertas e as concluídas nos últimos 30 dias, e se atualiza sozinho.</p>
    <p v-if="carregando" class="ag-nota" role="status">Carregando...</p>
    <p v-else-if="erro" class="ag-invalido" role="alert">{{ erro }} <button type="button" class="ag-btn" @click="carregar">Tentar novamente</button></p>
    <template v-else>
      <div v-if="url" class="ag-link">
        <code class="ag-url" aria-label="Link da sua agenda">{{ url }}</code>
        <div class="ag-acoes">
          <button type="button" class="ag-btn primario" @click="copiar"><i class="mdi mdi-content-copy" aria-hidden="true"></i> Copiar link</button>
          <a class="ag-btn" :href="webcal"><i class="mdi mdi-calendar-sync-outline" aria-hidden="true"></i> Abrir no aplicativo</a>
          <button type="button" class="ag-btn" :disabled="ocupado" @click="confirmandoNova = true">Gerar novo link</button>
          <button type="button" class="ag-btn perigo" :disabled="ocupado" @click="revogar">Revogar</button>
        </div>
        <p v-if="confirmandoNova" class="ag-confirma" role="alert">
          O link atual deixa de funcionar e você precisa assinar de novo.
          <button type="button" class="ag-btn perigo" :disabled="ocupado" @click="gerar">Gerar novo link</button>
          <button type="button" class="ag-btn" @click="confirmandoNova = false">Cancelar</button>
        </p>
        <ol class="ag-passos">
          <li><strong>Google Agenda:</strong> em "Outras agendas", clique em "+", escolha "Do URL" e cole o link.</li>
          <li><strong>Outlook:</strong> em "Adicionar calendário", escolha "Assinar da Web" e cole o link.</li>
        </ol>
        <p class="ag-nota">Quem tem o link vê o título e os detalhes das suas atividades. Não compartilhe. O Google pode levar algumas horas para atualizar.</p>
      </div>
      <div v-else class="ag-acoes">
        <button type="button" class="ag-btn primario" :disabled="ocupado" @click="gerar"><i class="mdi mdi-calendar-plus" aria-hidden="true"></i> Gerar link da agenda</button>
      </div>
    </template>
  </section>
</template>
<style scoped>
.ag-card { background: var(--bg-surface); border: 1px solid var(--border); border-radius: 12px; padding: 18px; display: flex; flex-direction: column; gap: 10px; }
.ag-card h2 { margin: 0; font-size: 16px; color: var(--text-primary); }
.ag-nota { margin: 0; font-size: 13px; color: var(--text-muted); line-height: 1.5; }
.ag-link { display: flex; flex-direction: column; gap: 10px; }
.ag-url { display: block; background: var(--bg-secondary); border: 1px solid var(--border); border-radius: 8px; padding: 8px 10px; font-size: 12px; word-break: break-all; user-select: all; }
.ag-acoes { display: flex; gap: 8px; flex-wrap: wrap; }
.ag-btn { display: inline-flex; align-items: center; gap: 6px; border: 1px solid var(--border); background: var(--bg-surface); color: var(--text-secondary); border-radius: 8px; padding: 7px 12px; font-size: 13px; cursor: pointer; text-decoration: none; }
.ag-btn.primario { background: var(--accent, #6366f1); border-color: transparent; color: #fff; }
.ag-btn.perigo { color: #ef4444; }
.ag-btn:disabled { opacity: 0.5; cursor: default; }
.ag-confirma { margin: 0; font-size: 13px; color: var(--text-secondary); display: flex; gap: 8px; align-items: center; flex-wrap: wrap; }
.ag-passos { margin: 0; padding-left: 18px; font-size: 13px; color: var(--text-secondary); line-height: 1.6; }
.ag-invalido { margin: 0; font-size: 13px; color: #ef4444; }
</style>
