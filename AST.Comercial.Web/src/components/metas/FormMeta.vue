<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import UiSlideOver from '@/components/ui/UiSlideOver.vue'
import { ApiError, apiRequest, odataRequest } from '@/services/api'
import { useToast } from '@/composables/useToast'
import {
  METRICAS, ROTULOS_AGREGACAO, ROTULOS_OPERADOR, formatarValor, infoMetrica, lerFiltrosMeta,
  type CampoCatalogo, type EntidadeCatalogoMeta, type Metrica, type OpcaoCatalogo, type ProgressoMeta,
} from './tipos'

interface Opcao { Id: number; Nome: string }
interface MoedaOpcao { Id: number; Codigo: string; Simbolo?: string | null }
interface LinhaFiltro { campo: string; operador: string; valor: string }

const props = defineProps<{
  modelValue: boolean
  meta: ProgressoMeta | null
  usuarios: Opcao[]
  equipes: Opcao[]
  funis: Opcao[]
  moedas: MoedaOpcao[]
  inicioPadrao: string
  fimPadrao: string
}>()
const emit = defineEmits<{ 'update:modelValue': [v: boolean]; salvo: [] }>()
const toast = useToast()

type Responsavel = 'usuario' | 'equipe' | 'empresa'
const COR_PADRAO = '#4f8cff'
const nome = ref('')
const metrica = ref<Metrica>('ValorGanho')
const alvo = ref<number | null>(null)
const moedaId = ref<number | null>(null)
const responsavel = ref<Responsavel>('usuario')
const usuarioId = ref<number | null>(null)
const equipeId = ref<number | null>(null)
const funilId = ref<number | null>(null)
const inicio = ref('')
const fim = ref('')
const cor = ref('')
const salvando = ref(false)
const erro = ref('')

// ---- meta personalizada
const entidade = ref('Negocio')
const agregacao = ref('Contagem')
const campoValor = ref('')
const campoData = ref('')
const filtros = ref<LinhaFiltro[]>([])
const catalogo = ref<EntidadeCatalogoMeta[]>([])
const opcoesRef = ref<Record<string, OpcaoCatalogo[]>>({})

const personalizada = computed(() => metrica.value === 'Personalizada')
const ent = computed(() => catalogo.value.find((e) => e.chave === entidade.value) ?? null)
const infoValor = computed(() => ent.value?.camposValor.find((c) => c.chave === campoValor.value) ?? null)
const mostraFunil = computed(() => !personalizada.value || (ent.value?.aceitaFunil ?? true))
const monetaria = computed(() => (personalizada.value
  ? agregacao.value !== 'Contagem' && !!infoValor.value?.monetario
  : infoMetrica(metrica.value).monetaria))
const titulo = computed(() => (props.meta ? 'Editar meta' : 'Nova meta'))
const dia = (iso: string) => iso.slice(0, 10)

function campoFiltro(chave: string): CampoCatalogo | null {
  return ent.value?.camposFiltro.find((c) => c.chave === chave) ?? null
}
function operadoresDe(linha: LinhaFiltro) {
  return (campoFiltro(linha.campo)?.operadores ?? ['eq']).map((o) => ({ valor: o, rotulo: ROTULOS_OPERADOR[o] ?? o }))
}
function semValor(linha: LinhaFiltro) { return linha.operador === 'nulo' || linha.operador === 'naonulo' }
/** Como o valor do filtro é digitado: lista de opções, sim/não, número, data ou texto. */
function controleDe(linha: LinhaFiltro): 'opcoes' | 'bool' | 'numero' | 'data' | 'texto' {
  const c = campoFiltro(linha.campo)
  if (!c) return 'texto'
  if (c.opcoes || c.referencia) return 'opcoes'
  if (c.tipo === 'bool') return 'bool'
  if (c.tipo === 'numero') return 'numero'
  if (c.tipo === 'data') return 'data'
  return 'texto'
}
function opcoesDe(linha: LinhaFiltro): OpcaoCatalogo[] {
  const c = campoFiltro(linha.campo)
  if (!c) return []
  return c.opcoes ?? (c.referencia ? opcoesRef.value[c.referencia] ?? [] : [])
}
async function carregarReferencia(referencia: string | null) {
  if (!referencia || opcoesRef.value[referencia]) return
  try {
    const l = await apiRequest<OpcaoCatalogo[]>('GET', `/api/relatorios/opcoes/${encodeURIComponent(referencia)}`)
    opcoesRef.value = { ...opcoesRef.value, [referencia]: l }
  } catch {
    opcoesRef.value = { ...opcoesRef.value, [referencia]: [] }
  }
}

