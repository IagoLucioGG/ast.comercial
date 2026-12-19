<script setup lang="ts">
import { computed, onBeforeUnmount, ref, watch } from 'vue'
import UiModal from '@/components/ui/UiModal.vue'
import { odataRequest, montarQuery } from '@/services/api'
import CamposExtrasFormulario from '@/components/shared/CamposExtrasFormulario.vue'
import { useFunisStore } from '@/stores/funis'
import { extrairLista, lerCampo, literalOData } from '@/composables/useFunilFormato'
import { useToast } from '@/composables/useToast'
import { useAuthStore } from '@/stores/auth'
import { carregarUsuariosAtivos, type UsuarioOpcao } from '@/components/atividades/atividades'

const props = defineProps<{
  modelValue: boolean; funilId: number | null; etapaId?: number | null
  /** Cliente já escolhido (ex.: "Novo negócio" no detalhe do cliente). */
  clienteInicial?: { id: number; nome: string } | null
}>()
const emit = defineEmits<{ 'update:modelValue': [v: boolean]; criado: [etapaId: number] }>()

const store = useFunisStore()
const toast = useToast()
const auth = useAuthStore()

const usuarios = ref<UsuarioOpcao[]>([])
const responsavelId = ref<number | null>(null)
const previsao = ref('')
let usuariosCarregados = false
async function carregarUsuarios() {
  if (usuariosCarregados) return
  try { usuarios.value = await carregarUsuariosAtivos(); usuariosCarregados = true }
  catch { /* sem a lista, o campo não aparece e o servidor usa o usuário logado */ }
}

const titulo = ref('')
const valor = ref<string>('')
const moedaId = ref<number | null>(null)
const etapaSel = ref<number | null>(null)
const cliente = ref<{ id: number; nome: string } | null>(null)
const buscaCliente = ref('')
const resultados = ref<{ id: number; nome: string }[]>([])
const buscando = ref(false)
const salvando = ref(false)
const tentou = ref(false)
const statusAbertoId = ref<number | null>(null)
const contatos = ref<{ id: number; nome: string }[]>([])
const contatoId = ref<number | null>(null)
let timer: ReturnType<typeof setTimeout> | undefined
let seq = 0

const etapas = computed(() => store.funilPorId(props.funilId)?.etapas ?? [])

// ---- formulário rápido do funil: campos a mais além dos fixos (título, cliente, contato, valor, moeda, etapa)
const FIXOS = ['Titulo', 'ClienteId', 'PessoaContatoId', 'Valor', 'MoedaId', 'EtapaId', 'FunilId', 'StatusId', 'ResponsavelId', 'PrevisaoFechamento']
const extrasRef = ref<InstanceType<typeof CamposExtrasFormulario> | null>(null)
const formularioRapidoId = computed(() => store.funilPorId(props.funilId)?.formularioRapidoId ?? null)
const obrigatoriosFixos = ref<string[]>([])
const obrigValor = computed(() => obrigatoriosFixos.value.includes('Valor'))
const obrigPrevisao = computed(() => obrigatoriosFixos.value.includes('PrevisaoFechamento'))
const obrigContato = computed(() => obrigatoriosFixos.value.includes('PessoaContatoId'))
/** Muda a cada abertura: recria os campos extras vazios. */
const abertura = ref(0)

watch(() => props.modelValue, async (aberto) => {
  if (!aberto) return
  titulo.value = ''
  valor.value = ''
  cliente.value = null
  contatos.value = []
  contatoId.value = null
  buscaCliente.value = ''
  resultados.value = []
  tentou.value = false
  previsao.value = ''
  responsavelId.value = auth.usuario?.usuarioId ?? null
  carregarUsuarios()
  etapaSel.value = props.etapaId ?? etapas.value[0]?.id ?? null
  obrigatoriosFixos.value = []
  abertura.value++
  moedaId.value = (store.moedas.find((m) => m.padrao) ?? store.moedas.find((m) => m.codigo === 'BRL') ?? store.moedas[0])?.id ?? null
  if (props.clienteInicial) escolher(props.clienteInicial)
  if (statusAbertoId.value === null) {
    try {
      const r = await odataRequest<unknown>('GET', 'Negocios@Status')
      const statusAberto = extrairLista(r).find((s) => Number(lerCampo(s, 'TipoBase')) === 0)
      statusAbertoId.value = statusAberto ? Number(lerCampo(statusAberto, 'Id')) : null
    } catch { /* o negócio é criado mesmo sem status explícito */ }
  }
})

function aoDigitarCliente() {
  cliente.value = null
  contatos.value = []
  contatoId.value = null
  clearTimeout(timer)
  const termo = buscaCliente.value.trim()
  if (termo.length < 2) { resultados.value = []; return }
  timer = setTimeout(() => buscar(termo), 300)
}

