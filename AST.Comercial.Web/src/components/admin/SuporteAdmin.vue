<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { apiRequest } from '@/services/api'
import { useToast } from '@/composables/useToast'
import { formatarData } from '@/composables/formatosRegionais'
import { msgErro } from './comum/adminApi'
import './comum/admin-comum.css'

interface Liberacao {
  id: number; motivo: string; modo: string; inicioEm: string; expiraEm: string; situacao: string; liberadoPor: string
  revogadaEm: string | null; revogadaPor: string | null; porPolitica: boolean; ultimoAcessoEm: string | null
}
interface Evento { id: number; liberacaoId: number | null; em: string; tipo: string; autor: string; detalhe: string | null }
const TIPOS: Record<string, string> = {
  Liberada: 'Liberada', Revogada: 'Revogada', Entrada: 'Entrada do suporte', Negada: 'Entrada negada',
  Requisicao: 'Acesso', Bloqueada: 'Bloqueado', Politica: 'Política',
}
const toast = useToast()
const politica = ref('PedirLiberacao')
const liberacoes = ref<Liberacao[]>([])
const eventos = ref<Evento[]>([])
const carregando = ref(false)
const erro = ref('')
const horas = ref(4)
const motivo = ref('')
const modo = ref<'SomenteLeitura' | 'LeituraEscrita'>('SomenteLeitura')
const salvando = ref(false)
const verTrilha = ref<number | null>(null)

const vigente = computed(() => liberacoes.value.find((l) => l.situacao === 'Vigente') ?? null)
const motivoOk = computed(() => motivo.value.trim().length >= 5)
const horasOk = computed(() => Number.isInteger(horas.value) && horas.value >= 1 && horas.value <= 72)
const modoRotulo = (m: string) => (m === 'SomenteLeitura' ? 'Somente leitura' : 'Leitura e escrita')

async function carregar() {
  carregando.value = true
  erro.value = ''
  try {
    const [p, l, e] = await Promise.all([
      apiRequest<{ politica: string }>('GET', '/api/suporte/politica'),
      apiRequest<Liberacao[]>('GET', '/api/suporte/liberacoes'),
      apiRequest<Evento[]>('GET', '/api/suporte/eventos?top=100'),
    ])
    politica.value = p.politica
    liberacoes.value = l
    eventos.value = e
  } catch (e) {
    erro.value = msgErro(e, 'Não foi possível carregar o acesso do suporte.')
  } finally {
    carregando.value = false
  }
}
onMounted(carregar)

async function salvarPolitica() {
  try {
    await apiRequest('PUT', '/api/suporte/politica', { politica: politica.value })
    toast.success('Política do suporte salva.')
    await carregar()
  } catch (e) { toast.error(msgErro(e)); await carregar() }
}

async function liberar() {
  if (!motivoOk.value || !horasOk.value || salvando.value) return
  salvando.value = true
  try {
    await apiRequest('POST', '/api/suporte/liberacoes', { horas: horas.value, motivo: motivo.value.trim(), modo: modo.value })
    motivo.value = ''
    toast.success('Acesso do suporte liberado.')
    await carregar()
  } catch (e) {
    toast.error(msgErro(e))
  } finally {
    salvando.value = false
  }
}

async function revogar(l: Liberacao) {
  try {
    await apiRequest('POST', `/api/suporte/liberacoes/${l.id}/revogar`)
    toast.success('Acesso do suporte revogado.')
    await carregar()
  } catch (e) { toast.error(msgErro(e)) }
}

const eventosVisiveis = computed(() => (verTrilha.value === null ? eventos.value : eventos.value.filter((e) => e.liberacaoId === verTrilha.value)))
</script>