async function carregarCatalogo() {
  if (catalogo.value.length) return
  try {
    catalogo.value = await apiRequest<EntidadeCatalogoMeta[]>('GET', '/api/metas/catalogo')
  } catch (e) {
    toast.error(e instanceof ApiError ? e.message : 'Não foi possível carregar os campos das metas personalizadas.')
  }
}

function escolherEntidade() {
  campoValor.value = ''
  filtros.value = []
  campoData.value = ent.value?.periodoCampoPadrao ?? ent.value?.camposPeriodo[0]?.chave ?? ''
  if (!ent.value?.aceitaFunil) funilId.value = null
}
function adicionarFiltro() {
  const primeiro = ent.value?.camposFiltro[0]
  if (!primeiro) return
  filtros.value.push({ campo: primeiro.chave, operador: primeiro.operadores[0] ?? 'eq', valor: '' })
  void carregarReferencia(primeiro.referencia)
}
function trocarCampoFiltro(linha: LinhaFiltro) {
  const c = campoFiltro(linha.campo)
  linha.operador = c?.operadores[0] ?? 'eq'
  linha.valor = ''
  void carregarReferencia(c?.referencia ?? null)
}
function removerFiltro(i: number) { filtros.value.splice(i, 1) }

/** Filtros no formato que o servidor espera, com o valor no tipo do campo. */
function filtrosParaEnvio() {
  return filtros.value.map((l) => {
    const c = campoFiltro(l.campo)
    let valor: string | number | boolean | null = null
    if (!semValor(l)) {
      if (c?.tipo === 'numero' || c?.tipo === 'id') valor = l.valor === '' ? null : Number(l.valor)
      else if (c?.tipo === 'bool') valor = l.valor === 'true'
      else valor = l.valor
    }
    return { campo: l.campo, operador: l.operador, valor }
  })
}

watch(() => props.modelValue, (aberto) => {
  if (!aberto) return
  erro.value = ''
  previa.value = null
  previaErro.value = ''
  const m = props.meta
  nome.value = m?.nome ?? ''
  metrica.value = m?.metrica ?? 'ValorGanho'
  alvo.value = m?.alvo ?? null
  moedaId.value = m?.moedaId ?? props.moedas[0]?.Id ?? null
  responsavel.value = m ? m.escopo : 'usuario'
  usuarioId.value = m?.usuarioId ?? null
  equipeId.value = m?.equipeId ?? null
  funilId.value = m?.funilId ?? null
  inicio.value = dia(m?.inicio ?? props.inicioPadrao)
  fim.value = dia(m?.fim ?? props.fimPadrao)
  cor.value = m?.cor ?? ''
  entidade.value = m?.entidade ?? 'Negocio'
  agregacao.value = m?.agregacao ?? 'Contagem'
  campoValor.value = m?.campoValor ?? ''
  campoData.value = m?.campoData ?? ''
  filtros.value = lerFiltrosMeta(m?.filtrosJson).map((f) => ({ campo: f.campo, operador: f.operador, valor: f.valor === null || f.valor === undefined ? '' : String(f.valor) }))
  void carregarCatalogo().then(() => {
    if (!m?.campoData && personalizada.value) escolherEntidade()
    filtros.value.forEach((l) => void carregarReferencia(campoFiltro(l.campo)?.referencia ?? null))
  })
})
watch(metrica, (v) => {
  if (v === 'Personalizada') void carregarCatalogo().then(() => { if (!campoData.value) escolherEntidade() })
})