async function buscar(termo: string) {
  const minha = ++seq
  buscando.value = true
  try {
    const q = montarQuery({
      $select: 'Id,Nome',
      $top: 8,
      $orderby: 'Nome asc',
      $filter: `Ativo eq true and contains(tolower(Nome),'${literalOData(termo.toLowerCase())}')`,
    })
    const r = await odataRequest<unknown>('GET', `Clientes${q}`)
    if (minha !== seq) return
    resultados.value = extrairLista(r).map((c) => ({ id: Number(lerCampo(c, 'Id')), nome: String(lerCampo(c, 'Nome') ?? '') }))
  } catch {
    if (minha === seq) resultados.value = []
  } finally {
    if (minha === seq) buscando.value = false
  }
}

function escolher(c: { id: number; nome: string }) {
  cliente.value = c
  buscaCliente.value = c.nome
  resultados.value = []
  carregarContatos(c.id)
}

/** Pessoas de contato do cliente escolhido, para definir o contato principal já na criação. */
async function carregarContatos(clienteId: number) {
  contatoId.value = null
  try {
    const q = montarQuery({ $select: 'Id,Nome', $filter: `ClienteId eq ${clienteId}`, $orderby: 'Nome asc', $top: 100 })
    const r = await odataRequest<unknown>('GET', `PessoasContato${q}`)
    if (cliente.value?.id !== clienteId) return
    contatos.value = extrairLista(r).map((p) => ({ id: Number(lerCampo(p, 'Id')), nome: String(lerCampo(p, 'Nome') ?? '') }))
  } catch { contatos.value = [] }
}

const erros = computed(() => ({
  titulo: !titulo.value.trim(),
  cliente: !cliente.value,
  etapa: !etapaSel.value,
  valor: obrigValor.value && valor.value.trim() === '',
  // Sem contatos no cliente não há o que escolher: a exigência fica para quando houver.
  contato: obrigContato.value && contatos.value.length > 0 && !contatoId.value,
  // A previsão é campo fixo deste formulário: a exigência do formulário rápido vale aqui.
  previsao: obrigPrevisao.value && !previsao.value,
}))

async function salvar() {
  tentou.value = true
  const extrasOk = extrasRef.value?.validar() ?? true
  if (erros.value.titulo || erros.value.cliente || erros.value.etapa || erros.value.valor || erros.value.contato || erros.value.previsao || !extrasOk || !props.funilId) return
  const numero = valor.value.trim() === '' ? null : Number(valor.value.replace(/\./g, '').replace(',', '.'))
  if (numero !== null && Number.isNaN(numero)) { toast.error('Valor inválido.'); return }
  salvando.value = true
  try {
    const corpo: Record<string, unknown> = {
      Titulo: titulo.value.trim(),
      ClienteId: cliente.value!.id,
      FunilId: props.funilId,
      EtapaId: etapaSel.value,
    }
    if (numero !== null) corpo.Valor = numero
    if (contatoId.value) corpo.PessoaContatoId = contatoId.value
    if (responsavelId.value) corpo.ResponsavelId = responsavelId.value
    if (previsao.value) corpo.PrevisaoFechamento = `${previsao.value}T00:00:00Z`
    if (moedaId.value) corpo.MoedaId = moedaId.value
    if (statusAbertoId.value) corpo.StatusId = statusAbertoId.value
    Object.assign(corpo, extrasRef.value?.nativos() ?? {})
    const criado = await odataRequest<{ Id: number }>('POST', 'Negocios', corpo)
    try { await extrasRef.value?.salvar(criado.Id) }
    catch (e) { toast.error(`Negócio criado, mas os campos personalizados não foram salvos: ${e instanceof Error ? e.message : 'erro'}`) }
    toast.success('Negócio criado.')
    emit('criado', etapaSel.value!)
    emit('update:modelValue', false)
  } catch (e) {
    toast.error(e instanceof Error ? e.message : 'Não foi possível criar o negócio.')
  } finally {
    salvando.value = false
  }
}

onBeforeUnmount(() => clearTimeout(timer))
</script>

