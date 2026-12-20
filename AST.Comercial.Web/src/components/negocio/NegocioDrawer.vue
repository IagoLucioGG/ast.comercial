<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useRouter } from 'vue-router'
import UiSlideOver from '@/components/ui/UiSlideOver.vue'
import { apiRequest, montarQuery, odataQuery, odataRequest } from '@/services/api'
import { lerCampo, formatarValor, iniciais } from '@/composables/useFunilFormato'
import { useFunisStore } from '@/stores/funis'
import { estiloAcao, textosFunil } from '@/composables/textosFunil'
import { corEtiqueta, type EtiquetaResumo, type IndicadorNegocio } from '@/composables/useIndicadoresNegocio'
import { useAst } from '@/composables/useAst'
import { usePermissoes } from '@/composables/usePermissoes'
import { useToast } from '@/composables/useToast'
import { useNegociosNaoLidos } from '@/composables/useNegociosNaoLidos'
import ColaboradoresRegistro from '@/components/detalhe/ColaboradoresRegistro.vue'

const props = defineProps<{ negocioId: number | null; indicador?: IndicadorNegocio | null }>()
const emit = defineEmits<{ fechar: []; ganhar: [id: number]; perder: [id: number]; etiquetas: [id: number] }>()

const router = useRouter()
const store = useFunisStore()
const ast = useAst()
const toast = useToast()
const { pode } = usePermissoes()
const naoLidos = useNegociosNaoLidos()

interface Atividade { id: number; titulo: string; tipo: string; dataVencimento: string | null; concluida: boolean; criadoEm: string }
const negocio = ref<Record<string, unknown> | null>(null)
const atividades = ref<Atividade[]>([])
const carregando = ref(false)
const erro = ref('')
interface EtiquetaOpcao extends EtiquetaResumo { descricao: string | null; valePara: string[] }
const todasEtiquetas = ref<EtiquetaOpcao[]>([])
/** Só as etiquetas que valem para negócio (Vale para vazio = todas). As já aplicadas continuam visíveis, para poder retirá-las. */
const etiquetasOferecidas = computed(() => todasEtiquetas.value.filter((e) =>
  e.valePara.length === 0 || e.valePara.includes('Negocio') || (props.indicador?.etiquetas ?? []).some((x) => x.id === e.id)))
const editandoEtq = ref(false)
const selecionadas = ref<number[]>([])

const aberto = computed({
  get: () => props.negocioId !== null,
  set: (v: boolean) => { if (!v) emit('fechar') },
})

const campo = (n: string) => lerCampo<unknown>(negocio.value, n)
const titulo = computed(() => String(campo('Titulo') ?? ''))
const cliente = computed(() => String(lerCampo(campo('Cliente'), 'Nome') ?? ''))
const responsavel = computed(() => String(lerCampo(campo('Responsavel'), 'Nome') ?? ''))
const etapa = computed(() => String(lerCampo(campo('Etapa'), 'Nome') ?? ''))
const valor = computed(() => formatarValor(campo('Valor') as number | null, store.moedaDe(campo('MoedaId') as number | null)))
const fechado = computed(() => !!campo('FechadoEm'))
const funil = computed(() => store.funilPorId(campo('FunilId') as number | null))
const textos = computed(() => textosFunil(funil.value))
const nivel = computed(() => (props.indicador?.nivel ?? 'Bom').toLowerCase())
const timeline = computed(() => [...atividades.value].sort((a, b) => (b.dataVencimento ?? b.criadoEm).localeCompare(a.dataVencimento ?? a.criadoEm)))

/** Resumo em texto montado com os indicadores (sem chamar o modelo). */
const resumo = computed(() => {
  const i = props.indicador
  if (!i) return ''
  if (i.situacao !== 'Aberto') return `${textos.value.singular} ${textos.value.flexionar(i.situacao.toLowerCase())}.`
  const partes = [`Saúde ${i.saude}%`, i.diasParado ? `${i.diasParado} dias sem movimento` : 'movimentado hoje']
  if (i.diasNaEtapa !== undefined) partes.push(i.diasNaEtapa === 1 ? '1 dia na etapa' : `${i.diasNaEtapa} dias na etapa`)
  if (i.prazoEtapaVencido) partes.push('prazo da etapa vencido')
  if (i.atividadesAtrasadas) partes.push(`${i.atividadesAtrasadas} atividade(s) atrasada(s)`)
  return partes.join(' · ') + '.'
})