// ---- prévia do realizado atual (meta personalizada)
const previa = ref<ProgressoMeta | null>(null)
const previaErro = ref('')
const previaCarregando = ref(false)
let previaTimer: ReturnType<typeof setTimeout> | undefined
let previaSeq = 0

const definicaoCompleta = computed(() => personalizada.value && !!entidade.value && !!campoData.value
  && (agregacao.value === 'Contagem' || !!campoValor.value) && (!monetaria.value || !!moedaId.value))

function corpoPrevia() {
  return {
    Alvo: alvo.value && alvo.value > 0 ? alvo.value : null,
    MoedaId: monetaria.value ? moedaId.value : null,
    UsuarioId: responsavel.value === 'usuario' ? usuarioId.value : null,
    EquipeId: responsavel.value === 'equipe' ? equipeId.value : null,
    FunilId: mostraFunil.value ? funilId.value : null,
    Inicio: `${inicio.value}T00:00:00Z`,
    Fim: `${fim.value}T23:59:59.999Z`,
    Entidade: entidade.value,
    Agregacao: agregacao.value,
    CampoValor: agregacao.value === 'Contagem' ? null : campoValor.value,
    CampoData: campoData.value,
    FiltrosJson: filtros.value.length ? JSON.stringify(filtrosParaEnvio()) : null,
  }
}

async function atualizarPrevia() {
  if (!props.modelValue || !definicaoCompleta.value || !inicio.value || !fim.value || fim.value < inicio.value) { previa.value = null; previaErro.value = ''; return }
  const seq = ++previaSeq
  previaCarregando.value = true
  try {
    const r = await apiRequest<ProgressoMeta>('POST', '/api/metas/previa', corpoPrevia())
    if (seq !== previaSeq) return
    previa.value = r
    previaErro.value = ''
  } catch (e) {
    if (seq !== previaSeq) return
    previa.value = null
    previaErro.value = e instanceof ApiError ? e.message : 'Não foi possível calcular a prévia.'
  } finally {
    if (seq === previaSeq) previaCarregando.value = false
  }
}
watch(
  () => [props.modelValue, metrica.value, entidade.value, agregacao.value, campoValor.value, campoData.value, moedaId.value, responsavel.value,
    usuarioId.value, equipeId.value, funilId.value, inicio.value, fim.value, alvo.value, JSON.stringify(filtros.value)],
  () => {
    clearTimeout(previaTimer)
    previaTimer = setTimeout(atualizarPrevia, 400)
  },
)

function fechar() { emit('update:modelValue', false) }

