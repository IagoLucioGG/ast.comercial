<script setup lang="ts">
// Mesclar dois registros duplicados: escolhe o outro registro (busca), mostra os campos lado a lado e deixa
// escolher, campo a campo, qual valor fica. O servidor aplica tudo numa transação e confere a permissão de novo.
import { computed, ref, watch } from 'vue'
import UiModal from '@/components/ui/UiModal.vue'
import { montarQuery, odataRequest } from '@/services/api'
import { campo, lista, lit, mensagemErro, type Registro } from '@/composables/useEntidadeDetalhe'
import { useToast } from '@/composables/useToast'
import {
  compararRegistros, mesclarRegistros, ROTULO_SINGULAR,
  type ComparacaoMesclagem, type Escolhas, type RegistroMesclagem, type TipoMesclagem,
} from './mesclagemApi'

const props = defineProps<{
  modelValue: boolean
  tipo: TipoMesclagem
  /** Registro de onde o usuário partiu (tela de detalhe ou grupo de duplicados). Começa como o que fica. */
  registroId: number
  /** Segundo registro já escolhido (varredura). Sem ele, o modal pede a busca. */
  outroId?: number | null
  /** Contatos: só se mesclam contatos do mesmo cliente. */
  clienteId?: number | null
  /** Negócios: só se mesclam negócios do mesmo funil. */
  funilId?: number | null
}>()
const emit = defineEmits<{ 'update:modelValue': [v: boolean]; mesclado: [mantemId: number] }>()

const toast = useToast()
const rotulo = computed(() => ROTULO_SINGULAR[props.tipo])

const busca = ref('')
const buscando = ref(false)
const resultados = ref<RegistroMesclagem[]>([])
const mantemId = ref(0)
const removeId = ref(0)
const comparacao = ref<ComparacaoMesclagem | null>(null)
const carregando = ref(false)
const salvando = ref(false)
const erro = ref('')
const escolhas = ref<Escolhas>({})
const mostrarIguais = ref(false)

const etapa = computed(() => (comparacao.value || carregando.value ? 'comparar' : 'buscar'))
const camposVisiveis = computed(() => (comparacao.value?.campos ?? []).filter((c) => mostrarIguais.value || c.diferente))
const diferentes = computed(() => (comparacao.value?.campos ?? []).filter((c) => c.diferente).length)

function resumo(x: Registro): RegistroMesclagem {
  if (props.tipo === 'negocios') return { id: Number(campo(x, 'Id')), titulo: String(campo(x, 'Titulo') ?? ''), detalhe: null }
  if (props.tipo === 'contatos') {
    return { id: Number(campo(x, 'Id')), titulo: String(campo(x, 'Nome') ?? ''), detalhe: campo<string>(x, 'Email') ?? campo<string>(x, 'Telefone') ?? null }
  }
  return { id: Number(campo(x, 'Id')), titulo: String(campo(x, 'Nome') ?? ''), detalhe: campo<string>(x, 'Documento') ?? campo<string>(x, 'Email') ?? null }
}

async function buscar() {
  buscando.value = true
  try {
    const q = lit(busca.value.trim().toLowerCase())
    const sem = `Id ne ${props.registroId}`
    let endpoint: string
    let filtro: string
    let select: string
    if (props.tipo === 'negocios') {
      endpoint = 'Negocios'; select = 'Id,Titulo'
      filtro = [sem, props.funilId ? `FunilId eq ${props.funilId}` : '', q ? `contains(tolower(Titulo),'${q}')` : ''].filter(Boolean).join(' and ')
    } else if (props.tipo === 'contatos') {
      endpoint = 'PessoasContato'; select = 'Id,Nome,Email,Telefone'
      filtro = [sem, props.clienteId ? `ClienteId eq ${props.clienteId}` : '',
        q ? `(contains(tolower(Nome),'${q}') or contains(tolower(Email),'${q}'))` : ''].filter(Boolean).join(' and ')
    } else {
      endpoint = 'Clientes'; select = 'Id,Nome,Documento,Email'
      filtro = [sem, q ? `(contains(tolower(Nome),'${q}') or contains(Documento,'${q}') or contains(tolower(Email),'${q}'))` : ''].filter(Boolean).join(' and ')
    }
    const r = await odataRequest<unknown>('GET', `${endpoint}${montarQuery({ $select: select, $filter: filtro, $orderby: 'Id desc', $top: 8 })}`)
    resultados.value = lista<Registro>(r).map(resumo)
  } catch (e) {
    erro.value = mensagemErro(e, 'Não foi possível buscar')
  } finally {
    buscando.value = false
  }
}

let timer: ReturnType<typeof setTimeout> | undefined
watch(busca, () => {
  clearTimeout(timer)
  timer = setTimeout(() => void buscar(), 300)
})

