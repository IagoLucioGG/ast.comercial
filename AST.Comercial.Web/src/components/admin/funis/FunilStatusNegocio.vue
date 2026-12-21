<script setup lang="ts">
import { computed, onMounted, ref, watch } from 'vue'
import { odataRequest } from '@/services/api'
import { campo, lista, mensagemErro, type Registro } from '@/composables/useEntidadeDetalhe'
import { useToast } from '@/composables/useToast'

/** Status de andamento que o funil usa, a ordem e o padrão. Ganho e Perdido valem em todos os funis. */
const props = defineProps<{ funilId: number }>()
const emit = defineEmits<{ alterado: [] }>()

interface Status { id: number; nome: string; tipoBase: number; cor: string | null }

const toast = useToast()
const todos = ref<Status[]>([])
const escolhidos = ref<number[]>([])
const padraoId = ref<number | null>(null)
const gravado = ref<{ ids: number[]; padrao: number | null }>({ ids: [], padrao: null })
const usaProprios = ref(false)
const carregando = ref(true)
const salvando = ref(false)

const andamento = computed(() => todos.value.filter((s) => s.tipoBase === 0))
const fixos = computed(() => todos.value.filter((s) => s.tipoBase !== 0))
const porId = computed(() => new Map(todos.value.map((s) => [s.id, s])))
const disponiveis = computed(() => andamento.value.filter((s) => !escolhidos.value.includes(s.id)))
const padraoEfetivo = computed(() => (padraoId.value !== null && escolhidos.value.includes(padraoId.value) ? padraoId.value : escolhidos.value[0] ?? null))
const sujo = computed(() => {
  const ids = usaProprios.value ? escolhidos.value : []
  const padrao = usaProprios.value ? padraoEfetivo.value : null
  return ids.join() !== gravado.value.ids.join() || padrao !== (gravado.value.ids.length ? (gravado.value.padrao ?? gravado.value.ids[0] ?? null) : null)
})

async function carregar() {
  carregando.value = true
  try {
    const [s, f] = await Promise.all([
      // Mesma consulta do detalhe do negócio (a rota não aceita $top acima do limite do OData).
      odataRequest<unknown>('GET', 'Negocios@Status?$orderby=Ordem asc,Id asc'),
      odataRequest<Registro>('GET', `Funis(${props.funilId})`),
    ])
    todos.value = lista<Registro>(s).map((x) => ({
      id: Number(campo(x, 'Id')), nome: String(campo(x, 'Nome') ?? ''), cor: campo<string | null>(x, 'Cor') ?? null,
      // O OData devolve o enum como texto ("Aberto") ou número, conforme a serialização.
      tipoBase: campo(x, 'TipoBase') === 'Aberto' || Number(campo(x, 'TipoBase')) === 0 ? 0 : 1,
    }))
    const ids = (campo<number[] | null>(f, 'StatusNegocioIds') ?? []).map(Number)
    gravado.value = { ids, padrao: campo<number | null>(f, 'StatusNegocioPadraoId') ?? null }
    escolhidos.value = [...ids]
    padraoId.value = gravado.value.padrao
    usaProprios.value = ids.length > 0
  } catch (e) {
    toast.error(mensagemErro(e, 'Não foi possível carregar os status do funil'))
  } finally {
    carregando.value = false
  }
}

function alternarUso() {
  // Ao ligar, começa com o status padrão da empresa para o funil já ter o que usar.
  if (usaProprios.value && !escolhidos.value.length) {
    const inicial = andamento.value.find((s) => s.id === padraoId.value) ?? andamento.value[0]
    if (inicial) { escolhidos.value = [inicial.id]; padraoId.value = inicial.id }
  }
}

function adicionar(valor: string) {
  const id = Number(valor)
  if (id && !escolhidos.value.includes(id)) escolhidos.value = [...escolhidos.value, id]
}

function remover(id: number) {
  escolhidos.value = escolhidos.value.filter((x) => x !== id)
  if (padraoId.value === id) padraoId.value = escolhidos.value[0] ?? null
  if (!escolhidos.value.length) usaProprios.value = false
}

function mover(idx: number, delta: -1 | 1) {
  const j = idx + delta
  const nova = [...escolhidos.value]
  const a = nova[idx]
  const b = nova[j]
  if (a === undefined || b === undefined) return
  nova[idx] = b
  nova[j] = a
  escolhidos.value = nova
}

async function salvar() {
  salvando.value = true
  try {
    const ids = usaProprios.value ? escolhidos.value : []
    await odataRequest('PATCH', `Funis(${props.funilId})`, {
      StatusNegocioIds: ids,
      StatusNegocioPadraoId: ids.length ? padraoEfetivo.value : null,
    })
    toast.success('Status do funil salvos.')
    emit('alterado')
    await carregar()
  } catch (e) {
    toast.error(mensagemErro(e, 'Não foi possível salvar os status do funil'))
  } finally {
    salvando.value = false
  }
}

watch(() => props.funilId, carregar)
onMounted(carregar)
</script>