async function salvar() {
  erro.value = ''
  if (!nome.value.trim()) { erro.value = 'Informe o nome da meta.'; return }
  if (!alvo.value || alvo.value <= 0) { erro.value = 'O alvo deve ser maior que zero.'; return }
  if (personalizada.value) {
    if (!entidade.value) { erro.value = 'Escolha o que a meta conta.'; return }
    if (agregacao.value !== 'Contagem' && !campoValor.value) { erro.value = 'Escolha o campo numérico.'; return }
    if (!campoData.value) { erro.value = 'Escolha o campo de data do período.'; return }
    if (filtros.value.some((l) => !semValor(l) && l.valor === '')) { erro.value = 'Preencha o valor de todos os filtros.'; return }
  }
  if (monetaria.value && !moedaId.value) { erro.value = 'Escolha a moeda.'; return }
  if (responsavel.value === 'usuario' && !usuarioId.value) { erro.value = 'Escolha o usuário.'; return }
  if (responsavel.value === 'equipe' && !equipeId.value) { erro.value = 'Escolha a equipe.'; return }
  if (!inicio.value || !fim.value) { erro.value = 'Informe o período.'; return }
  if (fim.value < inicio.value) { erro.value = 'O fim deve ser posterior ao início.'; return }
  const corpo = {
    Nome: nome.value.trim(),
    Metrica: metrica.value,
    Alvo: alvo.value,
    MoedaId: monetaria.value ? moedaId.value : null,
    UsuarioId: responsavel.value === 'usuario' ? usuarioId.value : null,
    EquipeId: responsavel.value === 'equipe' ? equipeId.value : null,
    FunilId: mostraFunil.value ? funilId.value : null,
    Inicio: `${inicio.value}T00:00:00Z`,
    Fim: `${fim.value}T23:59:59.999Z`,
    Cor: cor.value || null,
    Entidade: personalizada.value ? entidade.value : null,
    Agregacao: personalizada.value ? agregacao.value : null,
    CampoValor: personalizada.value && agregacao.value !== 'Contagem' ? campoValor.value : null,
    CampoData: personalizada.value ? campoData.value : null,
    FiltrosJson: personalizada.value && filtros.value.length ? JSON.stringify(filtrosParaEnvio()) : null,
  }
  salvando.value = true
  try {
    if (props.meta) await odataRequest('PATCH', `Metas(${props.meta.id})`, corpo)
    else await odataRequest('POST', 'Metas', corpo)
    toast.success(props.meta ? 'Meta atualizada.' : 'Meta criada.')
    emit('salvo')
    fechar()
  } catch (e) {
    const msg = e instanceof ApiError ? e.message : 'Não foi possível salvar a meta.'
    erro.value = msg
    toast.error(msg)
  } finally {
    salvando.value = false
  }
}
</script>

