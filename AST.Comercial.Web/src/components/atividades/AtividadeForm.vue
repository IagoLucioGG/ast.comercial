<script setup lang="ts">
import { reactive, ref, watch, computed, onBeforeUnmount } from 'vue'
import UiSlideOver from '@/components/ui/UiSlideOver.vue'
import UiModal from '@/components/ui/UiModal.vue'
import { odataRequest, odataQuery, apiBaixarArquivo, ApiError } from '@/services/api'
import { useToast } from '@/composables/useToast'
import { paraInputData, paraInputHora, carregarUsuariosAtivos, usuarioLogadoId, somarDias, inicioDoDia, type Atividade, type UsuarioOpcao } from './atividades'
import { useTiposAtividade } from '@/composables/useTiposAtividade'
import CamposExtrasFormulario from '@/components/shared/CamposExtrasFormulario.vue'

const props = defineProps<{
  modelValue: boolean
  atividade: Atividade | null
  /** Data pré-selecionada ao criar a partir de um dia do calendário. */
  dataInicial?: Date | null
  /** Vínculo já escolhido ao criar (ex.: "Nova atividade" no detalhe do cliente ou do negócio). */
  vinculoInicial?: { tipo: 'cliente' | 'contato' | 'negocio'; id: number; rotulo: string } | null
}>()

const emit = defineEmits<{
  'update:modelValue': [v: boolean]
  salvo: [a: Atividade]
  excluido: [id: number]
}>()

const toast = useToast()
// Campos do formulário de atividades além dos desta tela (personalizados e outros do sistema).
const FIXOS = ['Titulo', 'Descricao', 'TipoAtividadeId', 'DataVencimento', 'ConcluidaEm', 'Concluida', 'ClienteId', 'PessoaContatoId', 'NegocioId', 'ResponsavelId']
const extrasRef = ref<InstanceType<typeof CamposExtrasFormulario> | null>(null)
const abertura = ref(0)
const { tipos, padrao } = useTiposAtividade()
// A lista pode chegar depois de abrir o formulário: a atividade nova assume o tipo padrão.
watch(padrao, (p) => { if (p && !props.atividade && form.tipo === null) form.tipo = p.id })

type Vinculo = 'nenhum' | 'cliente' | 'contato' | 'negocio'

interface FormState {
  titulo: string
  tipo: number | null
  data: string
  hora: string
  vinculo: Vinculo
  vinculoId: number | null
  vinculoRotulo: string
  descricao: string
  responsavelId: number | null
}

const form = reactive<FormState>(estadoVazio())
const salvando = ref(false)
const confirmarExclusao = ref(false)
const excluindo = ref(false)
const erroTitulo = ref(false)

const editando = computed(() => !!props.atividade)

function estadoVazio(): FormState {
  return {
    titulo: '', tipo: padrao.value?.id ?? null, data: '', hora: '',
    vinculo: 'nenhum', vinculoId: null, vinculoRotulo: '', descricao: '',
    responsavelId: usuarioLogadoId(),
  }
}

/** Próxima hora cheia (14:23 → 15:00). Depois das 23h, amanhã às 09:00. */
function vencimentoPadrao(): Date {
  const agora = new Date()
  if (agora.getHours() >= 23) {
    const amanha = somarDias(inicioDoDia(agora), 1)
    amanha.setHours(9, 0, 0, 0)
    return amanha
  }
  const d = new Date(agora)
  d.setHours(agora.getHours() + 1, 0, 0, 0)
  return d
}

// --- Responsável -----------------------------------------------------------
const usuarios = ref<UsuarioOpcao[]>([])
let usuariosCarregados = false
async function carregarUsuarios() {
  if (usuariosCarregados) return
  try { usuarios.value = await carregarUsuariosAtivos(); usuariosCarregados = true }
  catch { /* sem a lista, o responsável fica como o usuário logado (ou o atual da atividade) */ }
}
/** Opções do seletor; inclui o responsável atual da atividade mesmo que esteja inativo ou fora da lista. */
const opcoesResponsavel = computed(() => {
  const lista = [...usuarios.value]
  const a = props.atividade
  if (a?.ResponsavelId && !lista.some((u) => u.Id === a.ResponsavelId)) {
    lista.push({ Id: a.ResponsavelId, Nome: a.ResponsavelNome ?? `Usuário #${a.ResponsavelId}` })
  }
  const logado = usuarioLogadoId()
  if (!a && logado && !lista.some((u) => u.Id === logado)) lista.push({ Id: logado, Nome: 'Eu' })
  return lista
})

