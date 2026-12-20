<script setup lang="ts">
// REST hooks do Zapier, Make e n8n: o sistema avisa a URL de destino quando o evento acontece, com assinatura HMAC.
import { computed, onMounted, ref } from 'vue'
import UiModal from '@/components/ui/UiModal.vue'
import { useToast } from '@/composables/useToast'
import { dataHoraBr, msgErro } from '../comum/adminApi'
import {
  exemploCurl, integracoesProntasApi as api, ROTULO_ENTIDADE_HOOK, ROTULO_STATUS_ENTREGA, type AssinaturaHook, type EntregaHook,
} from './integracoesProntas'
import '../comum/admin-comum.css'
const toast = useToast()
const itens = ref<AssinaturaHook[]>([])
const carregando = ref(false)
const erro = ref('')
async function carregar() {
  carregando.value = true
  erro.value = ''
  try { itens.value = await api.hooks.listar() } catch (e) { erro.value = msgErro(e, 'Não foi possível carregar os hooks.') } finally { carregando.value = false }
}
onMounted(carregar)
const exemplo = computed(() => exemploCurl(typeof window !== 'undefined' ? window.location.origin : ''))
const destinoCurto = (url: string) => { try { const u = new URL(url); return `${u.host}${u.pathname.length > 24 ? `${u.pathname.slice(0, 24)}…` : u.pathname}` } catch { return url } }

const alvo = ref<AssinaturaHook | null>(null)
const cancelarAberto = computed({ get: () => !!alvo.value, set: (v) => { if (!v) alvo.value = null } })
async function cancelar() {
  const h = alvo.value
  if (!h) return
  try {
    await api.hooks.cancelar(h.id)
    toast.success('Assinatura cancelada.')
    alvo.value = null
    await carregar()
  } catch (e) { toast.error(msgErro(e)) }
}
const verEntregas = ref<AssinaturaHook | null>(null)
const entregasAberto = computed({ get: () => !!verEntregas.value, set: (v) => { if (!v) verEntregas.value = null } })
const entregas = ref<EntregaHook[]>([])
const carregandoEntregas = ref(false)
const erroEntregas = ref('')
async function abrirEntregas(h: AssinaturaHook) {
  verEntregas.value = h
  entregas.value = []
  erroEntregas.value = ''
  carregandoEntregas.value = true
  try { entregas.value = await api.hooks.entregas(h.id) } catch (e) { erroEntregas.value = msgErro(e) } finally { carregandoEntregas.value = false }
}
</script>
<template>
  <div class="adm-tela">
    <p class="adm-ajuda-topo">
      O Zapier, o Make e o n8n assinam os eventos pela API (<code>POST /api/hooks</code>, com a chave no cabeçalho <code>X-Api-Key</code>) e o sistema avisa
      o destino a cada evento. Cada envio leva a assinatura em <code>X-AST-Signature</code> (HMAC-SHA256 de "carimbo.corpo"). Falhas são repetidas até 6 vezes.
    </p>
    <pre class="hk-exemplo" aria-label="Exemplo de assinatura de hook">{{ exemplo }}</pre>
    <div class="adm-barra"><span class="adm-total">{{ itens.length }} {{ itens.length === 1 ? 'assinatura' : 'assinaturas' }}</span></div>
    <div class="adm-tabela-wrap">
      <table class="adm-tabela">
        <thead><tr><th>Evento</th><th>Destino</th><th>Criada em</th><th>Última entrega</th><th>Falhas</th><th></th></tr></thead>
        <tbody>
          <tr v-if="carregando"><td colspan="6" class="adm-vazio">Carregando...</td></tr>
          <tr v-else-if="erro"><td colspan="6" class="adm-erro">{{ erro }}<br /><button type="button" class="adm-btn" @click="carregar">Tentar novamente</button></td></tr>
          <tr v-else-if="!itens.length"><td colspan="6" class="adm-vazio">Nenhuma assinatura de hook.</td></tr>
          <template v-else>
            <tr v-for="h in itens" :key="h.id">
              <td class="adm-principal">{{ ROTULO_ENTIDADE_HOOK[h.entidade] ?? h.entidade }} · {{ h.evento }}</td>
              <td :title="h.url">{{ destinoCurto(h.url) }}</td>
              <td>{{ dataHoraBr(h.criadaEm) }}</td>
              <td>{{ h.ultimaEntregaEm ? dataHoraBr(h.ultimaEntregaEm) : '-' }}</td>
              <td>{{ h.falhasSeguidas }}</td>
              <td class="adm-acoes">
                <button type="button" class="adm-icone" :aria-label="`Ver entregas de ${h.evento}`" title="Entregas" @click="abrirEntregas(h)"><i class="mdi mdi-format-list-bulleted" aria-hidden="true"></i></button>
                <button type="button" class="adm-icone perigo" :aria-label="`Cancelar assinatura de ${h.evento}`" title="Cancelar" @click="alvo = h"><i class="mdi mdi-close-circle-outline" aria-hidden="true"></i></button>
              </td>
            </tr>
          </template>
        </tbody>
      </table>
    </div>
    <UiModal v-model="cancelarAberto" titulo="Cancelar assinatura" largura="460px">
      <p class="hk-txt">Cancelar a assinatura de <strong>{{ alvo?.evento }}</strong>? O destino deixa de receber o evento.</p>
      <template #rodape>
        <button type="button" class="adm-btn" @click="alvo = null">Voltar</button>
        <button type="button" class="adm-btn perigo" @click="cancelar">Cancelar assinatura</button>
      </template>
    </UiModal>
    <UiModal v-model="entregasAberto" :titulo="`Entregas: ${verEntregas?.evento ?? ''}`" largura="720px">
      <div v-if="carregandoEntregas" class="adm-vazio" role="status">Carregando...</div>
      <div v-else-if="erroEntregas" class="adm-erro" role="alert">{{ erroEntregas }}</div>
      <div v-else-if="!entregas.length" class="adm-vazio">Nenhuma entrega ainda.</div>
      <table v-else class="adm-tabela">
        <thead><tr><th>Quando</th><th>Registro</th><th>Situação</th><th>Tentativas</th><th>Erro</th></tr></thead>
        <tbody>
          <tr v-for="e in entregas" :key="e.id">
            <td>{{ dataHoraBr(e.criadoEm) }}</td>
            <td>#{{ e.registroId }}</td>
            <td>{{ ROTULO_STATUS_ENTREGA[e.status] }}<template v-if="e.ultimoStatusHttp"> (HTTP {{ e.ultimoStatusHttp }})</template></td>
            <td>{{ e.tentativas }}</td>
            <td>{{ e.ultimoErro || '-' }}</td>
          </tr>
        </tbody>
      </table>
      <template #rodape><button type="button" class="adm-btn primario" @click="verEntregas = null">Fechar</button></template>
    </UiModal>
  </div>
</template>
<style scoped>
.hk-exemplo { background: var(--bg-secondary); border: 1px solid var(--border); border-radius: 8px; padding: 10px 12px; font-size: 12px; overflow: auto; margin: 0 0 12px; }
.hk-txt { font-size: 14px; color: var(--text-secondary); line-height: 1.5; }
code { background: var(--bg-secondary); padding: 1px 5px; border-radius: 4px; font-size: 12px; }
</style>