<template>
  <UiSlideOver :model-value="modelValue" :titulo="titulo" largura="500px" @update:model-value="emit('update:modelValue', $event)">
    <form id="form-meta" class="fm" @submit.prevent="salvar">
      <label>Nome
        <input v-model="nome" type="text" maxlength="200" required placeholder="Ex.: Receita do trimestre" />
      </label>
      <label>Métrica
        <select v-model="metrica">
          <option v-for="m in METRICAS" :key="m.valor" :value="m.valor">{{ m.rotulo }}</option>
        </select>
      </label>

      <fieldset v-if="personalizada" class="pers">
        <legend>O que a meta mede</legend>
        <label>Conta
          <select v-model="entidade" @change="escolherEntidade">
            <option v-for="e in catalogo" :key="e.chave" :value="e.chave">{{ e.rotulo }}</option>
          </select>
        </label>
        <div class="linha">
          <label>Agregação
            <select v-model="agregacao">
              <option v-for="a in ent?.agregacoes ?? ['Contagem']" :key="a" :value="a">{{ ROTULOS_AGREGACAO[a] ?? a }}</option>
            </select>
          </label>
          <label v-if="agregacao !== 'Contagem'">Campo numérico
            <select v-model="campoValor">
              <option value="" disabled>Selecione o campo</option>
              <option v-for="c in ent?.camposValor ?? []" :key="c.chave" :value="c.chave">{{ c.rotulo }}</option>
            </select>
          </label>
        </div>
        <label>Campo de data do período
          <select v-model="campoData">
            <option value="" disabled>Selecione o campo</option>
            <option v-for="c in ent?.camposPeriodo ?? []" :key="c.chave" :value="c.chave">{{ c.rotulo }}</option>
          </select>
        </label>
        <div class="filtros">
          <p class="tit-filtros">Filtros</p>
          <div v-for="(l, i) in filtros" :key="i" class="filtro">
            <select v-model="l.campo" :aria-label="`Campo do filtro ${i + 1}`" @change="trocarCampoFiltro(l)">
              <option v-for="c in ent?.camposFiltro ?? []" :key="c.chave" :value="c.chave">{{ c.rotulo }}</option>
            </select>
            <select v-model="l.operador" :aria-label="`Operador do filtro ${i + 1}`">
              <option v-for="o in operadoresDe(l)" :key="o.valor" :value="o.valor">{{ o.rotulo }}</option>
            </select>
            <template v-if="!semValor(l)">
              <select v-if="controleDe(l) === 'opcoes'" v-model="l.valor" :aria-label="`Valor do filtro ${i + 1}`">
                <option value="" disabled>Selecione</option>
                <option v-for="o in opcoesDe(l)" :key="o.valor" :value="o.valor">{{ o.rotulo }}</option>
              </select>
              <select v-else-if="controleDe(l) === 'bool'" v-model="l.valor" :aria-label="`Valor do filtro ${i + 1}`">
                <option value="" disabled>Selecione</option>
                <option value="true">Sim</option>
                <option value="false">Não</option>
              </select>
              <input v-else-if="controleDe(l) === 'numero'" v-model="l.valor" type="number" step="any" :aria-label="`Valor do filtro ${i + 1}`" />
              <input v-else-if="controleDe(l) === 'data'" v-model="l.valor" type="date" :aria-label="`Valor do filtro ${i + 1}`" />
              <input v-else v-model="l.valor" type="text" maxlength="200" :aria-label="`Valor do filtro ${i + 1}`" />
            </template>
            <button type="button" class="ic" :aria-label="`Remover filtro ${i + 1}`" @click="removerFiltro(i)"><i class="mdi mdi-close" aria-hidden="true"></i></button>
          </div>
          <button type="button" class="b sec" :disabled="filtros.length >= 10 || !ent" @click="adicionarFiltro"><i class="mdi mdi-plus" aria-hidden="true"></i> Adicionar filtro</button>
        </div>
      </fieldset>

      <div class="linha">
        <label>Alvo
          <input v-model.number="alvo" type="number" min="0.01" step="any" required />
        </label>
        <label v-if="monetaria">Moeda
          <select v-model="moedaId">
            <option v-for="m in moedas" :key="m.Id" :value="m.Id">{{ m.Codigo }} {{ m.Simbolo ? `(${m.Simbolo})` : '' }}</option>
          </select>
        </label>
      </div>
      <fieldset>
        <legend>Responsável</legend>
        <div class="opcoes">
          <label class="radio"><input v-model="responsavel" type="radio" value="usuario" /> Usuário</label>
          <label class="radio"><input v-model="responsavel" type="radio" value="equipe" /> Equipe</label>
          <label class="radio"><input v-model="responsavel" type="radio" value="empresa" /> Empresa inteira</label>
        </div>
        <select v-if="responsavel === 'usuario'" v-model="usuarioId" aria-label="Usuário">
          <option :value="null" disabled>Selecione o usuário</option>
          <option v-for="u in usuarios" :key="u.Id" :value="u.Id">{{ u.Nome }}</option>
        </select>
        <select v-else-if="responsavel === 'equipe'" v-model="equipeId" aria-label="Equipe">
          <option :value="null" disabled>Selecione a equipe</option>
          <option v-for="e in equipes" :key="e.Id" :value="e.Id">{{ e.Nome }}</option>
        </select>
      </fieldset>
      <label v-if="mostraFunil">Funil (opcional)
        <select v-model="funilId">
          <option :value="null">Todos os funis</option>
          <option v-for="f in funis" :key="f.Id" :value="f.Id">{{ f.Nome }}</option>
        </select>
      </label>
      <div class="linha">
        <label>Início <input v-model="inicio" type="date" required /></label>
        <label>Fim <input v-model="fim" type="date" required /></label>
      </div>
      <div class="cor">
        <label class="cor-campo">Cor
          <input type="color" :value="cor || COR_PADRAO" aria-label="Cor da meta" @input="cor = ($event.target as HTMLInputElement).value" />
        </label>
        <button v-if="cor" type="button" class="b sec" @click="cor = ''">Sem cor</button>
      </div>

      <section v-if="personalizada" class="previa" aria-live="polite" aria-label="Prévia do realizado">
        <p class="tit-filtros">Realizado atual</p>
        <p v-if="!definicaoCompleta" class="vz">Complete a definição para ver a prévia.</p>
        <p v-else-if="previaErro" class="erro" role="alert">{{ previaErro }}</p>
        <p v-else-if="previaCarregando && !previa" class="vz"><i class="mdi mdi-loading mdi-spin" aria-hidden="true"></i> Calculando...</p>
        <p v-else-if="previa" class="num-previa">
          <strong>{{ formatarValor(previa.realizado, previa) }}</strong>
          <span>de {{ formatarValor(previa.alvo, previa) }} ({{ previa.percentual.toLocaleString('pt-BR', { maximumFractionDigits: 1 }) }}%)</span>
        </p>
      </section>

      <p v-if="erro" class="erro" role="alert">{{ erro }}</p>
    </form>
    <template #rodape>
      <button type="button" class="b sec" @click="fechar">Cancelar</button>
      <button type="submit" form="form-meta" class="b pri" :disabled="salvando">{{ salvando ? 'Salvando…' : 'Salvar' }}</button>
    </template>
  </UiSlideOver>