watch(() => props.modelValue, (aberto) => {
  if (!aberto) return
  abertura.value++
  erroTitulo.value = false
  confirmarExclusao.value = false
  carregarUsuarios()
  resultados.value = []
  mostrarResultados.value = false
  buscaVinculo.value = ''
  if (props.atividade) carregarDe(props.atividade)
  else {
    Object.assign(form, estadoVazio())
    const inicio = props.dataInicial ?? vencimentoPadrao()
    form.data = paraInputData(inicio)
    form.hora = paraInputHora(inicio)
    const v = props.vinculoInicial
    if (v) {
      form.vinculo = v.tipo
      form.vinculoId = v.id
      form.vinculoRotulo = v.rotulo
      buscaVinculo.value = v.rotulo
    }
  }
})

function carregarDe(a: Atividade) {
  Object.assign(form, estadoVazio())
  form.titulo = a.Titulo
  form.tipo = a.TipoAtividadeId
  if (a.DataVencimento) {
    form.data = paraInputData(a.DataVencimento)
    form.hora = paraInputHora(a.DataVencimento)
  }
  form.descricao = a.Descricao ?? ''
  form.responsavelId = a.ResponsavelId ?? null
  if (a.ClienteId) { form.vinculo = 'cliente'; form.vinculoId = a.ClienteId; form.vinculoRotulo = a.ClienteNome ?? `Cliente #${a.ClienteId}` }
  else if (a.PessoaContatoId) { form.vinculo = 'contato'; form.vinculoId = a.PessoaContatoId; form.vinculoRotulo = a.ContatoNome ?? `Contato #${a.PessoaContatoId}` }
  else if (a.NegocioId) { form.vinculo = 'negocio'; form.vinculoId = a.NegocioId; form.vinculoRotulo = a.NegocioTitulo ?? `Negócio #${a.NegocioId}` }
  buscaVinculo.value = form.vinculoRotulo
}

type TipoVinculo = Exclude<Vinculo, 'nenhum'>
interface OpcaoSimples { id: number; nome: string; tipo: TipoVinculo }
const META_VINCULO: Record<TipoVinculo, { rotulo: string; icone: string }> = {
  negocio: { rotulo: 'Negócio', icone: 'mdi-handshake-outline' },
  cliente: { rotulo: 'Cliente', icone: 'mdi-domain' },
  contato: { rotulo: 'Contato', icone: 'mdi-account-outline' },
}
// --- Busca assíncrona de vínculo ---------------------------------------
const buscaVinculo = ref('')
const resultados = ref<OpcaoSimples[]>([])
const buscandoVinculo = ref(false)
const mostrarResultados = ref(false)
let timer: number | undefined
let ctrl: AbortController | null = null

watch(buscaVinculo, (q) => {
  if (timer) clearTimeout(timer)
  // Editar o texto de um vínculo já escolhido desfaz a escolha.
  if (form.vinculoId && q !== form.vinculoRotulo) {
    form.vinculo = 'nenhum'; form.vinculoId = null; form.vinculoRotulo = ''
  }
  if (form.vinculoId || q.trim().length < 2) {
    ctrl?.abort()
    resultados.value = []; mostrarResultados.value = false; buscandoVinculo.value = false
    return
  }
  timer = window.setTimeout(() => buscarVinculo(q.trim()), 250)
})

