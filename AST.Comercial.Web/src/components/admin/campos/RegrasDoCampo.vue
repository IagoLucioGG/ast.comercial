<script setup lang="ts">
import { computed, onMounted, ref, watch } from 'vue'
import { montarQuery, odataRequest } from '@/services/api'
import { mensagemErro } from '@/composables/useEntidadeDetalhe'
import { useToast } from '@/composables/useToast'

/**
 * Regras do campo pelo valor de outro campo do mesmo cadastro (ex.: "quando Tipo for igual a Revenda, tornar obrigatório").
 * Avaliadas no servidor junto com as fórmulas condicionais: valem na tela do registro e na gravação.
 */
const props = defineProps<{ campoId: number; entidade: string }>()

interface CampoOrigem { id: number; nome: string; tipo: string }
interface Regra { Id: number; CampoOrigemId: number; Operador: string; ValorComparacao: unknown; Acao: string; FormulaCondicao: string | null }

const OPERADORES = [
  { valor: 'Igual', rotulo: 'for igual a' }, { valor: 'Diferente', rotulo: 'for diferente de' },
  { valor: 'Maior', rotulo: 'for maior que' }, { valor: 'MaiorOuIgual', rotulo: 'for maior ou igual a' },
  { valor: 'Menor', rotulo: 'for menor que' }, { valor: 'MenorOuIgual', rotulo: 'for menor ou igual a' },
  { valor: 'Contem', rotulo: 'contiver' }, { valor: 'NaoContem', rotulo: 'não contiver' },
  { valor: 'Vazio', rotulo: 'estiver vazio' }, { valor: 'NaoVazio', rotulo: 'estiver preenchido' },
]
const ACOES = [
  { valor: 'Mostrar', rotulo: 'mostrar este campo (oculto nos demais casos)' }, { valor: 'Esconder', rotulo: 'esconder este campo' },
  { valor: 'TornarObrigatorio', rotulo: 'tornar obrigatório' }, { valor: 'TornarOpcional', rotulo: 'tornar opcional' },
  { valor: 'TornarSomenteLeitura', rotulo: 'bloquear a edição' }, { valor: 'TornarEditavel', rotulo: 'liberar a edição' },
]
const NUMERICOS = ['Numero', 'Decimal', 'Moeda', 'Percentagem']
const semValor = (op: string) => op === 'Vazio' || op === 'NaoVazio'

const toast = useToast()
const carregando = ref(false)
const erro = ref('')
const regras = ref<Regra[]>([])
const campos = ref<CampoOrigem[]>([])
const opcoes = ref<Record<number, string[]>>({})
const salvando = ref(false)
const nova = ref({ origem: 0, operador: 'Igual', valor: '' as string, acao: 'TornarObrigatorio' })

const origens = computed(() => campos.value.filter((c) => c.id !== props.campoId))
const origemNova = computed(() => campos.value.find((c) => c.id === nova.value.origem))
const rotulo = (lista: { valor: string; rotulo: string }[], v: string) => lista.find((x) => x.valor === v)?.rotulo ?? v
const nomeCampo = (id: number) => campos.value.find((c) => c.id === id)?.nome ?? `#${id}`

function textoValor(v: unknown) {
  if (v === null || v === undefined) return ''
  if (typeof v === 'boolean') return v ? 'Sim' : 'Não'
  return String(v)
}

function descrever(r: Regra) {
  if (r.Operador === 'FormulaCustomizada') return `Quando a fórmula ${r.FormulaCondicao ?? ''} for verdadeira`
  const valor = semValor(r.Operador) ? '' : ` “${textoValor(r.ValorComparacao)}”`
  return `Quando ${nomeCampo(r.CampoOrigemId)} ${rotulo(OPERADORES, r.Operador)}${valor}`
}