<template>
  <section class="fs-card" aria-labelledby="fs-titulo">
    <h3 id="fs-titulo">Status dos negócios</h3>
    <p v-if="carregando" class="fs-msg" role="status"><i class="mdi mdi-loading mdi-spin"></i> Carregando status...</p>
    <template v-else>
      <label class="fs-check">
        <input v-model="usaProprios" type="checkbox" @change="alternarUso" />
        <span><strong>Usar status próprios neste funil</strong><small>Desmarcado, o funil aceita todos os status de andamento da empresa.</small></span>
      </label>
      <template v-if="usaProprios">
        <ol class="fs-lista" aria-label="Status de andamento do funil, na ordem">
          <li v-for="(id, idx) in escolhidos" :key="id">
            <span class="fs-ponto" :style="{ background: porId.get(id)?.cor ?? 'var(--text-muted)' }" aria-hidden="true"></span>
            <span class="fs-nome">{{ porId.get(id)?.nome ?? `Status ${id}` }}</span>
            <label class="fs-padrao">
              <input v-model="padraoId" type="radio" name="fs-padrao" :value="id" :checked="padraoEfetivo === id" :aria-label="`Padrão: ${porId.get(id)?.nome}`" />
              <span>Padrão</span>
            </label>
            <button type="button" class="fs-ic" :disabled="idx === 0" :aria-label="`Subir ${porId.get(id)?.nome}`" title="Subir" @click="mover(idx, -1)"><i class="mdi mdi-arrow-up" aria-hidden="true"></i></button>
            <button type="button" class="fs-ic" :disabled="idx === escolhidos.length - 1" :aria-label="`Descer ${porId.get(id)?.nome}`" title="Descer" @click="mover(idx, 1)"><i class="mdi mdi-arrow-down" aria-hidden="true"></i></button>
            <button type="button" class="fs-ic fs-del" :aria-label="`Tirar ${porId.get(id)?.nome} do funil`" title="Tirar do funil" @click="remover(id)"><i class="mdi mdi-close" aria-hidden="true"></i></button>
          </li>
        </ol>
        <label v-if="disponiveis.length" class="fs-add">
          <span>Adicionar status</span>
          <select aria-label="Adicionar status de andamento" @change="adicionar(($event.target as HTMLSelectElement).value); ($event.target as HTMLSelectElement).value = ''">
            <option value="">Escolha um status</option>
            <option v-for="s in disponiveis" :key="s.id" :value="s.id">{{ s.nome }}</option>
          </select>
        </label>
        <p class="fs-ajuda">O padrão vale para negócios novos e reabertos. Ao mover um negócio para este funil com um status que ele não usa, o negócio passa para o padrão.</p>
      </template>
      <p class="fs-ajuda">Sempre disponíveis, em todos os funis: {{ fixos.map((s) => s.nome).join(', ') || 'Ganho e Perdido' }}.</p>
      <div class="fs-rodape">
        <button type="button" class="fs-btn" :disabled="!sujo || salvando" @click="salvar">
          <i class="mdi" :class="salvando ? 'mdi-loading mdi-spin' : 'mdi-content-save-outline'" aria-hidden="true"></i> Salvar status
        </button>
      </div>
    </template>
  </section>
</template>

<style scoped>
.fs-card { background: var(--bg-surface); border: 1px solid var(--border); border-radius: 12px; padding: 16px 18px; display: flex; flex-direction: column; gap: 10px; }
.fs-card h3 { font-size: 13px; font-weight: 700; text-transform: uppercase; letter-spacing: .5px; color: var(--text-muted); margin: 0 0 2px; }
.fs-msg, .fs-ajuda { margin: 0; font-size: 12px; color: var(--text-secondary); }
.fs-check { display: flex; align-items: flex-start; gap: 10px; cursor: pointer; }
.fs-check input { margin-top: 3px; width: 16px; height: 16px; accent-color: var(--accent); }
.fs-check span { display: flex; flex-direction: column; font-size: 13px; color: var(--text-primary); }
.fs-check small { color: var(--text-muted); font-size: 12px; }
.fs-lista { list-style: none; margin: 0; padding: 0; display: flex; flex-direction: column; gap: 6px; }
.fs-lista li { display: flex; align-items: center; gap: 8px; border: 1px solid var(--border); border-radius: 10px; padding: 6px 10px; background: var(--bg-secondary); }
.fs-ponto { width: 10px; height: 10px; border-radius: 50%; flex-shrink: 0; }
.fs-nome { flex: 1; min-width: 0; font-size: 13px; color: var(--text-primary); overflow-wrap: anywhere; }
.fs-padrao { display: inline-flex; align-items: center; gap: 4px; font-size: 12px; color: var(--text-secondary); cursor: pointer; }
.fs-padrao input { accent-color: var(--accent); }
.fs-ic { width: 28px; height: 28px; border: 1px solid transparent; border-radius: 6px; background: transparent; color: var(--text-muted); cursor: pointer; font-size: 16px; }
.fs-ic:hover:not(:disabled), .fs-ic:focus-visible { background: var(--bg-elevated); color: var(--text-primary); border-color: var(--border); outline: none; }
.fs-ic:disabled { opacity: .35; cursor: not-allowed; }
.fs-del:hover:not(:disabled) { color: var(--danger); }
.fs-add { display: flex; flex-direction: column; gap: 4px; font-size: 12px; color: var(--text-secondary); max-width: 320px; }
.fs-add select { padding: 8px 10px; border-radius: 8px; border: 1px solid var(--border); background: var(--bg-primary); color: var(--text-primary); font-size: 13px; }
.fs-rodape { display: flex; justify-content: flex-end; }
.fs-btn { display: inline-flex; align-items: center; gap: 6px; padding: 8px 14px; border: 1px solid var(--accent); border-radius: 8px; background: var(--accent); color: #000; font-size: 13px; font-weight: 600; cursor: pointer; }
.fs-btn:hover:not(:disabled) { background: var(--accent-hover); }
.fs-btn:disabled { opacity: .5; cursor: not-allowed; }
</style>