async function buscarVinculo(q: string) {
  ctrl?.abort()
  const meu = ctrl = new AbortController()
  buscandoVinculo.value = true
  mostrarResultados.value = true
  const termo = encodeURIComponent(q.toLowerCase().replace(/'/g, "''"))
  const consulta = async (tipo: TipoVinculo, ent: string, campo: string): Promise<OpcaoSimples[]> => {
    try {
      const r = await odataRequest<{ value: Record<string, any>[] }>(
        'GET', `${ent}?$select=Id,${campo}&$filter=${encodeURIComponent(`contains(tolower(${campo}),`)}'${termo}')&$top=5`,
      )
      return r.value.map((x) => ({ id: x.Id, nome: x[campo] ?? `#${x.Id}`, tipo }))
    } catch { return [] }
  }
  const [negocios, clientes, contatos] = await Promise.all([
    consulta('negocio', 'Negocios', 'Titulo'),
    consulta('cliente', 'Clientes', 'Nome'),
    consulta('contato', 'PessoasContato', 'Nome'),
  ])
  if (meu !== ctrl) return
  resultados.value = [...negocios, ...clientes, ...contatos]
  buscandoVinculo.value = false
}

function escolherVinculo(o: OpcaoSimples) {
  form.vinculo = o.tipo
  form.vinculoId = o.id
  form.vinculoRotulo = o.nome
  buscaVinculo.value = o.nome
  mostrarResultados.value = false
}

function limparVinculo() {
  form.vinculo = 'nenhum'
  form.vinculoId = null
  form.vinculoRotulo = ''
  buscaVinculo.value = ''
  resultados.value = []
  mostrarResultados.value = false
}

onBeforeUnmount(() => { if (timer) clearTimeout(timer); ctrl?.abort() })

// --- Salvar / excluir ---------------------------------------------------
function montarVencimento(): string | null {
  if (!form.data) return null
  const hora = form.hora || '09:00'
  const [a, m, d] = form.data.split('-').map(Number)
  const [hh, mm] = hora.split(':').map(Number)
  return new Date(a!, (m! - 1), d!, hh!, mm!).toISOString()
}

async function salvar() {
  if (!form.titulo.trim()) { erroTitulo.value = true; return }
  if (extrasRef.value && !extrasRef.value.validar()) return
  salvando.value = true
  const corpo: Record<string, unknown> = {
    Titulo: form.titulo.trim(),
    TipoAtividadeId: form.tipo,
    DataVencimento: montarVencimento(),
    Descricao: form.descricao.trim() || null,
    ClienteId: form.vinculo === 'cliente' ? form.vinculoId : null,
    PessoaContatoId: form.vinculo === 'contato' ? form.vinculoId : null,
    NegocioId: form.vinculo === 'negocio' ? form.vinculoId : null,
    ResponsavelId: form.responsavelId,
    ...(extrasRef.value?.nativos() ?? {}),
  }
  try {
    const r = props.atividade
      ? await odataRequest<Record<string, any>>('PATCH', `Atividades(${props.atividade.Id})`, corpo)
      : await odataRequest<Record<string, any>>('POST', 'Atividades', corpo)
    try { await extrasRef.value?.salvar(Number(r.Id ?? props.atividade?.Id)) }
    catch (e) { toast.error(e instanceof ApiError ? `Atividade salva, mas os campos personalizados não foram salvos: ${e.message}` : 'Atividade salva, mas os campos personalizados não foram salvos.') }
    toast.success(props.atividade ? 'Atividade atualizada.' : 'Atividade criada.')
    const salva: Atividade = {
      Id: r.Id ?? props.atividade?.Id ?? 0,
      Titulo: corpo.Titulo as string,
      Descricao: corpo.Descricao as string | null,
      TipoAtividadeId: (r.TipoAtividadeId as number | undefined) ?? form.tipo,
      DataVencimento: corpo.DataVencimento ? new Date(corpo.DataVencimento as string) : null,
      ConcluidaEm: props.atividade?.ConcluidaEm ?? null,
      Concluida: props.atividade?.Concluida ?? false,
      ClienteId: corpo.ClienteId as number | null,
      PessoaContatoId: corpo.PessoaContatoId as number | null,
      NegocioId: corpo.NegocioId as number | null,
      ClienteNome: form.vinculo === 'cliente' ? form.vinculoRotulo : null,
      ContatoNome: form.vinculo === 'contato' ? form.vinculoRotulo : null,
      NegocioTitulo: form.vinculo === 'negocio' ? form.vinculoRotulo : null,
      ResponsavelId: form.responsavelId,
      ResponsavelNome: opcoesResponsavel.value.find((u) => u.Id === form.responsavelId)?.Nome ?? null,
    }
    emit('salvo', salva)
    fechar()
  } catch (e) {
    toast.error(e instanceof ApiError ? e.message : 'Não foi possível salvar a atividade.')
  } finally {
    salvando.value = false
  }
}

/** Baixa o .ics da atividade: abre no Outlook, no Google Agenda ou em qualquer aplicativo de calendário. */
async function adicionarAAgenda() {
  if (!props.atividade) return
  try {
    await apiBaixarArquivo(`/api/atividades/${props.atividade.Id}/ics`, `atividade-${props.atividade.Id}.ics`)
  } catch (e) {
    toast.error(e instanceof ApiError ? e.message : 'Não foi possível gerar o arquivo da agenda.')
  }
}
async function excluir() {
  if (!props.atividade) return
  excluindo.value = true
  try {
    await odataRequest('DELETE', `Atividades(${props.atividade.Id})`)
    toast.success('Atividade excluída.')
    emit('excluido', props.atividade.Id)
    confirmarExclusao.value = false
    fechar()
  } catch (e) {
    toast.error(e instanceof ApiError ? e.message : 'Não foi possível excluir.')
  } finally {
    excluindo.value = false
  }
}

function fechar() { emit('update:modelValue', false) }

</script>

<template>
  <UiSlideOver :model-value="modelValue" @update:model-value="fechar"
    :titulo="editando ? 'Editar atividade' : 'Nova atividade'" largura="480px">
    <form class="af" @submit.prevent="salvar">
      <label class="campo">
        <span>Título *</span>
        <input v-model="form.titulo" :class="{ erro: erroTitulo }" @input="erroTitulo = false"
          placeholder="Ex.: Ligar para o cliente" autofocus />
        <small v-if="erroTitulo" class="msg-erro">Informe um título.</small>
      </label>

      <!-- Grupo (não <label>): um rótulo em volta dos botões virava o nome de todos eles ("Tipo") no leitor de tela. -->
      <div class="campo" role="group" aria-labelledby="af-tipo">
        <span id="af-tipo">Tipo</span>
        <div class="tipos">
          <button v-for="t in tipos" :key="t.id" type="button" class="chip-tipo" :aria-pressed="form.tipo === t.id"
            :class="{ ativo: form.tipo === t.id }" :style="form.tipo === t.id ? { borderColor: t.cor, color: t.cor } : {}"
            @click="form.tipo = t.id">
            <i class="mdi" :class="t.icone" aria-hidden="true"></i> {{ t.nome }}
          </button>
          <span v-if="!tipos.length" class="nota">Carregando tipos…</span>
        </div>
      </div>

      <div class="linha">
        <label class="campo">
          <span>Vencimento</span>
          <input type="date" v-model="form.data" />
        </label>
        <label class="campo">
          <span>Hora</span>
          <input type="time" v-model="form.hora" :disabled="!form.data" />
        </label>
      </div>

      <label v-if="opcoesResponsavel.length" class="campo">
        <span>Responsável</span>
        <select v-model="form.responsavelId">
          <option :value="null">— Sem responsável —</option>
          <option v-for="u in opcoesResponsavel" :key="u.Id" :value="u.Id">{{ u.Nome }}</option>
        </select>
      </label>

      <div class="campo busca-vinc">
        <label for="af-vinculo"><span>Vínculo</span></label>
        <div class="vinc-input">
          <input id="af-vinculo" v-model="buscaVinculo" placeholder="Buscar negócio, cliente ou contato…"
            @focus="mostrarResultados = resultados.length > 0" autocomplete="off" />
          <button v-if="buscaVinculo" type="button" class="limpar" aria-label="Remover seleção" @click="limparVinculo">
            <i class="mdi mdi-close"></i>
          </button>
        </div>
        <div v-if="mostrarResultados" class="vinc-lista">
          <div v-if="buscandoVinculo" class="vinc-item muted"><i class="mdi mdi-loading mdi-spin"></i> Buscando…</div>
          <div v-else-if="!resultados.length" class="vinc-item muted">Nada encontrado.</div>
          <button v-for="o in resultados" :key="`${o.tipo}-${o.id}`" type="button" class="vinc-item" @click="escolherVinculo(o)">
            <i class="mdi" :class="META_VINCULO[o.tipo].icone" aria-hidden="true"></i>
            <span class="vinc-nome">{{ o.nome }}</span>
            <span class="vinc-tipo">{{ META_VINCULO[o.tipo].rotulo }}</span>
          </button>
        </div>
        <small v-if="form.vinculoId" class="sel-vinc">
          <i class="mdi mdi-check"></i> {{ META_VINCULO[form.vinculo as TipoVinculo].rotulo }}: {{ form.vinculoRotulo }}
        </small>
      </div>

      <label class="campo">
        <span>Descrição</span>
        <textarea v-model="form.descricao" rows="4" placeholder="Detalhes da atividade…"></textarea>
      </label>

      <CamposExtrasFormulario v-if="modelValue" ref="extrasRef" :key="abertura" entidade="Atividade" :fixos="FIXOS"
        :registro-id="atividade?.Id ?? null" :registro="(atividade as unknown as Record<string, unknown>) ?? null" />
    </form>

    <template #rodape>
      <button v-if="editando" type="button" class="btn-txt danger" @click="confirmarExclusao = true">
        <i class="mdi mdi-trash-can-outline"></i> Excluir
      </button>
      <button v-if="editando && atividade?.DataVencimento" type="button" class="btn-txt" @click="adicionarAAgenda">
        <i class="mdi mdi-calendar-plus" aria-hidden="true"></i> Adicionar à agenda
      </button>
      <span class="espaco"></span>
      <button type="button" class="btn-txt" @click="fechar">Cancelar</button>
      <button type="button" class="btn-primario" :disabled="salvando" @click="salvar">
        <i v-if="salvando" class="mdi mdi-loading mdi-spin"></i>
        {{ editando ? 'Salvar' : 'Criar' }}
      </button>
    </template>
  </UiSlideOver>

  <UiModal v-model="confirmarExclusao" titulo="Excluir atividade" largura="420px">
    <p>Deseja excluir <strong>{{ atividade?.Titulo }}</strong>? Esta ação não pode ser desfeita.</p>
    <template #rodape>
      <button type="button" class="btn-txt" @click="confirmarExclusao = false">Cancelar</button>
      <button type="button" class="btn-primario danger" :disabled="excluindo" @click="excluir">
        <i v-if="excluindo" class="mdi mdi-loading mdi-spin"></i> Excluir
      </button>
    </template>
  </UiModal>
</template>

<style scoped>
.af { display: flex; flex-direction: column; gap: 16px; }
.campo { display: flex; flex-direction: column; gap: 6px; }
.campo > span { font-size: 12px; color: var(--text-secondary); font-weight: 600; }
.linha { display: grid; grid-template-columns: 1fr 120px; gap: 12px; }
input, select, textarea {
  background: var(--bg-primary); border: 1px solid var(--border); border-radius: 8px;
  padding: 9px 11px; color: var(--text-primary); font-size: 13px; outline: none; width: 100%;
  font-family: inherit;
}
input:focus, select:focus, textarea:focus { border-color: var(--accent); }
input.erro { border-color: var(--danger); }
textarea { resize: vertical; }
.msg-erro { color: var(--danger); font-size: 11px; }
.nota { color: var(--text-muted); font-size: 11px; }
.tipos { display: flex; flex-wrap: wrap; gap: 6px; }
.chip-tipo {
  display: inline-flex; align-items: center; gap: 5px; padding: 6px 10px; font-size: 12px;
  border: 1px solid var(--border); border-radius: 20px; background: var(--bg-primary);
  color: var(--text-secondary); cursor: pointer; transition: all .15s;
}
.chip-tipo:hover { background: var(--bg-elevated); }
.chip-tipo.ativo { background: var(--bg-elevated); font-weight: 600; }
.busca-vinc { position: relative; }
.vinc-input { position: relative; display: flex; align-items: center; }
.vinc-input .limpar {
  position: absolute; right: 6px; background: none; border: 0; color: var(--text-muted);
  cursor: pointer; font-size: 16px; display: flex;
}
.vinc-lista {
  position: absolute; top: 100%; left: 0; right: 0; z-index: 20; margin-top: 4px;
  background: var(--bg-elevated); border: 1px solid var(--border); border-radius: 8px;
  max-height: 220px; overflow-y: auto; box-shadow: 0 8px 24px rgba(0, 0, 0, .3);
}
.vinc-item {
  display: block; width: 100%; text-align: left; padding: 8px 11px; font-size: 13px;
  border: 0; background: none; color: var(--text-primary); cursor: pointer;
}
.vinc-item:hover { background: var(--bg-surface); }
button.vinc-item { display: flex; align-items: center; gap: 8px; }
.vinc-nome { flex: 1; min-width: 0; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.vinc-tipo { font-size: 11px; color: var(--text-muted); }
.busca-vinc > label > span { font-size: 12px; color: var(--text-secondary); font-weight: 600; }
.vinc-input input { padding-right: 30px; }
.vinc-item.muted { color: var(--text-muted); cursor: default; }
.sel-vinc { color: #22c55e; font-size: 12px; display: inline-flex; gap: 4px; align-items: center; }
.espaco { flex: 1; }
.btn-txt {
  background: none; border: 0; color: var(--text-secondary); font-size: 13px; cursor: pointer;
  padding: 8px 12px; border-radius: 8px; display: inline-flex; align-items: center; gap: 5px;
}
.btn-txt:hover { background: var(--bg-elevated); color: var(--text-primary); }
.btn-txt.danger { color: var(--danger); }
.btn-txt.danger:hover { background: rgba(239, 68, 68, .1); }
.btn-primario {
  background: var(--accent); color: #000; border: 0; border-radius: 8px; padding: 8px 16px;
  font-size: 13px; font-weight: 600; cursor: pointer; display: inline-flex; align-items: center; gap: 5px;
}
.btn-primario:hover { background: var(--accent-hover); }
.btn-primario:disabled { opacity: .6; cursor: default; }
.btn-primario.danger { background: var(--danger); color: #fff; }
</style>