function dataHora(iso: string | null) {
  if (!iso) return 'sem data'
  const d = new Date(iso)
  return d.toLocaleDateString('pt-BR', { day: '2-digit', month: '2-digit' }) + ' ' + d.toLocaleTimeString('pt-BR', { hour: '2-digit', minute: '2-digit' })
}

async function carregar(id: number) {
  carregando.value = true
  erro.value = ''
  negocio.value = null
  atividades.value = []
  try {
    const [n, a] = await Promise.all([
      odataRequest<Record<string, unknown>>('GET', `Negocios(${id})${montarQuery({ $expand: 'Cliente($select=Id,Nome),Responsavel($select=Id,Nome),Etapa($select=Id,Nome)' })}`),
      // Módulo Atividades desligado (ou sem permissão): não consulta.
      !pode('Atividade', 'ver') ? Promise.resolve({ value: [] as Record<string, unknown>[] }) : odataQuery<Record<string, unknown>>(`Atividades${montarQuery({
        $filter: `NegocioId eq ${id}`, $orderby: 'CriadoEm desc', $top: 15,
        $select: 'Id,Titulo,Tipo,DataVencimento,Concluida,CriadoEm',
      })}`).catch(() => ({ value: [] })),
    ])
    negocio.value = n
    atividades.value = (a.value ?? []).map((x) => ({
      id: Number(lerCampo(x, 'Id')), titulo: String(lerCampo(x, 'Titulo') ?? ''), tipo: String(lerCampo(x, 'Tipo') ?? ''),
      dataVencimento: lerCampo<string | null>(x, 'DataVencimento') ?? null, concluida: lerCampo(x, 'Concluida') === true,
      criadoEm: String(lerCampo(x, 'CriadoEm') ?? ''),
    }))
  } catch (e) {
    erro.value = e instanceof Error ? e.message : 'Não foi possível carregar o negócio.'
  } finally {
    carregando.value = false
  }
}

watch(() => props.negocioId, (id) => {
  editandoEtq.value = false
  if (id !== null) { carregar(id); naoLidos.marcarLido(id) } // abriu o negócio: tira o destaque de não lido
}, { immediate: true })

async function editarEtiquetas() {
  selecionadas.value = (props.indicador?.etiquetas ?? []).map((e) => e.id)
  editandoEtq.value = true
  if (todasEtiquetas.value.length) return
  try {
    const r = await odataQuery<Record<string, unknown>>(`Etiquetas${montarQuery({ $orderby: 'Nome asc', $top: 100 })}`)
    todasEtiquetas.value = (r.value ?? []).map((e) => ({ id: Number(lerCampo(e, 'Id')), nome: String(lerCampo(e, 'Nome') ?? ''), cor: lerCampo<string | null>(e, 'Cor') ?? null,
      descricao: lerCampo<string | null>(e, 'Descricao') ?? null, valePara: (lerCampo<string[] | null>(e, 'ValePara') ?? []).map(String) }))
  } catch { toast.error('Não foi possível carregar as etiquetas.') }
}

function alternarEtq(id: number) {
  selecionadas.value = selecionadas.value.includes(id) ? selecionadas.value.filter((x) => x !== id) : [...selecionadas.value, id]
}

async function salvarEtiquetas() {
  if (props.negocioId === null) return
  try {
    await apiRequest('PUT', `/api/negocios/${props.negocioId}/etiquetas`, { etiquetaIds: selecionadas.value })
    editandoEtq.value = false
    emit('etiquetas', props.negocioId)
  } catch (e) { toast.error(e instanceof Error ? e.message : 'Não foi possível salvar as etiquetas.') }
}

function perguntarAst() {
  ast.perguntar(`Analise o negócio #${props.negocioId} (${titulo.value}): por que está com essa saúde e qual o próximo passo?`)
}

function abrirCompleto() {
  if (props.negocioId !== null) router.push(`/negocios/${props.negocioId}`)
}
</script>