</template>

<style scoped>
.fm { display: flex; flex-direction: column; gap: 14px; }
label { display: flex; flex-direction: column; gap: 5px; font-size: 12px; color: var(--text-secondary); flex: 1; }
input, select { background: var(--bg-secondary); border: 1px solid var(--border); border-radius: 6px; color: var(--text-primary); padding: 8px 10px; font-size: 13px; font-family: inherit; min-width: 0; }
input:focus, select:focus { outline: 2px solid var(--accent); outline-offset: -1px; }
.linha { display: flex; gap: 12px; }
fieldset { border: 1px solid var(--border); border-radius: 8px; padding: 10px 12px; display: flex; flex-direction: column; gap: 10px; }
legend { font-size: 12px; color: var(--text-secondary); padding: 0 4px; }
.opcoes { display: flex; gap: 14px; flex-wrap: wrap; }
.radio { flex-direction: row; align-items: center; gap: 6px; color: var(--text-primary); flex: none; }
.erro { color: var(--danger); font-size: 12px; margin: 0; }
.filtros { display: flex; flex-direction: column; gap: 8px; }
.tit-filtros { font-size: 12px; color: var(--text-secondary); margin: 0; }
.filtro { display: grid; grid-template-columns: minmax(0, 1.2fr) minmax(0, 1fr) minmax(0, 1.2fr) auto; gap: 6px; align-items: center; }
.ic { background: none; border: 0; color: var(--text-secondary); cursor: pointer; font-size: 16px; padding: 4px 6px; border-radius: 6px; }
.ic:hover { background: var(--bg-elevated); color: var(--text-primary); }
.cor { display: flex; align-items: flex-end; gap: 10px; }
.cor-campo { flex: none; }
.cor-campo input { padding: 2px; height: 34px; width: 56px; cursor: pointer; }
.previa { border: 1px dashed var(--border); border-radius: 8px; padding: 10px 12px; display: flex; flex-direction: column; gap: 6px; }
.num-previa { margin: 0; display: flex; align-items: baseline; gap: 8px; flex-wrap: wrap; }
.num-previa strong { font-size: 20px; color: var(--text-primary); }
.num-previa span, .vz { font-size: 12px; color: var(--text-secondary); margin: 0; }
.b { border-radius: 6px; padding: 8px 16px; font-size: 13px; cursor: pointer; border: 1px solid var(--border); font-family: inherit; display: inline-flex; align-items: center; gap: 6px; align-self: flex-start; }
.b.sec { background: none; color: var(--text-secondary); }
.b.pri { background: var(--accent); color: #04121a; border-color: var(--accent); font-weight: 600; }
.b.pri:hover { background: var(--accent-hover); }
.b:disabled { opacity: .6; cursor: default; }
@media (max-width: 520px) { .filtro { grid-template-columns: 1fr 1fr; } }
</style>