async function carregarOpcoes(id: number) {
  const c = campos.value.find((x) => x.id === id)
  if (!c || (c.tipo !== 'Lista' && c.tipo !== 'MultiLista') || opcoes.value[id]) return
  try {
    const r = await odataRequest<{ value: { Rotulo: string }[] }>('GET', `Campos@Opcoes${montarQuery({ $filter: `CampoId eq ${id}`, $orderby: 'Ordem asc', $top: 100 })}`)
    opcoes.value = { ...opcoes.value, [id]: r.value.map((o) => o.Rotulo) }
  } catch {
    // sem as opções, o valor é digitado
  }
}

async function carregar() {
  carregando.value = true
  erro.value = ''
  try {
    const [cs, rs] = await Promise.all([
      odataRequest<{ value: { Id: number; Nome: string; Tipo: string }[] }>('GET',
        `Campos${montarQuery({ $filter: `EntidadeAlvo eq '${props.entidade}' and Ativo eq true`, $select: 'Id,Nome,Tipo', $orderby: 'Nome asc', $top: 100 })}`),
      odataRequest<Regra[]>('GET', `Campos@Regras?campoId=${props.campoId}`),
    ])
    campos.value = cs.value.map((c) => ({ id: c.Id, nome: c.Nome, tipo: c.Tipo }))
    regras.value = rs
    if (!nova.value.origem || !origens.value.some((c) => c.id === nova.value.origem)) nova.value.origem = origens.value[0]?.id ?? 0
    await carregarOpcoes(nova.value.origem)
  } catch (e) {
    erro.value = mensagemErro(e, 'Não foi possível carregar as regras do campo')
  } finally {
    carregando.value = false
  }
}

/** Valor no tipo do campo de origem: número para campos numéricos, booleano para checkbox, texto nos demais. */
function valorParaEnvio(): unknown {
  const v = nova.value.valor.trim()
  const tipo = origemNova.value?.tipo
  if (tipo === 'Booleano') return v === 'true'
  if (tipo && NUMERICOS.includes(tipo)) {
    const n = Number(v.replace(',', '.'))
    return Number.isFinite(n) ? n : v
  }
  return v
}

async function adicionar() {
  if (!nova.value.origem) { toast.error('Escolha o campo que dispara a regra.'); return }
  if (!semValor(nova.value.operador) && !nova.value.valor.trim()) { toast.error('Informe o valor da comparação.'); return }
  salvando.value = true
  try {
    await odataRequest('POST', 'Campos@Regras', {
      CampoId: props.campoId, CampoOrigemId: nova.value.origem, Operador: nova.value.operador,
      ValorComparacao: semValor(nova.value.operador) ? null : valorParaEnvio(), Acao: nova.value.acao,
    })
    nova.value.valor = ''
    await carregar()
    toast.success('Regra adicionada.')
  } catch (e) {
    toast.error(mensagemErro(e, 'Não foi possível adicionar a regra'))
  } finally {
    salvando.value = false
  }
}

async function remover(r: Regra) {
  try {
    await odataRequest('DELETE', `Campos@Regras(${r.Id})`)
    regras.value = regras.value.filter((x) => x.Id !== r.Id)
  } catch (e) {
    toast.error(mensagemErro(e, 'Não foi possível remover a regra'))
  }
}

watch(() => nova.value.origem, (id) => { nova.value.valor = ''; carregarOpcoes(id) })
watch(() => props.campoId, carregar)
onMounted(carregar)
</script>