<template>
  <UiSlideOver v-model="aberto" largura="460px" :titulo="titulo || textos.singular">
    <div v-if="carregando" class="nd-msg"><i class="mdi mdi-loading mdi-spin"></i> Carregando…</div>
    <div v-else-if="erro" class="nd-msg nd-erro">{{ erro }}</div>
    <div v-else-if="negocio" class="nd">
      <section class="nd-topo">
        <p class="nd-cliente">{{ cliente }}</p>
        <div class="nd-linha">
          <span class="nd-valor">{{ valor }}</span>
          <span class="nd-etapa">{{ etapa }}</span>
        </div>
        <p v-if="responsavel" class="nd-resp"><span class="av-iniciais nd-av">{{ iniciais(responsavel) }}</span> {{ responsavel }}</p>
      </section>

      <section v-if="indicador" class="nd-card nd-saude" :class="nivel">
        <div class="nd-saude-cab">
          <strong>Saúde {{ indicador.saude }}%</strong>
          <span>{{ resumo }}</span>
        </div>
        <div class="nd-barra"><span :style="{ width: indicador.saude + '%' }"></span></div>
        <ul v-if="indicador.motivos.length && indicador.situacao === 'Aberto'">
          <li v-for="m in indicador.motivos" :key="m">{{ m }}</li>
        </ul>
        <p v-else-if="indicador.situacao === 'Aberto'" class="nd-ok">Nenhum sinal de risco.</p>
      </section>

      <section class="nd-card">
        <h4>Próximo passo</h4>
        <p v-if="indicador?.proximaAtividade">
          <strong>{{ indicador.proximaAtividade.titulo }}</strong> · {{ dataHora(indicador.proximaAtividade.dataVencimento) }}
        </p>
        <p v-else class="nd-vazio">Nenhuma atividade agendada. Agende o próximo contato para não esfriar o negócio.</p>
      </section>

      <section class="nd-card">
        <div class="nd-cab"><h4>Etiquetas</h4>
          <button v-if="!editandoEtq && pode('Negocio', 'editar')" type="button" class="nd-link" @click="editarEtiquetas">Editar</button>
        </div>
        <div v-if="!editandoEtq" class="nd-etq">
          <span v-for="e in indicador?.etiquetas ?? []" :key="e.id" class="nd-tag" :style="corEtiqueta(e.cor)">{{ e.nome }}</span>
          <span v-if="!indicador?.etiquetas.length" class="nd-vazio">Sem etiquetas.</span>
        </div>
        <div v-else>
          <div class="nd-etq">
            <button v-for="e in etiquetasOferecidas" :key="e.id" type="button" class="nd-tag nd-tag-opc" :class="{ on: selecionadas.includes(e.id) }" :title="e.descricao ?? undefined"
              :style="selecionadas.includes(e.id) ? corEtiqueta(e.cor) : {}" @click="alternarEtq(e.id)">{{ e.nome }}</button>
            <span v-if="!etiquetasOferecidas.length" class="nd-vazio">Nenhuma etiqueta para negócios (Configurações → Etiquetas).</span>
          </div>
          <div class="nd-acoes-etq">
            <button type="button" class="nd-btn" @click="editandoEtq = false">Cancelar</button>
            <button type="button" class="nd-btn nd-pri" @click="salvarEtiquetas">Salvar</button>
          </div>
        </div>
      </section>

      <section class="nd-card">
        <ColaboradoresRegistro entidade="negocios" :registro-id="negocioId" :pode-editar="!fechado && pode('Negocio', 'editar')"
          :responsavel-id="(campo('ResponsavelId') as number | null) ?? null" />
      </section>

      <section class="nd-card">
        <h4>Linha do tempo</h4>
        <ol v-if="timeline.length" class="nd-tl">
          <li v-for="a in timeline" :key="a.id" :class="{ feita: a.concluida }">
            <i class="mdi" :class="a.concluida ? 'mdi-check-circle' : 'mdi-circle-outline'" aria-hidden="true"></i>
            <span><strong>{{ a.titulo }}</strong><small>{{ a.tipo }} · {{ dataHora(a.dataVencimento ?? a.criadoEm) }}</small></span>
          </li>
        </ol>
        <p v-else class="nd-vazio">Nenhuma atividade registrada.</p>
      </section>

      <button v-if="ast.moduloAtivo.value" type="button" class="nd-ast" @click="perguntarAst"><i class="mdi mdi-creation" aria-hidden="true"></i> Perguntar ao Ast sobre {{ textos.este }} {{ textos.singularMin }}</button>
    </div>

    <template #rodape>
      <button type="button" class="nd-btn" @click="abrirCompleto">Abrir completo</button>
      <template v-if="negocio && !fechado && pode('Negocio', 'ganharPerder')">
        <button v-if="funil?.podePerder !== false" type="button" class="nd-btn nd-perder" :style="estiloAcao(textos.corPerder, 'texto')" @click="negocioId !== null && emit('perder', negocioId)">{{ textos.perder }}</button>
        <button v-if="funil?.podeGanhar !== false" type="button" class="nd-btn nd-ganhar" :style="estiloAcao(textos.corGanhar, 'cheio')" @click="negocioId !== null && emit('ganhar', negocioId)">{{ textos.ganhar }}</button>
      </template>
    </template>
  </UiSlideOver>
