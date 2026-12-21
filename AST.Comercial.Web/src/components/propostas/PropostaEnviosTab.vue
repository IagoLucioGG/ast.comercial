<script setup lang="ts">
import { ref, watch } from 'vue'
import UiBadge from '@/components/ui/UiBadge.vue'
import { odataRequest } from '@/services/api'
import { useToast } from '@/composables/useToast'

/** Envios da proposta (e-mail, WhatsApp, link) e aberturas do link pelo cliente. */
const props = defineProps<{ propostaId: number; versao?: number }>()

interface Envio {
  id: number; canal: string; destinatarios: string | null; copia: string | null; assunto: string | null; comPdf: boolean
  situacao: string; erro: string | null; usuarioNome: string | null; criadoEm: string; aberturas: number
  primeiraAberturaEm: string | null; ultimaAberturaEm: string | null
}
interface Abertura { em: string; navegador: string | null; canal: string | null }
interface Envios { envios: Envio[]; aberturas: number; ultimaAbertura: string | null; ultimasAberturas: Abertura[] }

const dados = ref<Envios | null>(null)
const carregando = ref(true)
const erro = ref('')

async function carregar() {
  carregando.value = true
  erro.value = ''
  try { dados.value = await odataRequest<Envios>('GET', `Propostas(${props.propostaId})/Envios`) }
  catch (e) { erro.value = e instanceof Error ? e.message : 'Não foi possível carregar os envios.' }
  finally { carregando.value = false }
}

const quando = (iso: string | null) => (iso ? new Date(iso).toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'short' }) : '—')
const CANAL: Record<string, { rotulo: string; icone: string }> = {
  Email: { rotulo: 'E-mail', icone: 'mdi-email-outline' }, WhatsApp: { rotulo: 'WhatsApp', icone: 'mdi-whatsapp' }, Link: { rotulo: 'Link', icone: 'mdi-link-variant' },
}
/** "Mozilla/5.0 (Windows NT 10.0...) Chrome/..." → "Chrome · Windows". */
function navegador(ua: string | null) {
  if (!ua) return 'Navegador desconhecido'
  const nome = /Edg\//.test(ua) ? 'Edge' : /OPR\//.test(ua) ? 'Opera' : /Chrome\//.test(ua) ? 'Chrome' : /Firefox\//.test(ua) ? 'Firefox' : /Safari\//.test(ua) ? 'Safari' : 'Navegador'
  const sistema = /Android/.test(ua) ? 'Android' : /iPhone|iPad/.test(ua) ? 'iOS' : /Windows/.test(ua) ? 'Windows' : /Mac OS/.test(ua) ? 'macOS' : /Linux/.test(ua) ? 'Linux' : ''
  return sistema ? `${nome} · ${sistema}` : nome
}

/** "5511987654321" → "+55 (11) 98765-4321"; outros formatos ficam como vieram. */
function telefone(t: string | null): string {
  const d = (t ?? '').replace(/\D/g, '')
  const m = /^55(\d{2})(\d{4,5})(\d{4})$/.exec(d)
  return m ? `+55 (${m[1]}) ${m[2]}-${m[3]}` : (t ?? '')
}
const para = (e: Envio) => (e.canal === 'WhatsApp' ? telefone(e.destinatarios) : e.destinatarios) || '—'

/** O sistema só sabe que o e-mail saiu; WhatsApp e link dependem do vendedor terminar o envio. */
function situacao(e: Envio): { rotulo: string; tom: 'perigo' | 'sucesso' | 'info' } {
  if (e.situacao === 'Falhou') return { rotulo: 'Falhou', tom: 'perigo' }
  if (e.canal === 'WhatsApp') return { rotulo: 'Aberto no WhatsApp', tom: 'info' }
  if (e.canal === 'Link') return { rotulo: 'Link copiado', tom: 'info' }
  return { rotulo: 'Enviado', tom: 'sucesso' }
}

const emit = defineEmits<{ reenviado: [] }>()
const toast = useToast()
const reenviando = ref<number | null>(null)
async function reenviar(e: Envio) {
  reenviando.value = e.id
  try {
    await odataRequest('POST', `Propostas(${props.propostaId})/Reenviar`, { envioId: e.id, origem: window.location.origin })
    toast.success('E-mail reenviado.')
    emit('reenviado')
    await carregar()
  } catch (err) {
    toast.error(err instanceof Error ? err.message : 'Não foi possível reenviar.')
    await carregar()
  } finally {
    reenviando.value = null
  }
}

