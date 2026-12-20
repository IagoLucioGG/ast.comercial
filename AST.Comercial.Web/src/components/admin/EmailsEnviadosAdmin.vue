<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { apiRequest } from '@/services/api'
import { useToast } from '@/composables/useToast'
import { formatarData } from '@/composables/formatosRegionais'
import { msgErro } from './comum/adminApi'
import './comum/admin-comum.css'

interface EmailEnviado {
  id: number; para: string; copia: string | null; copiaOculta: string | null; assunto: string
  origem: string; situacao: string; erro: string | null; enviadoEm: string
}
const ORIGENS: Record<string, string> = { Proposta: 'Proposta', Automacao: 'Automação', Aprovacao: 'Aprovação', Outro: 'Outro' }
const toast = useToast()
const copia = ref('')
const copiaSalva = ref('')
const salvando = ref(false)
const itens = ref<EmailEnviado[]>([])
const carregando = ref(false)
const erro = ref('')
const busca = ref('')
const origem = ref('')
const situacao = ref('')

const copiaValida = computed(() => !copia.value.trim() || /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(copia.value.trim()))
const sujo = computed(() => copia.value.trim().toLowerCase() !== copiaSalva.value)

async function carregarConfiguracao() {
  try {
    const c = await apiRequest<{ emailCopiaOculta: string | null }>('GET', '/api/emails-enviados/configuracao')
    copiaSalva.value = c.emailCopiaOculta ?? ''
    copia.value = copiaSalva.value
  } catch (e) { toast.error(msgErro(e)) }
}

async function carregar() {
  carregando.value = true
  erro.value = ''
  try {
    const q = new URLSearchParams({ top: '200' })
    if (busca.value.trim()) q.set('busca', busca.value.trim())
    if (origem.value) q.set('origem', origem.value)
    if (situacao.value) q.set('situacao', situacao.value)
    itens.value = await apiRequest<EmailEnviado[]>('GET', `/api/emails-enviados?${q}`)
  } catch (e) {
    erro.value = msgErro(e, 'Não foi possível carregar os e-mails enviados.')
  } finally {
    carregando.value = false
  }
}

async function salvar() {
  if (!sujo.value || !copiaValida.value || salvando.value) return
  salvando.value = true
  try {
    const r = await apiRequest<{ emailCopiaOculta: string | null }>('PUT', '/api/emails-enviados/configuracao', { email: copia.value.trim() })
    copiaSalva.value = r.emailCopiaOculta ?? ''
    copia.value = copiaSalva.value
    toast.success(copiaSalva.value ? 'Cópia oculta ativada.' : 'Cópia oculta desativada.')
  } catch (e) {
    toast.error(msgErro(e))
  } finally {
    salvando.value = false
  }
}

onMounted(() => { void carregarConfiguracao(); void carregar() })
</script>

<template>
  <div class="adm-tela">
    <form class="em-config" @submit.prevent="salvar">
      <div class="adm-campo">
        <label for="em-copia">Enviar cópia oculta dos e-mails do sistema para</label>
        <div class="em-linha">
          <input id="em-copia" v-model="copia" class="adm-input" type="email" maxlength="254" placeholder="arquivo@suaempresa.com.br" :aria-invalid="!copiaValida" />
          <button type="submit" class="adm-btn primario" :disabled="!sujo || !copiaValida || salvando">{{ salvando ? 'Salvando...' : 'Salvar' }}</button>
        </div>
        <small class="em-ajuda">Propostas, avisos de aprovação e e-mails das automações chegam também a este endereço, sem aparecer para o destinatário. Vazio: sem cópia.</small>
        <span v-if="!copiaValida" class="adm-invalido" role="alert">E-mail inválido.</span>
      </div>
    </form>

    <div class="adm-barra">
      <div class="adm-busca">
        <i class="mdi mdi-magnify" aria-hidden="true"></i>
        <input v-model="busca" type="search" placeholder="Buscar por destinatário ou assunto" aria-label="Buscar e-mails enviados" @keyup.enter="carregar" />
      </div>
      <select v-model="origem" class="adm-select em-filtro" aria-label="Origem" @change="carregar">
        <option value="">Todas as origens</option>
        <option v-for="(rotulo, chave) in ORIGENS" :key="chave" :value="chave">{{ rotulo }}</option>
      </select>
      <select v-model="situacao" class="adm-select em-filtro" aria-label="Situação" @change="carregar">
        <option value="">Todas as situações</option>
        <option value="Enviado">Enviado</option>
        <option value="Falhou">Falhou</option>
      </select>
      <button type="button" class="adm-btn" @click="carregar"><i class="mdi mdi-refresh" aria-hidden="true"></i> Atualizar</button>
      <span class="adm-total">{{ itens.length }} e-mail(s)</span>
    </div>

    <div v-if="carregando" class="adm-vazio">Carregando...</div>
    <div v-else-if="erro" class="adm-erro">{{ erro }}<br /><button class="adm-btn" @click="carregar">Tentar novamente</button></div>
    <div v-else-if="!itens.length" class="adm-vazio">Nenhum e-mail enviado ainda.</div>
    <div v-else class="adm-tabela-wrap">
      <table class="adm-tabela">
        <thead><tr><th>Quando</th><th>Para</th><th>Assunto</th><th>Origem</th><th>Situação</th></tr></thead>
        <tbody>
          <tr v-for="e in itens" :key="e.id">
            <td>{{ formatarData(e.enviadoEm, true) }}</td>
            <td class="adm-principal">{{ e.para }}<small v-if="e.copiaOculta" class="em-cco"> · Cco: {{ e.copiaOculta }}</small></td>
            <td>{{ e.assunto }}</td>
            <td>{{ ORIGENS[e.origem] ?? e.origem }}</td>
            <td><span class="adm-dot" :class="{ on: e.situacao === 'Enviado' }"></span>{{ e.situacao === 'Enviado' ? 'Enviado' : 'Falhou' }}<small v-if="e.erro" class="em-cco" :title="e.erro"> · {{ e.erro }}</small></td>
          </tr>
        </tbody>
      </table>
    </div>
    <p class="em-nota">O registro guarda só quem recebeu, o assunto, a data, a origem e a situação. O corpo e os anexos não são guardados.</p>
  </div>
</template>

<style scoped>
.em-config { max-width: 720px; }
.em-linha { display: flex; gap: 8px; }
.em-ajuda, .em-nota { font-size: 12px; color: var(--text-muted); line-height: 1.4; margin: 0; }
.em-filtro { width: auto; }
.em-cco { color: var(--text-muted); }
</style>