</template>

<style scoped>
.nd { display: flex; flex-direction: column; gap: 12px; }
.nd-msg { padding: 24px; text-align: center; color: var(--text-muted); }
.nd-erro { color: var(--danger); }
.nd-cliente { font-size: 13px; color: var(--text-secondary); }
.nd-linha { display: flex; align-items: center; gap: 10px; margin-top: 4px; }
.nd-valor { font-size: 22px; font-weight: 800; }
.nd-etapa { padding: 2px 9px; border-radius: 999px; background: var(--accent-soft); color: var(--accent); font-size: 12px; font-weight: 600; }
.nd-resp { display: flex; align-items: center; gap: 6px; margin-top: 6px; font-size: 12.5px; color: var(--text-secondary); }
.nd-av { width: 22px; height: 22px; font-size: 9px; }
.nd-card { border: 1px solid var(--border); border-radius: var(--raio); padding: 12px; background: var(--bg-surface); font-size: 13px; }
.nd-card h4 { font-size: 11px; font-weight: 700; letter-spacing: .08em; text-transform: uppercase; color: var(--text-muted); margin-bottom: 6px; }
.nd-cab { display: flex; justify-content: space-between; align-items: center; }
.nd-saude { background: var(--ok-soft); border-color: transparent; }
.nd-saude.atencao { background: var(--warn-soft); }
.nd-saude.risco { background: var(--danger-soft); }
.nd-saude-cab { display: flex; flex-direction: column; gap: 2px; }
.nd-saude-cab span { color: var(--text-secondary); font-size: 12.5px; }
.nd-barra { height: 6px; border-radius: 999px; background: rgba(0, 0, 0, .08); margin: 8px 0; overflow: hidden; }
.nd-barra span { display: block; height: 100%; background: var(--ok); }
.atencao .nd-barra span { background: #e0a100; }
.risco .nd-barra span { background: var(--danger); }
.nd-saude ul { margin-left: 18px; color: var(--text-primary); }
.nd-ok { color: var(--ok); }
.nd-vazio { color: var(--text-muted); font-size: 12.5px; }
.nd-etq { display: flex; flex-wrap: wrap; gap: 5px; }
.nd-tag { padding: 1px 8px; border-radius: 5px; background: var(--bg-elevated); color: var(--text-secondary); font-size: 11.5px; font-weight: 600; border: 1px solid transparent; }
.nd-tag-opc { cursor: pointer; border-color: var(--border); background: var(--bg-surface); }
.nd-tag-opc.on { border-color: currentColor; }
.nd-acoes-etq { display: flex; justify-content: flex-end; gap: 6px; margin-top: 10px; }
.nd-link { border: 0; background: none; color: var(--accent); font-size: 12px; font-weight: 600; cursor: pointer; }
.nd-tl { list-style: none; display: flex; flex-direction: column; gap: 8px; }
.nd-tl li { display: flex; gap: 8px; }
.nd-tl i { color: var(--text-muted); font-size: 16px; }
.nd-tl li.feita i { color: var(--ok); }
.nd-tl span { display: flex; flex-direction: column; }
.nd-tl small { color: var(--text-muted); font-size: 11.5px; }
.nd-ast { display: flex; align-items: center; justify-content: center; gap: 6px; padding: 9px; border: 1px dashed var(--accent); border-radius: var(--raio); background: var(--accent-soft); color: var(--accent); font-size: 13px; font-weight: 600; cursor: pointer; }
.nd-btn { padding: 7px 14px; border: 1px solid var(--border); border-radius: 8px; background: var(--bg-surface); color: var(--text-primary); font-size: 13px; font-weight: 600; cursor: pointer; }
.nd-btn:hover { border-color: var(--border-forte); }
.nd-pri { background: var(--accent); border-color: var(--accent); color: var(--accent-contrast); }
.nd-ganhar { background: var(--ok); border-color: var(--ok); color: #fff; }
.nd-perder { color: var(--danger); }
</style>