<template>
  <UiModal :model-value="modelValue" titulo="Novo negócio" largura="480px" @update:model-value="emit('update:modelValue', $event)">
    <form class="nn-form" @submit.prevent="salvar">
      <label class="nn-campo">
        <span>Título *</span>
        <input v-model="titulo" type="text" maxlength="200" :aria-invalid="tentou && erros.titulo" autofocus />
        <small v-if="tentou && erros.titulo" class="nn-erro" role="alert">Informe o título.</small>
      </label>

      <div class="nn-campo nn-cliente">
        <label for="nn-cliente">Cliente *</label>
        <input id="nn-cliente" v-model="buscaCliente" type="text" autocomplete="off" placeholder="Digite para buscar..." role="combobox"
          aria-autocomplete="list" :aria-expanded="resultados.length > 0" :aria-invalid="tentou && erros.cliente" @input="aoDigitarCliente" />
        <ul v-if="resultados.length" class="nn-lista" role="listbox">
          <li v-for="c in resultados" :key="c.id" role="option">
            <button type="button" @click="escolher(c)">{{ c.nome }}</button>
          </li>
        </ul>
        <small v-else-if="buscando" class="nn-dica">Buscando...</small>
        <small v-else-if="buscaCliente.trim().length >= 2 && !cliente" class="nn-dica">Nenhum cliente encontrado.</small>
        <small v-if="tentou && erros.cliente" class="nn-erro" role="alert">Selecione um cliente da lista.</small>
      </div>

      <label v-if="contatos.length" class="nn-campo">
        <span>Contato principal{{ obrigContato ? ' *' : '' }}</span>
        <select v-model="contatoId">
          <option :value="null">Definir depois</option>
          <option v-for="p in contatos" :key="p.id" :value="p.id">{{ p.nome }}</option>
        </select>
      </label>

      <div class="nn-linha">
        <label class="nn-campo">
          <span>Valor{{ obrigValor ? ' *' : '' }}</span>
          <input v-model="valor" type="text" inputmode="decimal" placeholder="0,00" />
        </label>
        <label class="nn-campo">
          <span>Moeda</span>
          <select v-model="moedaId">
            <option v-if="!store.moedas.length" :value="null">Padrão</option>
            <option v-for="m in store.moedas" :key="m.id" :value="m.id">{{ m.codigo }}{{ m.simbolo ? ` (${m.simbolo})` : '' }}</option>
          </select>
        </label>
      </div>

      <div v-if="tentou && (erros.valor || erros.contato)" class="nn-erro" role="alert">
        {{ erros.valor ? 'Informe o valor.' : 'Escolha o contato principal.' }}
      </div>

      <div class="nn-linha">
        <label v-if="usuarios.length" class="nn-campo">
          <span>Responsável</span>
          <select v-model="responsavelId">
            <option v-for="u in usuarios" :key="u.Id" :value="u.Id">{{ u.Nome }}</option>
          </select>
        </label>
        <label class="nn-campo">
          <span>Previsão de fechamento{{ obrigPrevisao ? ' *' : '' }}</span>
          <input v-model="previsao" type="date" :aria-invalid="tentou && erros.previsao" />
          <small v-if="tentou && erros.previsao" class="nn-erro" role="alert">Preencha Previsão de fechamento.</small>
        </label>
      </div>

      <CamposExtrasFormulario v-if="formularioRapidoId" ref="extrasRef" :key="abertura" entidade="Negocio" :formulario-id="formularioRapidoId"
        :usar-padrao="false" :fixos="FIXOS" @obrigatorios-fixos="obrigatoriosFixos = $event" />

      <label class="nn-campo">
        <span>Etapa *</span>
        <select v-model="etapaSel" :aria-invalid="tentou && erros.etapa">
          <option v-for="e in etapas" :key="e.id" :value="e.id">{{ e.nome }}</option>
        </select>
      </label>
      <button type="submit" hidden>Salvar</button>
    </form>
    <template #rodape>
      <button class="nn-btn" type="button" @click="emit('update:modelValue', false)">Cancelar</button>
      <button class="nn-btn nn-primario" type="button" :disabled="salvando" @click="salvar">{{ salvando ? 'Salvando...' : 'Criar' }}</button>
    </template>
  </UiModal>
</template>

<style scoped>
.nn-form { display: flex; flex-direction: column; gap: 14px; }
.nn-campo { display: flex; flex-direction: column; gap: 6px; position: relative; font-size: 12px; color: var(--text-secondary); }
.nn-campo input, .nn-campo select { padding: 9px 12px; border-radius: 8px; border: 1px solid var(--border); background: var(--bg-primary); color: var(--text-primary); font-size: 13px; }
.nn-campo input:focus, .nn-campo select:focus { outline: none; border-color: var(--accent); }
.nn-campo [aria-invalid='true'] { border-color: var(--danger); }
.nn-linha { display: grid; grid-template-columns: 1fr 1fr; gap: 12px; }
.nn-erro { color: var(--danger); font-size: 11px; }
.nn-dica { color: var(--text-muted); font-size: 11px; }
.nn-lista { position: absolute; top: 100%; left: 0; right: 0; z-index: 5; margin-top: 4px; list-style: none; padding: 4px; background: var(--bg-elevated); border: 1px solid var(--border); border-radius: 8px; box-shadow: 0 8px 24px rgba(0, 0, 0, .35); max-height: 220px; overflow-y: auto; }
.nn-lista button { width: 100%; text-align: left; padding: 8px 10px; border: 0; background: none; border-radius: 6px; color: var(--text-primary); font-size: 13px; cursor: pointer; }
.nn-lista button:hover, .nn-lista button:focus-visible { background: var(--bg-surface); outline: none; color: var(--accent); }
.nn-btn { padding: 8px 16px; border-radius: 8px; border: 1px solid var(--border); background: var(--bg-surface); color: var(--text-secondary); font-size: 12px; font-weight: 600; cursor: pointer; }
.nn-btn:hover { background: var(--bg-elevated); color: var(--text-primary); }
.nn-primario { background: var(--accent); border-color: var(--accent); color: #000; }
.nn-primario:hover { background: var(--accent-hover); color: #000; }
.nn-btn:disabled { opacity: .6; cursor: default; }
</style>
