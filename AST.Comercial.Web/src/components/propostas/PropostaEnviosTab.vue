<script setup lang="ts">
import { ref, watch } from 'vue'
import UiBadge from '@/components/ui/UiBadge.vue'
import { odataRequest } from '@/services/api'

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
            <td><i class="mdi" :class="CANAL[e.canal]?.icone"></i> {{ CANAL[e.canal]?.rotulo ?? e.canal }}<span v-if="e.comPdf" class="mudo"> · com PDF</span></td>
            <td class="para">{{ e.destinatarios || '—' }}<span v-if="e.copia" class="mudo"> (cópia: {{ e.copia }})</span></td>
            <td>{{ e.usuarioNome || '—' }}</td>
            <td>
              <UiBadge :tom="e.situacao === 'Falhou' ? 'perigo' : 'sucesso'">{{ e.situacao === 'Falhou' ? 'Falhou' : 'Enviado' }}</UiBadge>
              <div v-if="e.erro" class="erro pequeno">{{ e.erro }}</div>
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
.aberturas h3 { margin: 0 0 6px; font-size: 13px; }
.aberturas ul { margin: 0; padding-left: 18px; color: var(--text-secondary); }
</style>