<template>
  <div class="adm-tela su-tela">
    <div v-if="carregando && !liberacoes.length" class="adm-vazio">Carregando...</div>
    <div v-else-if="erro" class="adm-erro">{{ erro }}<br /><button class="adm-btn" @click="carregar">Tentar novamente</button></div>
    <template v-else>
      <fieldset class="su-bloco">
        <legend>Política</legend>
        <div class="adm-campo">
          <label for="su-politica">Acesso do suporte à sua conta</label>
          <select id="su-politica" v-model="politica" class="adm-select" @change="salvarPolitica">
            <option value="PedirLiberacao">Pedir liberação (padrão)</option>
            <option value="Permitir">Permitir acesso do suporte (somente leitura)</option>
          </select>
          <small class="su-ajuda">Pedir liberação: o suporte só entra depois que você liberar, por tempo limitado. Permitir: o suporte entra por 4 horas só para consultar, sem pedir. Em qualquer caso, tudo fica registrado.</small>
        </div>
      </fieldset>

      <fieldset class="su-bloco">
        <legend>Liberar acesso</legend>
        <div v-if="vigente" class="su-vigente" role="status">
          <div>
            <strong>Liberação vigente até {{ formatarData(vigente.expiraEm, true) }}</strong>
            <small>{{ modoRotulo(vigente.modo) }} · {{ vigente.porPolitica ? 'pela política da empresa' : `liberada por ${vigente.liberadoPor}` }} · {{ vigente.motivo }}</small>
          </div>
          <button type="button" class="adm-btn perigo" @click="revogar(vigente)">Revogar agora</button>
        </div>
        <form v-else class="su-form" @submit.prevent="liberar">
          <div class="adm-campo su-horas">
            <label for="su-horas">Por quantas horas</label>
            <input id="su-horas" v-model.number="horas" class="adm-input" type="number" min="1" max="72" :aria-invalid="!horasOk" />
          </div>
          <div class="adm-campo su-modo">
            <label for="su-modo">Modo</label>
            <select id="su-modo" v-model="modo" class="adm-select">
              <option value="SomenteLeitura">Somente leitura</option>
              <option value="LeituraEscrita">Leitura e escrita</option>
            </select>
          </div>
          <div class="adm-campo su-motivo">
            <label for="su-motivo">Motivo</label>
            <input id="su-motivo" v-model="motivo" class="adm-input" type="text" maxlength="300" placeholder="Ex.: investigar erro ao gerar proposta" />
          </div>
          <button type="submit" class="adm-btn primario" :disabled="!motivoOk || !horasOk || salvando">{{ salvando ? 'Liberando...' : 'Liberar acesso' }}</button>
        </form>
        <small class="su-ajuda">Você pode revogar a qualquer momento: a sessão do suporte termina na próxima ação. Em somente leitura, o servidor recusa qualquer alteração.</small>
      </fieldset>

      <section class="su-bloco su-lista" aria-label="Liberações">
        <h3>Liberações</h3>
        <div v-if="!liberacoes.length" class="adm-vazio">Nenhuma liberação até agora.</div>
        <div v-else class="adm-tabela-wrap">
          <table class="adm-tabela">
            <thead><tr><th>Início</th><th>Validade</th><th>Modo</th><th>Motivo</th><th>Situação</th><th></th></tr></thead>
            <tbody>
              <tr v-for="l in liberacoes" :key="l.id">
                <td>{{ formatarData(l.inicioEm, true) }}</td>
                <td>{{ formatarData(l.expiraEm, true) }}</td>
                <td>{{ modoRotulo(l.modo) }}</td>
                <td class="adm-principal">{{ l.motivo }}<small class="su-mut"> · {{ l.liberadoPor }}</small></td>
                <td><span class="adm-dot" :class="{ on: l.situacao === 'Vigente' }"></span>{{ l.situacao === 'Vigente' ? 'Vigente' : l.situacao === 'Revogada' ? 'Revogada' : 'Expirada' }}</td>
                <td class="adm-acoes">
                  <button type="button" class="adm-btn" @click="verTrilha = verTrilha === l.id ? null : l.id">{{ verTrilha === l.id ? 'Ver tudo' : 'Ver registro' }}</button>
                  <button v-if="l.situacao === 'Vigente'" type="button" class="adm-btn perigo" @click="revogar(l)">Revogar</button>
                </td>
              </tr>
            </tbody>
          </table>
        </div>
      </section>

      <section class="su-bloco su-lista" aria-label="Registro de acessos">
        <h3>Registro de acessos do suporte</h3>
        <div v-if="!eventosVisiveis.length" class="adm-vazio">Nenhum registro.</div>
        <div v-else class="adm-tabela-wrap su-trilha">
          <table class="adm-tabela">
            <thead><tr><th>Quando</th><th>Evento</th><th>Quem</th><th>Detalhe</th></tr></thead>
            <tbody>
              <tr v-for="e in eventosVisiveis" :key="e.id">
                <td>{{ formatarData(e.em, true) }}</td>
                <td>{{ TIPOS[e.tipo] ?? e.tipo }}</td>
                <td class="adm-principal">{{ e.autor }}</td>
                <td>{{ e.detalhe }}</td>
              </tr>
            </tbody>
          </table>
        </div>
      </section>
    </template>
  </div>
</template>

<style scoped>
.su-tela { overflow-y: auto; }
.su-bloco { border: 1px solid var(--border); border-radius: 10px; padding: 14px 16px; display: flex; flex-direction: column; gap: 12px; max-width: 960px; min-width: 0; }
.su-bloco legend { padding: 0 6px; font-size: 12px; color: var(--text-muted); }
.su-bloco h3 { margin: 0; font-size: 14px; color: var(--text-primary); }
.su-ajuda, .su-mut { font-size: 12px; color: var(--text-muted); line-height: 1.4; }
.su-form { display: flex; gap: 10px; align-items: flex-end; flex-wrap: wrap; }
.su-horas { width: 120px; }
.su-modo { width: 190px; }
.su-motivo { flex: 1 1 260px; }
.su-vigente { display: flex; justify-content: space-between; align-items: center; gap: 12px; padding: 10px 12px; border-radius: 8px; background: var(--ok-soft); }
.su-vigente strong { display: block; font-size: 13px; color: var(--text-primary); }
.su-vigente small { display: block; font-size: 12px; color: var(--text-secondary); margin-top: 2px; }
.su-lista .adm-tabela-wrap { flex: none; max-height: 280px; }
.su-trilha { max-height: 320px; }
</style>