async function comparar(fica: number, sai: number) {
  carregando.value = true
  erro.value = ''
  try {
    const c = await compararRegistros(props.tipo, fica, sai)
    comparacao.value = c
    mantemId.value = fica
    removeId.value = sai
    // Começa com a sugestão do servidor: o valor do que sai só entra onde o que fica está vazio.
    escolhas.value = Object.fromEntries(c.campos.filter((x) => x.diferente).map((x) => [x.chave, x.padrao]))
  } catch (e) {
    comparacao.value = null
    erro.value = mensagemErro(e, 'Não foi possível comparar os registros')
  } finally {
    carregando.value = false
  }
}

function escolherOutro(r: RegistroMesclagem) {
  void comparar(props.registroId, r.id)
}

function trocar() {
  void comparar(removeId.value, mantemId.value)
}

function voltar() {
  comparacao.value = null
  erro.value = ''
}

function iniciar() {
  busca.value = ''
  resultados.value = []
  comparacao.value = null
  erro.value = ''
  mostrarIguais.value = false
  if (props.outroId) void comparar(props.registroId, props.outroId)
  else void buscar()
}

watch(() => props.modelValue, (aberto) => { if (aberto) iniciar() }, { immediate: true })

async function confirmar() {
  if (!comparacao.value || salvando.value) return
  salvando.value = true
  erro.value = ''
  try {
    // Só vai o que muda: campos em que o usuário escolheu o valor do registro que sai.
    const tomar = Object.fromEntries(Object.entries(escolhas.value).filter(([, v]) => v === 'remove')) as Escolhas
    await mesclarRegistros(props.tipo, mantemId.value, removeId.value, tomar)
    toast.success(`${rotulo.value[0]!.toUpperCase()}${rotulo.value.slice(1)} #${removeId.value} mesclado com #${mantemId.value}.`)
    emit('mesclado', mantemId.value)
    emit('update:modelValue', false)
  } catch (e) {
    erro.value = mensagemErro(e, 'Não foi possível mesclar')
  } finally {
    salvando.value = false
  }
}

const textoVinculos = computed(() => (comparacao.value?.vinculos ?? []).map((v) => `${v.quantidade} ${v.rotulo.toLowerCase()}`).join(', '))
</script>

<template>
  <UiModal :model-value="modelValue" :titulo="`Mesclar ${rotulo}`" largura="760px" @update:model-value="emit('update:modelValue', $event)">
    <p v-if="erro" class="mr-erro" role="alert">{{ erro }}</p>

    <template v-if="etapa === 'buscar'">
      <p class="mr-info">Escolha o {{ rotulo }} duplicado. Ele será mesclado com o registro #{{ registroId }}.</p>
      <label class="mr-busca">
        <i class="mdi mdi-magnify" aria-hidden="true"></i>
        <input v-model="busca" type="search" :placeholder="`Buscar ${rotulo} por nome${tipo === 'clientes' ? ', CNPJ/CPF' : tipo === 'contatos' ? ' ou e-mail' : ''}`" :aria-label="`Buscar ${rotulo}`" />
      </label>
      <p v-if="buscando" class="mr-info" role="status">Buscando...</p>
      <p v-else-if="!resultados.length" class="mr-info">Nenhum {{ rotulo }} encontrado.</p>
      <ul v-else class="mr-lista">
        <li v-for="r in resultados" :key="r.id">
          <button type="button" class="mr-item" @click="escolherOutro(r)">
            <strong>{{ r.titulo || `#${r.id}` }}</strong>
            <small>#{{ r.id }}<template v-if="r.detalhe"> · {{ r.detalhe }}</template></small>
          </button>
        </li>
      </ul>
    </template>

    <template v-else>
      <p v-if="carregando" class="mr-info" role="status">Comparando...</p>
      <template v-else-if="comparacao">
        <div class="mr-troca">
          <p class="mr-info">Escolha, campo a campo, qual valor fica. {{ diferentes ? `${diferentes} ${diferentes === 1 ? 'campo diferente' : 'campos diferentes'}.` : 'Os dois registros têm os mesmos valores.' }}</p>
          <button type="button" class="mr-btn" @click="trocar"><i class="mdi mdi-swap-horizontal" aria-hidden="true"></i> Trocar qual fica</button>
        </div>

        <table class="mr-tabela">
          <thead>
            <tr>
              <th scope="col">Campo</th>
              <th scope="col">Fica: #{{ comparacao.mantem.id }} {{ comparacao.mantem.titulo }}</th>
              <th scope="col">Sai: #{{ comparacao.remove.id }} {{ comparacao.remove.titulo }}</th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="c in camposVisiveis" :key="c.chave" :class="{ 'mr-igual': !c.diferente }">
              <th scope="row">{{ c.rotulo }}<small v-if="c.grupo === 'Personalizado'">personalizado</small></th>
              <template v-if="c.diferente">
                <td>
                  <label class="mr-op">
                    <input v-model="escolhas[c.chave]" type="radio" :name="`mr-${c.chave}`" value="mantem" :aria-label="`${c.rotulo}: manter o valor de quem fica`" />
                    <span :class="{ 'mr-vazio': !c.valorMantem }">{{ c.valorMantem || 'vazio' }}</span>
                  </label>
                </td>
                <td>
                  <label class="mr-op">
                    <input v-model="escolhas[c.chave]" type="radio" :name="`mr-${c.chave}`" value="remove" :aria-label="`${c.rotulo}: usar o valor de quem sai`" />
                    <span :class="{ 'mr-vazio': !c.valorRemove }">{{ c.valorRemove || 'vazio' }}</span>
                  </label>
                </td>
              </template>
              <td v-else colspan="2" class="mr-mesmo"><span :class="{ 'mr-vazio': !c.valorMantem }">{{ c.valorMantem || 'vazio' }}</span></td>
            </tr>
            <tr v-if="!camposVisiveis.length"><td colspan="3" class="mr-info">Nenhum campo diferente.</td></tr>
          </tbody>
        </table>
        <label class="mr-iguais"><input v-model="mostrarIguais" type="checkbox" /> Mostrar campos iguais</label>

        <div class="mr-aviso">
          <i class="mdi mdi-information-outline" aria-hidden="true"></i>
          <p>
            <template v-if="textoVinculos">Passam para o registro que fica: {{ textoVinculos }}. </template>
            O registro #{{ comparacao.remove.id }} será excluído e o histórico do que fica registra "Mesclado com #{{ comparacao.remove.id }}". Não dá para desfazer.
          </p>
        </div>
      </template>
    </template>

    <template #rodape>
      <button v-if="etapa === 'comparar' && !outroId" class="mr-btn" type="button" :disabled="salvando" @click="voltar">Voltar</button>
      <button class="mr-btn" type="button" @click="emit('update:modelValue', false)">Cancelar</button>
      <button v-if="etapa === 'comparar'" class="mr-btn mr-prim" type="button" :disabled="!comparacao || salvando" @click="confirmar">
        {{ salvando ? 'Mesclando...' : 'Mesclar' }}
      </button>
    </template>
  </UiModal>
