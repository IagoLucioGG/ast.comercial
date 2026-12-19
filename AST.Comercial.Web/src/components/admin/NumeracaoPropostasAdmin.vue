<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { apiRequest } from '@/services/api'
import { useToast } from '@/composables/useToast'
import './comum/admin-comum.css'

/** Prefixo e próximo número de propostas e documentos (código PRO-252-1). */
interface Numeracao { tipo: string; prefixo: string; proximoNumero: number }

const toast = useToast()
const itens = ref<Numeracao[]>([])
const carregando = ref(true)
const erro = ref('')
const ROTULOS: Record<string, string> = { Proposta: 'Propostas', Documento: 'Documentos (contratos, termos...)' }

async function carregar() {
  carregando.value = true
  erro.value = ''
  try {
    const r = await apiRequest<Numeracao[]>('GET', '/api/numeracao-propostas')
    itens.value = r
    originais.value = Object.fromEntries(r.map((n) => [n.tipo, chave(n)]))
  } catch (e) {
    erro.value = e instanceof Error ? e.message : 'Não foi possível carregar a numeração.'
  } finally {
    carregando.value = false
  }
}

/** Como veio do servidor, para gravar só o que mudou. */
const originais = ref<Record<string, string>>({})
const chave = (n: Numeracao) => `${n.prefixo.trim().toUpperCase()}|${Number(n.proximoNumero)}`
const salvando = ref(false)
const alterados = computed(() => itens.value.filter((n) => originais.value[n.tipo] !== chave(n)))

/** Um botão para os dois tipos: grava só os que mudaram. */
async function salvar() {
  if (!alterados.value.length) { toast.info('Nada mudou.'); return }
  salvando.value = true
  try {
    for (const n of alterados.value) {
      const r = await apiRequest<Numeracao>('PUT', '/api/numeracao-propostas', {
        tipo: n.tipo, prefixo: n.prefixo.trim().toUpperCase(), proximoNumero: Number(n.proximoNumero),
      })
      Object.assign(n, r)
      originais.value[n.tipo] = chave(n)
    }
    toast.success('Numeração salva.')
  } catch (e) {
    toast.error(e instanceof Error ? e.message : 'Não foi possível salvar a numeração.')
  } finally {
    salvando.value = false
  }
}

onMounted(carregar)
</script>

<template>
  <div class="adm-tela">
    <div class="adm-aviso">
      O código de cada proposta é <strong>prefixo-número-revisão</strong> (ex.: PRO-252-1). O número é sequencial por empresa e por
      tipo. Mudar o prefixo vale para as próximas: quem já foi criado mantém o código.
    </div>
    <p v-if="carregando" class="adm-vazio" role="status">Carregando...</p>
    <div v-else-if="erro" class="adm-erro" role="alert">
      <p>{{ erro }}</p>
      <button type="button" class="adm-btn" @click="carregar">Tentar novamente</button>
    </div>
    <form v-else class="adm-form" aria-label="Numeração de propostas" @submit.prevent="salvar">
      <fieldset v-for="n in itens" :key="n.tipo" class="numeracao" :aria-label="`Numeração de ${ROTULOS[n.tipo] ?? n.tipo}`">
        <legend>{{ ROTULOS[n.tipo] ?? n.tipo }}</legend>
        <div class="linha">
          <div class="adm-campo">
            <label :for="`pref-${n.tipo}`">Prefixo</label>
            <input :id="`pref-${n.tipo}`" v-model="n.prefixo" class="adm-input" maxlength="10" pattern="[A-Za-z0-9]{1,10}" />
          </div>
          <div class="adm-campo">
            <label :for="`prox-${n.tipo}`">Próximo número</label>
            <input :id="`prox-${n.tipo}`" v-model.number="n.proximoNumero" class="adm-input" type="number" min="1" />
          </div>
          <span class="adm-ajuda proxima">A próxima será {{ (n.prefixo || '?').toUpperCase() }}-{{ n.proximoNumero }}-1</span>
        </div>
      </fieldset>
      <div><button type="submit" class="adm-btn primario" :disabled="salvando || !alterados.length">{{ salvando ? 'Salvando...' : 'Salvar' }}</button></div>
    </form>
  </div>
</template>

<style scoped>
.numeracao { border: 1px solid var(--border); border-radius: 10px; padding: 12px 14px; margin: 0; }
.numeracao legend { padding: 0 6px; font-size: 14px; font-weight: 600; color: var(--text-primary); }
.linha { display: flex; gap: 14px; align-items: flex-end; flex-wrap: wrap; }
.linha .adm-campo { width: 180px; }
.proxima { padding-bottom: 10px; }
</style>