<template>
  <div class="rc" aria-label="Regras pelo valor de outro campo">
    <p class="rc-desc">Mude este campo conforme o valor de outro campo do mesmo cadastro. Vale na tela do registro e ao salvar.</p>
    <p v-if="carregando" class="rc-desc" role="status"><i class="mdi mdi-loading mdi-spin"></i> Carregando regras…</p>
    <p v-else-if="erro" class="rc-desc rc-erro" role="alert">{{ erro }} <button type="button" class="rc-link" @click="carregar">Tentar novamente</button></p>
    <template v-else>
      <ul v-if="regras.length" class="rc-lista">
        <li v-for="r in regras" :key="r.Id">
          <span class="rc-texto">{{ descrever(r) }}, <strong>{{ rotulo(ACOES, r.Acao) }}</strong>.</span>
          <button type="button" class="rc-del" :aria-label="`Remover regra: ${descrever(r)}`" title="Remover regra" @click="remover(r)"><i class="mdi mdi-close" aria-hidden="true"></i></button>
        </li>
      </ul>
      <p v-else class="rc-desc">Nenhuma regra ainda.</p>

      <form v-if="origens.length" class="rc-nova" @submit.prevent="adicionar">
        <span class="rc-rot">Quando</span>
        <select v-model.number="nova.origem" class="rc-in" aria-label="Campo que dispara a regra">
          <option v-for="c in origens" :key="c.id" :value="c.id">{{ c.nome }}</option>
        </select>
        <select v-model="nova.operador" class="rc-in" aria-label="Condição">
          <option v-for="o in OPERADORES" :key="o.valor" :value="o.valor">{{ o.rotulo }}</option>
        </select>
        <template v-if="!semValor(nova.operador)">
          <select v-if="origemNova?.tipo === 'Booleano'" v-model="nova.valor" class="rc-in" aria-label="Valor da comparação">
            <option value="">Escolha</option><option value="true">Sim</option><option value="false">Não</option>
          </select>
          <select v-else-if="opcoes[nova.origem]?.length" v-model="nova.valor" class="rc-in" aria-label="Valor da comparação">
            <option value="">Escolha a opção</option>
            <option v-for="o in opcoes[nova.origem]" :key="o" :value="o">{{ o }}</option>
          </select>
          <input v-else v-model="nova.valor" class="rc-in" :type="origemNova && NUMERICOS.includes(origemNova.tipo) ? 'number' : 'text'" step="any" maxlength="200" placeholder="Valor" aria-label="Valor da comparação" />
        </template>
        <span class="rc-rot">então</span>
        <select v-model="nova.acao" class="rc-in" aria-label="Ação da regra">
          <option v-for="a in ACOES" :key="a.valor" :value="a.valor">{{ a.rotulo }}</option>
        </select>
        <button type="submit" class="rc-btn" :disabled="salvando"><i class="mdi mdi-plus" aria-hidden="true"></i> Adicionar regra</button>
      </form>
      <p v-else class="rc-desc">Crie outro campo neste cadastro para usar como condição.</p>
    </template>
  </div>
</template>

<style scoped>
.rc { display: flex; flex-direction: column; gap: 8px; }
.rc-desc { font-size: 12px; color: var(--text-muted); margin: 0; }
.rc-erro { color: var(--danger); }
.rc-link { background: none; border: 0; color: var(--accent); cursor: pointer; text-decoration: underline; font-size: 12px; }
.rc-lista { list-style: none; margin: 0; padding: 0; display: flex; flex-direction: column; gap: 6px; }
.rc-lista li { display: flex; align-items: center; gap: 8px; padding: 6px 10px; border: 1px solid var(--border); border-radius: 8px; background: var(--bg-primary); font-size: 13px; color: var(--text-primary); }
.rc-texto { flex: 1; }
.rc-del { width: 26px; height: 26px; border: 0; border-radius: 6px; background: transparent; color: var(--text-muted); cursor: pointer; }
.rc-del:hover, .rc-del:focus-visible { color: var(--danger); background: var(--bg-elevated); outline: none; }
.rc-nova { display: flex; flex-wrap: wrap; align-items: center; gap: 6px; }
.rc-rot { font-size: 12px; color: var(--text-secondary); }
.rc-in { padding: 6px 8px; border: 1px solid var(--border); border-radius: 6px; background: var(--bg-primary); color: var(--text-primary); font-size: 13px; min-width: 0; max-width: 220px; }
.rc-in:focus { outline: none; border-color: var(--accent); }
.rc-btn { display: inline-flex; align-items: center; gap: 4px; padding: 6px 12px; border: 1px solid var(--border); border-radius: 6px; background: var(--bg-primary); color: var(--text-secondary); font-size: 12px; font-weight: 600; cursor: pointer; }
.rc-btn:hover:not(:disabled) { background: var(--bg-elevated); color: var(--text-primary); }
.rc-btn:disabled { opacity: .5; cursor: not-allowed; }
</style>
