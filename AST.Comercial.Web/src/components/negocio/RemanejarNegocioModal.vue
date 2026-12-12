<script setup lang="ts">
// Remanejar um negócio para outro funil: só aparecem os funis que o usuário vê e que o funil atual permite.
// O servidor confere tudo de novo (permissão do perfil, regra do funil e acesso ao destino).
import { computed, ref, watch } from 'vue'
import UiModal from '@/components/ui/UiModal.vue'
import { montarQuery, odataRequest } from '@/services/api'
import { campo, lista, mensagemErro, type Registro } from '@/composables/useEntidadeDetalhe'
import { useToast } from '@/composables/useToast'

const props = defineProps<{ modelValue: boolean; negocioId: number; funilAtualId: number | null }>()
const emit = defineEmits<{ 'update:modelValue': [v: boolean]; movido: [] }>()

interface FunilOpcao { id: number; nome: string; remanejamento: string; destinos: number[] }
interface EtapaOpcao { id: number; nome: string; funilId: number; ordem: number }

const toast = useToast()
const funis = ref<FunilOpcao[]>([])
const etapas = ref<EtapaOpcao[]>([])
const carregando = ref(false)
const salvando = ref(false)
const destinoId = ref<number | null>(null)
const etapaId = ref<number | null>(null)

const atual = computed(() => funis.value.find((f) => f.id === props.funilAtualId) ?? null)
const destinos = computed(() => {
  const origem = atual.value
  if (!origem || origem.remanejamento === 'Nenhum') return []
  return funis.value.filter((f) => f.id !== origem.id && (origem.remanejamento !== 'Lista' || origem.destinos.includes(f.id)))
})
const etapasDestino = computed(() => etapas.value.filter((e) => e.funilId === destinoId.value).sort((a, b) => a.ordem - b.ordem))

async function carregar() {
  carregando.value = true
  try {
    const [f, e] = await Promise.all([
      odataRequest<unknown>('GET', `Negocios@Funis${montarQuery({ $select: 'Id,Nome,Ordem,Remanejamento,FunisDestino', $orderby: 'Ordem asc,Id asc' })}`),
      odataRequest<unknown>('GET', `Negocios@Etapas${montarQuery({ $select: 'Id,Nome,Ordem,FunilId', $orderby: 'Ordem asc' })}`),
    ])
    funis.value = lista<Registro>(f).map((x) => ({
      id: Number(campo(x, 'Id')), nome: String(campo(x, 'Nome') ?? ''),
      remanejamento: String(campo(x, 'Remanejamento') ?? 'Todos'),
      destinos: (campo<unknown[]>(x, 'FunisDestino') ?? []).map(Number),
    }))
    etapas.value = lista<Registro>(e).map((x) => ({
      id: Number(campo(x, 'Id')), nome: String(campo(x, 'Nome') ?? ''), funilId: Number(campo(x, 'FunilId')), ordem: Number(campo(x, 'Ordem') ?? 0),
    }))
  } catch (err) {
    toast.error(mensagemErro(err, 'Não foi possível carregar os funis'))
  } finally {
    carregando.value = false
  }
}

watch(() => props.modelValue, (aberto) => {
  if (!aberto) return
  destinoId.value = null
  etapaId.value = null
  void carregar()
})
// Ao escolher o funil, começa na primeira etapa dele.
watch(destinoId, () => { etapaId.value = etapasDestino.value[0]?.id ?? null })

async function confirmar() {
  if (destinoId.value === null || etapaId.value === null || salvando.value) return
  salvando.value = true
  try {
    await odataRequest('PATCH', `Negocios(${props.negocioId})`, { FunilId: destinoId.value, EtapaId: etapaId.value })
    toast.success(`Negócio movido para o funil ${funis.value.find((f) => f.id === destinoId.value)?.nome ?? ''}.`)
    emit('movido')
    emit('update:modelValue', false)
  } catch (err) {
    toast.error(mensagemErro(err, 'Não foi possível mover o negócio'))
  } finally {
    salvando.value = false
  }
}
</script>

<template>
  <UiModal :model-value="modelValue" titulo="Mover para outro funil" largura="440px" @update:model-value="emit('update:modelValue', $event)">
    <p v-if="carregando" class="rn-info" role="status">Carregando funis...</p>
    <p v-else-if="atual && atual.remanejamento === 'Nenhum'" class="rn-info">O funil "{{ atual.nome }}" não permite remanejar negócios para outro funil.</p>
    <p v-else-if="!destinos.length" class="rn-info">Não há outro funil disponível para este negócio.</p>
    <template v-else>
      <label class="rn-campo">
        <span>Funil de destino</span>
        <select v-model="destinoId">
          <option :value="null" disabled>Escolha o funil</option>
          <option v-for="f in destinos" :key="f.id" :value="f.id">{{ f.nome }}</option>
        </select>
      </label>
      <label class="rn-campo">
        <span>Etapa</span>
        <select v-model="etapaId" :disabled="destinoId === null">
          <option v-for="e in etapasDestino" :key="e.id" :value="e.id">{{ e.nome }}</option>
        </select>
      </label>
    </template>
    <template #rodape>
      <button class="rn-btn" type="button" @click="emit('update:modelValue', false)">Cancelar</button>
      <button class="rn-btn rn-prim" type="button" :disabled="destinoId === null || etapaId === null || salvando" @click="confirmar">
        {{ salvando ? 'Movendo...' : 'Mover negócio' }}
      </button>
    </template>
  </UiModal>
</template>

<style scoped>
.rn-info { font-size: 13px; color: var(--text-secondary); }
.rn-campo { display: flex; flex-direction: column; gap: 6px; margin-bottom: 12px; font-size: 12px; color: var(--text-secondary); }
.rn-campo select { padding: 9px 12px; border-radius: 8px; border: 1px solid var(--border); background: var(--bg-primary); color: var(--text-primary); font-size: 13px; }
.rn-btn { padding: 8px 16px; border-radius: 8px; border: 1px solid var(--border); background: var(--bg-surface); color: var(--text-secondary); font-size: 12px; font-weight: 600; cursor: pointer; }
.rn-prim { background: var(--accent); border-color: var(--accent); color: #000; }
.rn-btn:disabled { opacity: .6; cursor: default; }
</style>
