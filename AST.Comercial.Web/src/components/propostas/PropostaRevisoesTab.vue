<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import UiBadge from '@/components/ui/UiBadge.vue'
import { odataRequest, montarQuery } from '@/services/api'
import { listarTodos, statusAprovacaoVisual, type ItemProposta, type ParcelaProposta, type Proposta } from '@/composables/usePropostaApi'
import { formatarMoeda } from '@/composables/usePropostaTotais'
import { compararRevisoes, type ComparacaoRevisoes, type LadoRevisao } from './compararRevisoes'

/** Revisões do mesmo número (PRO-252-1, -2, -3...) e comparação entre duas delas. */
const props = defineProps<{ propostaId: number; moeda: string; versao?: number }>()

interface Revisao {
  id: number; revisao: number; codigo: string; titulo: string | null; valor: number | null; statusAprovacao: string | null
  statusResposta: string; compartilhada: boolean; criadoEm: string; responsavelNome: string | null; atual: boolean
}

const revisoes = ref<Revisao[]>([])
const carregando = ref(true)
const erro = ref('')
const de = ref<number | null>(null)
const para = ref<number | null>(null)
const comparando = ref(false)
const erroComparacao = ref('')
const resultado = ref<ComparacaoRevisoes | null>(null)
const rotuloResultado = ref('')

async function carregar() {
  carregando.value = true
  erro.value = ''
  try {
    revisoes.value = await odataRequest<Revisao[]>('GET', `Propostas(${props.propostaId})/Revisoes`)
    // Padrão: a revisão aberta contra a anterior a ela (ou a anterior contra a atual, se esta é a primeira).
    const i = Math.max(0, revisoes.value.findIndex((r) => r.id === props.propostaId))
    const aberta = revisoes.value[i]
    const anterior = revisoes.value[i + 1] ?? null
    if (anterior && aberta) { de.value = anterior.id; para.value = aberta.id }
    else if (aberta && i > 0) { de.value = aberta.id; para.value = revisoes.value[i - 1]!.id }
    else { de.value = null; para.value = null }
    resultado.value = null
    // Já mostra o que mudou da revisão anterior para esta; o vendedor pode trocar as revisões e comparar de novo.
    if (de.value && para.value) void comparar()
  } catch (e) {
    erro.value = e instanceof Error ? e.message : 'Não foi possível carregar as revisões.'
  } finally {
    carregando.value = false
  }
}

async function lado(id: number): Promise<LadoRevisao> {
  const [proposta, itens, parcelas] = await Promise.all([
    odataRequest<Proposta>('GET', `Propostas(${id})`),
    listarTodos<ItemProposta>(`Propostas@Produtos${montarQuery({ $filter: `PropostaId eq ${id}`, $orderby: 'Ordem,Id' })}`),
    listarTodos<ParcelaProposta>(`Propostas@Parcelas${montarQuery({ $filter: `PropostaId eq ${id}`, $orderby: 'Numero,Id' })}`),
  ])
  return { proposta, itens, parcelas }
}

const codigoDe = (id: number | null) => revisoes.value.find((r) => r.id === id)?.codigo ?? ''

async function comparar() {
  if (!de.value || !para.value || de.value === para.value) return
  comparando.value = true
  erroComparacao.value = ''
  try {
    const [a, b] = await Promise.all([lado(de.value), lado(para.value)])
    resultado.value = compararRevisoes(a, b, (v) => formatarMoeda(v ?? 0, props.moeda))
    rotuloResultado.value = `${codigoDe(de.value)} → ${codigoDe(para.value)}`
  } catch (e) {
    erroComparacao.value = e instanceof Error ? e.message : 'Não foi possível comparar as revisões.'
  } finally {
    comparando.value = false
  }
}

const podeComparar = computed(() => revisoes.value.length > 1)
const SITUACAO: Record<string, { rotulo: string; tom: 'sucesso' | 'perigo' | 'aviso' }> = {
  incluido: { rotulo: 'Incluído', tom: 'sucesso' }, removido: { rotulo: 'Removido', tom: 'perigo' }, alterado: { rotulo: 'Alterado', tom: 'aviso' },
}
const RESPOSTA: Record<string, string> = { Aguardando: 'Aguardando', Aceita: 'Aceita pelo cliente', Recusada: 'Recusada pelo cliente' }
function aprovacao(s: string | null) {
  return s ? statusAprovacaoVisual(s) : { rotulo: 'Sem aprovação necessária', tom: 'neutro' as const }
}
const dataBR = (iso: string) => new Date(iso).toLocaleDateString('pt-BR')

watch(() => [props.propostaId, props.versao], carregar, { immediate: true })
</script>

