<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { apiRequest } from '@/services/api'
import { useToast } from '@/composables/useToast'
import './comum/admin-comum.css'

/** Prefixo e próximo número de propostas e documentos (código PRO-252-1). */
interface Numeracao { tipo: string; prefixo: string; proximoNumero: number }

const toast = useToast()
const itens = ref<(Numeracao & { salvando: boolean })[]>([])
const carregando = ref(true)
const erro = ref('')
const ROTULOS: Record<string, string> = { Proposta: 'Propostas', Documento: 'Documentos (contratos, termos...)' }

async function carregar() {
  carregando.value = true
  erro.value = ''
  try {
    const r = await apiRequest<Numeracao[]>('GET', '/api/numeracao-propostas')
    itens.value = r.map((x) => ({ ...x, salvando: false }))
  } catch (e) {
    erro.value = e instanceof Error ? e.message : 'Não foi possível carregar a numeração.'
  } finally {
    carregando.value = false
  }
}

async function salvar(n: Numeracao & { salvando: boolean }) {
  n.salvando = true
  try {
    const r = await apiRequest<Numeracao>('PUT', '/api/numeracao-propostas', {
      tipo: n.tipo, prefixo: n.prefixo.trim().toUpperCase(), proximoNumero: Number(n.proximoNumero),
    })
    Object.assign(n, r)
    toast.success('Numeração salva.')
  } catch (e) {
    toast.error(e instanceof Error ? e.message : 'Não foi possível salvar a numeração.')
  } finally {
    n.salvando = false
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
    <form v-for="n in itens" v-else :key="n.tipo" class="adm-form numeracao" :aria-label="`Numeração de ${ROTULOS[n.tipo] ?? n.tipo}`" @submit.prevent="salvar(n)">
      <h4>{{ ROTULOS[n.tipo] ?? n.tipo }}</h4>
      <div class="adm-form-grade">
        <div class="adm-campo">
          <label :for="`pref-${n.tipo}`">Prefixo</label>
          <input :id="`pref-${n.tipo}`" v-model="n.prefixo" class="adm-input" maxlength="10" pattern="[A-Za-z0-9]{1,10}" />
        </div>
        <div class="adm-campo">
          <label :for="`prox-${n.tipo}`">Próximo número</label>
          <input :id="`prox-${n.tipo}`" v-model.number="n.proximoNumero" class="adm-input" type="number" min="1" />
        </div>
        <div class="adm-campo">
          <span class="adm-ajuda">A próxima será {{ (n.prefixo || '?').toUpperCase() }}-{{ n.proximoNumero }}-1</span>
          <button type="submit" class="adm-btn primario" :disabled="n.salvando">{{ n.salvando ? 'Salvando...' : 'Salvar' }}</button>
        </div>
      </div>
    </form>
  </div>
</template>

<style scoped>
.numeracao { margin-top: 14px; }
.numeracao h4 { margin: 0 0 8px; font-size: 14px; color: var(--text-primary); }
</style>
