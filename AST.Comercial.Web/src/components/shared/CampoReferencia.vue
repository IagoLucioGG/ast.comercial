<script setup lang="ts">
// Campo personalizado do tipo Referencia: busca e escolhe um registro de outro cadastro
// (cliente, contato, negócio, produto ou usuário). O valor é { id, nome }; o servidor recebe só o id.
import { computed, onBeforeUnmount, ref, useId, watch } from 'vue'
import { odataRequest } from '@/services/api'
import type { ReferenciaValor } from '@/composables/useValoresCampo'

const props = defineProps<{
  modelValue: ReferenciaValor | null
  entidade: string | null | undefined
  rotulo: string
  idControle?: string
  disabled?: boolean
  /** Busca própria (campo com filtro de itens: o servidor aplica o filtro). Sem ela, busca direto no cadastro. */
  buscar?: (q: string) => Promise<ReferenciaValor[]>
}>()
const emit = defineEmits<{ 'update:modelValue': [v: ReferenciaValor | null] }>()

/** Conjunto OData e campo de texto de cada cadastro referenciável. */
const FONTES: Record<string, { conjunto: string; campo: string; filtroExtra?: string; nome: string }> = {
  Cliente: { conjunto: 'Clientes', campo: 'Nome', nome: 'cliente' },
  PessoaContato: { conjunto: 'PessoasContato', campo: 'Nome', nome: 'contato' },
  Negocio: { conjunto: 'Negocios', campo: 'Titulo', nome: 'negócio' },
  Produto: { conjunto: 'Produtos', campo: 'Nome', nome: 'produto' },
  Usuario: { conjunto: 'Usuarios', campo: 'Nome', filtroExtra: 'Ativo eq true', nome: 'usuário' },
}
const fonte = computed(() => (props.entidade ? FONTES[props.entidade] : undefined))

const busca = ref('')
const resultados = ref<ReferenciaValor[]>([])
const aberto = ref(false)
const buscando = ref(false)
const idLista = `cr-${useId()}`
let timer: number | undefined
let seq = 0

watch(busca, (q) => {
  if (timer) clearTimeout(timer)
  if (q.trim().length < 2 || !fonte.value) { resultados.value = []; aberto.value = false; return }
  timer = window.setTimeout(() => buscar(q.trim()), 250)
})
onBeforeUnmount(() => { if (timer) clearTimeout(timer) })

async function buscar(q: string) {
  const f = fonte.value
  if (!f) return
  const meu = ++seq
  buscando.value = true
  aberto.value = true
  const filtro = [f.filtroExtra, `contains(${f.campo},'${q.replace(/'/g, "''")}')`].filter(Boolean).join(' and ')
  try {
    if (props.buscar) {
      const lista = await props.buscar(q)
      if (meu === seq) resultados.value = lista.slice(0, 8)
      return
    }
    const r = await odataRequest<{ value: Record<string, unknown>[] }>('GET',
      `${f.conjunto}?$select=Id,${f.campo}&$filter=${encodeURIComponent(filtro)}&$orderby=${f.campo}&$top=8`)
    if (meu !== seq) return
    resultados.value = r.value.map((x) => ({ id: Number(x.Id), nome: String(x[f.campo] ?? `#${x.Id}`) }))
  } catch {
    if (meu === seq) resultados.value = []
  } finally {
    if (meu === seq) buscando.value = false
  }
}

function escolher(r: ReferenciaValor) {
  emit('update:modelValue', r)
  busca.value = ''
  resultados.value = []
  aberto.value = false
}
function limpar() { emit('update:modelValue', null) }
</script>

<template>
  <div class="cr">
    <div v-if="modelValue" class="cr-escolhido">
      <span class="cr-nome">{{ modelValue.nome }}</span>
      <button v-if="!disabled" type="button" class="cr-limpar" :aria-label="`Limpar ${rotulo}`" @click="limpar">
        <i class="mdi mdi-close" aria-hidden="true"></i>
      </button>
    </div>
    <template v-else>
      <input :id="idControle" v-model="busca" type="search" autocomplete="off" role="combobox"
        :aria-expanded="aberto" :aria-controls="idLista" :aria-label="idControle ? undefined : rotulo"
        :placeholder="fonte ? `Buscar ${fonte.nome}…` : 'Cadastro não configurado'" :disabled="disabled || !fonte"
        @keydown.esc="aberto = false" />
      <ul v-if="aberto" :id="idLista" class="cr-lista" role="listbox" :aria-label="rotulo">
        <li v-if="buscando" class="cr-item mudo">Buscando…</li>
        <li v-else-if="!resultados.length" class="cr-item mudo">Nada encontrado.</li>
        <li v-for="r in resultados" v-else :key="r.id" role="option" :aria-selected="false">
          <button type="button" class="cr-item" @click="escolher(r)">{{ r.nome }}</button>
        </li>
      </ul>
    </template>
  </div>
</template>

<style scoped>
.cr { position: relative; }
.cr input { width: 100%; padding: 8px 10px; background: var(--bg-primary); border: 1px solid var(--border); border-radius: 8px; color: var(--text-primary); font-size: 13px; font-family: inherit; }
.cr input:focus { outline: none; border-color: var(--accent); }
.cr-escolhido { display: flex; align-items: center; gap: 6px; padding: 6px 8px 6px 10px; border: 1px solid var(--border); border-radius: 8px; background: var(--bg-elevated); font-size: 13px; color: var(--text-primary); }
.cr-nome { flex: 1; min-width: 0; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.cr-limpar { border: 0; background: none; color: var(--text-muted); cursor: pointer; display: flex; font-size: 16px; padding: 0; }
.cr-limpar:hover { color: var(--danger); }
.cr-lista { position: absolute; top: 100%; left: 0; right: 0; z-index: 30; margin: 4px 0 0; padding: 0; list-style: none; background: var(--bg-elevated); border: 1px solid var(--border); border-radius: 8px; max-height: 220px; overflow-y: auto; box-shadow: 0 8px 24px rgba(0, 0, 0, .3); }
.cr-item { display: block; width: 100%; text-align: left; padding: 8px 11px; font-size: 13px; border: 0; background: none; color: var(--text-primary); cursor: pointer; }
.cr-item:hover { background: var(--bg-surface); }
.cr-item.mudo { color: var(--text-muted); cursor: default; }
</style>