<template>
  <div class="revisoes">
    <p v-if="carregando" class="mudo" role="status">Carregando revisões...</p>
    <p v-else-if="erro" class="erro" role="alert">{{ erro }} <button type="button" class="btn" @click="carregar">Tentar novamente</button></p>
    <template v-else>
      <table class="tabela" aria-label="Revisões da proposta">
        <thead>
          <tr><th>Código</th><th>Criada em</th><th>Responsável</th><th class="num">Valor</th><th>Aprovação</th><th>Resposta</th><th></th></tr>
        </thead>
        <tbody>
          <tr v-for="r in revisoes" :key="r.id" :class="{ aberta: r.id === propostaId }">
            <td>
              <strong>{{ r.codigo }}</strong>
              <UiBadge v-if="r.atual" tom="info">Atual</UiBadge>
            </td>
            <td>{{ dataBR(r.criadoEm) }}</td>
            <td>{{ r.responsavelNome || '—' }}</td>
            <td class="num">{{ formatarMoeda(r.valor ?? 0, moeda) }}</td>
            <td><UiBadge :tom="aprovacao(r.statusAprovacao).tom">{{ aprovacao(r.statusAprovacao).rotulo }}</UiBadge></td>
            <td>{{ RESPOSTA[r.statusResposta] ?? r.statusResposta }}<template v-if="r.compartilhada"> · enviada</template></td>
            <td>
              <span v-if="r.id === propostaId" class="mudo">Você está aqui</span>
              <RouterLink v-else :to="`/propostas/${r.id}`">Abrir</RouterLink>
            </td>
          </tr>
        </tbody>
      </table>

      <p v-if="!podeComparar" class="mudo">Esta proposta ainda não tem outras revisões. Use <strong>Revisar</strong> para criar a próxima, mantendo esta como histórico.</p>

      <section v-else class="comparar" aria-label="Comparar revisões">
        <h3>Comparar revisões</h3>
        <div class="seletores">
          <label>De <select v-model="de" aria-label="Revisão de origem"><option v-for="r in revisoes" :key="r.id" :value="r.id">{{ r.codigo }}</option></select></label>
          <label>Para <select v-model="para" aria-label="Revisão de destino"><option v-for="r in revisoes" :key="r.id" :value="r.id">{{ r.codigo }}</option></select></label>
          <button type="button" class="btn primario" :disabled="comparando || !de || !para || de === para" @click="comparar">
            {{ comparando ? 'Comparando...' : 'Comparar' }}
          </button>
        </div>
        <p v-if="erroComparacao" class="erro" role="alert">{{ erroComparacao }}</p>

        <div v-if="resultado" class="resultado" role="region" :aria-label="`Diferenças ${rotuloResultado}`">
          <p class="titulo-resultado">{{ rotuloResultado }}</p>
          <p v-if="resultado.iguais" class="mudo">As duas revisões têm o mesmo conteúdo.</p>
          <template v-else>
            <table v-if="resultado.campos.length" class="tabela" aria-label="Condições alteradas">
              <thead><tr><th>Condição</th><th>Antes</th><th>Depois</th></tr></thead>
              <tbody><tr v-for="c in resultado.campos" :key="c.rotulo"><td>{{ c.rotulo }}</td><td class="antes">{{ c.antes }}</td><td class="depois">{{ c.depois }}</td></tr></tbody>
            </table>
            <ul v-if="resultado.itens.length" class="itens" aria-label="Itens alterados">
              <li v-for="(d, i) in resultado.itens" :key="i">
                <UiBadge :tom="SITUACAO[d.situacao]!.tom">{{ SITUACAO[d.situacao]!.rotulo }}</UiBadge>
                <strong>{{ d.descricao }}</strong>
                <span v-if="d.mudancas.length" class="mudancas">{{ d.mudancas.join(' · ') }}</span>
              </li>
            </ul>
            <table v-if="resultado.parcelas.length" class="tabela" aria-label="Parcelas alteradas">
              <thead><tr><th>Parcela</th><th>Antes</th><th>Depois</th></tr></thead>
              <tbody><tr v-for="p in resultado.parcelas" :key="p.numero"><td>{{ p.numero }}ª</td><td class="antes">{{ p.antes }}</td><td class="depois">{{ p.depois }}</td></tr></tbody>
            </table>
          </template>
        </div>
      </section>
    </template>
  </div>
</template>

<style scoped>
.revisoes { display: flex; flex-direction: column; gap: 16px; font-size: 13px; }
.mudo { color: var(--text-muted); margin: 0; }
.erro { color: var(--danger); margin: 0; }
.tabela { width: 100%; border-collapse: collapse; }
.tabela th { text-align: left; font-size: 11px; font-weight: 600; color: var(--text-muted); text-transform: uppercase; letter-spacing: .04em; padding: 6px 8px; border-bottom: 1px solid var(--border); }
.tabela td { padding: 8px; border-bottom: 1px solid var(--border); vertical-align: middle; }
.tabela td strong { margin-right: 6px; }
.tabela .num { text-align: right; font-variant-numeric: tabular-nums; }
.tabela tr.aberta td { background: var(--bg-elevated); }
.tabela a { color: var(--accent); }
.comparar h3 { margin: 0 0 10px; font-size: 14px; }
.seletores { display: flex; gap: 12px; align-items: center; flex-wrap: wrap; }
.seletores label { display: flex; gap: 6px; align-items: center; color: var(--text-secondary); }
.seletores select { padding: 6px 8px; background: var(--bg-primary); border: 1px solid var(--border); border-radius: 6px; color: var(--text-primary); }
.resultado { margin-top: 14px; display: flex; flex-direction: column; gap: 12px; }
.titulo-resultado { margin: 0; font-weight: 600; }
.antes { color: var(--text-muted); text-decoration: line-through; }
.depois { font-weight: 600; }
.itens { list-style: none; margin: 0; padding: 0; display: flex; flex-direction: column; gap: 8px; }
.itens li { display: flex; gap: 8px; align-items: baseline; flex-wrap: wrap; }
.mudancas { color: var(--text-secondary); }
.btn { display: inline-flex; align-items: center; gap: 6px; padding: 7px 14px; border-radius: 6px; border: 1px solid var(--border); background: var(--bg-elevated); color: var(--text-primary); font-size: 13px; cursor: pointer; }
.btn:disabled { opacity: .5; cursor: default; }
.btn.primario { background: var(--accent); border-color: var(--accent); color: #000; font-weight: 600; }
</style>