watch(() => [props.propostaId, props.versao], carregar, { immediate: true })
</script>

<template>
  <div class="envios">
    <p v-if="carregando" class="mudo" role="status">Carregando envios...</p>
    <p v-else-if="erro" class="erro" role="alert">{{ erro }}</p>
    <template v-else-if="dados">
      <p class="resumo" role="status">
        <template v-if="dados.aberturas > 0">O cliente abriu a proposta <strong>{{ dados.aberturas === 1 ? '1 vez' : `${dados.aberturas} vezes` }}</strong>; a última em {{ quando(dados.ultimaAbertura) }}.</template>
        <template v-else-if="dados.envios.length">O cliente ainda não abriu a proposta.</template>
        <template v-else>A proposta ainda não foi enviada. Use <strong>Enviar</strong> para mandar por e-mail, WhatsApp ou link.</template>
      </p>

      <table v-if="dados.envios.length" class="tabela" aria-label="Envios da proposta">
        <thead><tr><th>Quando</th><th>Como</th><th>Para</th><th>Por</th><th>Situação</th><th>Aberturas</th></tr></thead>
        <tbody>
          <tr v-for="e in dados.envios" :key="e.id">
            <td>{{ quando(e.criadoEm) }}</td>
            <td><i aria-hidden="true" class="mdi" :class="CANAL[e.canal]?.icone"></i> {{ CANAL[e.canal]?.rotulo ?? e.canal }}<span v-if="e.comPdf" class="mudo"> · com PDF</span></td>
            <td class="para">{{ para(e) }}<span v-if="e.copia" class="mudo"> (cópia: {{ e.copia }})</span></td>
            <td>{{ e.usuarioNome || '—' }}</td>
            <td>
              <UiBadge :tom="situacao(e).tom">{{ situacao(e).rotulo }}</UiBadge>
              <div v-if="e.erro" class="erro pequeno">{{ e.erro }}</div>
              <button
                v-if="e.situacao === 'Falhou' && e.canal === 'Email'" type="button" class="reenviar" :disabled="reenviando !== null"
                @click="reenviar(e)"
              ><i class="mdi mdi-refresh" aria-hidden="true"></i> {{ reenviando === e.id ? 'Reenviando...' : 'Reenviar' }}</button>
            </td>
            <td>
              <template v-if="e.aberturas">{{ e.aberturas }} · última {{ quando(e.ultimaAberturaEm) }}</template>
              <span v-else class="mudo">Não aberto</span>
            </td>
          </tr>
        </tbody>
      </table>

      <section v-if="dados.ultimasAberturas.length" class="aberturas" aria-label="Aberturas do link">
        <h3>Aberturas recentes</h3>
        <ul>
          <li v-for="(a, i) in dados.ultimasAberturas" :key="i">{{ quando(a.em) }} · {{ navegador(a.navegador) }}<span v-if="a.canal" class="mudo"> · pelo {{ CANAL[a.canal]?.rotulo ?? a.canal }}</span></li>
        </ul>
      </section>
    </template>
  </div>
</template>

<style scoped>
.envios { display: flex; flex-direction: column; gap: 14px; font-size: 13px; }
.mudo { color: var(--text-muted); }
.erro { color: var(--danger); margin: 0; }
.erro.pequeno { font-size: 11px; margin-top: 4px; }
.resumo { margin: 0; }
.tabela { width: 100%; border-collapse: collapse; }
.tabela th { text-align: left; font-size: 11px; font-weight: 600; color: var(--text-muted); text-transform: uppercase; letter-spacing: .04em; padding: 6px 8px; border-bottom: 1px solid var(--border); }
.tabela td { padding: 8px; border-bottom: 1px solid var(--border); vertical-align: top; }
.para { overflow-wrap: anywhere; }
.reenviar { display: inline-flex; align-items: center; gap: 4px; margin-top: 6px; padding: 4px 10px; border-radius: 6px; border: 1px solid var(--border); background: var(--bg-elevated); color: var(--text-primary); font-size: 12px; cursor: pointer; font-family: inherit; }
.reenviar:hover:not(:disabled) { border-color: var(--accent); }
.reenviar:disabled { opacity: .5; cursor: default; }
.aberturas h3 { margin: 0 0 6px; font-size: 13px; }
.aberturas ul { margin: 0; padding-left: 18px; color: var(--text-secondary); }
</style>