</template>

<style scoped>
.mr-info { margin: 0 0 10px; font-size: 13px; color: var(--text-secondary); }
.mr-erro { margin: 0 0 10px; padding: 8px 12px; border-radius: 8px; font-size: 13px; color: #ff6b6b; background: rgba(255, 107, 107, .1); }
.mr-busca { position: relative; display: block; margin-bottom: 10px; }
.mr-busca .mdi { position: absolute; left: 11px; top: 50%; transform: translateY(-50%); color: var(--text-muted); pointer-events: none; }
.mr-busca input { width: 100%; padding: 9px 12px 9px 34px; border: 1px solid var(--border); border-radius: 8px; background: var(--bg-primary); color: var(--text-primary); font-size: 13px; font-family: inherit; }
.mr-lista { list-style: none; margin: 0; padding: 0; display: flex; flex-direction: column; gap: 6px; }
.mr-item { width: 100%; display: flex; flex-direction: column; gap: 2px; padding: 9px 12px; text-align: left; border: 1px solid var(--border); border-radius: 8px; background: var(--bg-primary); color: var(--text-primary); cursor: pointer; font-family: inherit; }
.mr-item:hover, .mr-item:focus-visible { border-color: var(--accent); }
.mr-item small { color: var(--text-muted); font-size: 12px; }
.mr-troca { display: flex; align-items: flex-start; justify-content: space-between; gap: 12px; }
.mr-tabela { width: 100%; border-collapse: collapse; font-size: 13px; }
.mr-tabela th, .mr-tabela td { padding: 7px 10px; text-align: left; border-bottom: 1px solid var(--border); vertical-align: top; }
.mr-tabela thead th { font-size: 12px; font-weight: 600; color: var(--text-secondary); }
.mr-tabela tbody th { width: 22%; font-weight: 500; color: var(--text-secondary); }
.mr-tabela th small { display: block; font-size: 11px; color: var(--text-muted); font-weight: 400; }
.mr-op { display: flex; align-items: flex-start; gap: 8px; cursor: pointer; word-break: break-word; }
.mr-op input { margin-top: 3px; accent-color: var(--accent); }
.mr-vazio { color: var(--text-muted); font-style: italic; }
.mr-igual td, .mr-igual th { opacity: .75; }
.mr-mesmo { color: var(--text-secondary); }
.mr-iguais { display: inline-flex; align-items: center; gap: 6px; margin-top: 10px; font-size: 12px; color: var(--text-secondary); }
.mr-aviso { display: flex; gap: 8px; margin-top: 14px; padding: 10px 12px; border-radius: 8px; background: var(--accent-soft); font-size: 12px; color: var(--text-secondary); }
.mr-aviso p { margin: 0; }
.mr-aviso .mdi { color: var(--accent); font-size: 16px; }
.mr-btn { padding: 8px 16px; border-radius: 8px; border: 1px solid var(--border); background: var(--bg-surface); color: var(--text-secondary); font-size: 12px; font-weight: 600; cursor: pointer; white-space: nowrap; }
.mr-prim { background: var(--accent); border-color: var(--accent); color: #000; }
.mr-btn:disabled { opacity: .6; cursor: default; }
</style>
