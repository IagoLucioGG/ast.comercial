<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useRouter } from 'vue-router'
import UiBadge from '@/components/ui/UiBadge.vue'
import UiModal from '@/components/ui/UiModal.vue'
import UiTabs from '@/components/ui/UiTabs.vue'
import { apiRequest, montarQuery, odataDelete, odataPost, odataRequest, odataTodos } from '@/services/api'
import { useToast } from '@/composables/useToast'
import './comum/admin-comum.css'

/**
 * Lista dos modelos de documento: onde cada um vale (padrão, equipes, funis) e as ações. A edição é na tela do editor.
 */
interface Modelo {
  Id: number; Nome: string; Descricao: string | null; EntidadeAlvo: string; Tipo?: string; FormularioId?: number | null; Padrao: boolean; Ordem: number
  EquipesPermitidas?: number[]; FunisPermitidos?: number[]; FunisPadrao?: number[]
}
interface Opcao { Id: number; Nome: string }

const router = useRouter()
const toast = useToast()
const todos = ref<Modelo[]>([])
type TipoModelo = 'Proposta' | 'Documento'
/** Aba aberta: cada modelo é de um tipo, e o padrão (da empresa e dos funis) vale dentro do tipo. */
const aba = ref<TipoModelo>('Proposta')
const tipoDe = (m: Modelo): TipoModelo => (m.Tipo === 'Documento' ? 'Documento' : 'Proposta')
const modelos = computed(() => todos.value.filter((m) => tipoDe(m) === aba.value))
const abas = computed(() => [
  { chave: 'Proposta', rotulo: 'Propostas', contador: todos.value.filter((m) => tipoDe(m) === 'Proposta').length },
  { chave: 'Documento', rotulo: 'Documentos', contador: todos.value.filter((m) => tipoDe(m) === 'Documento').length },
])
const formularios = ref<Opcao[]>([])
const nomeFormulario = computed(() => new Map(formularios.value.map((f) => [f.Id, f.Nome])))
const equipes = ref<Opcao[]>([])
const funis = ref<Opcao[]>([])
const carregando = ref(true)
const erro = ref('')
const ocupado = ref(false)

const nomeEquipe = computed(() => new Map(equipes.value.map((e) => [e.Id, e.Nome])))
const nomeFunil = computed(() => new Map(funis.value.map((f) => [f.Id, f.Nome])))
const nomes = (ids: number[] | undefined, mapa: Map<number, string>) => (ids ?? []).map((id) => mapa.get(id) ?? `#${id}`).join(', ')

async function carregar() {
  carregando.value = true
  erro.value = ''
  try {
    const [ms, es, fs, fo] = await Promise.allSettled([
      odataTodos<Modelo>(`ModelosDocumento${montarQuery({ $orderby: 'Ordem,Nome,Id' })}`),
      odataTodos<Opcao>(`Equipes${montarQuery({ $select: 'Id,Nome', $orderby: 'Nome,Id' })}`),
      odataTodos<Opcao>(`Funis${montarQuery({ $select: 'Id,Nome', $orderby: 'Ordem,Nome,Id' })}`),
      odataTodos<Opcao>(`Formularios${montarQuery({ $filter: "EntidadeAlvo eq 'Proposta'", $select: 'Id,Nome', $orderby: 'Nome,Id' })}`),
    ])
    if (ms.status === 'rejected') throw ms.reason
    todos.value = ms.value
    equipes.value = es.status === 'fulfilled' ? es.value : []
    funis.value = fs.status === 'fulfilled' ? fs.value : []
    formularios.value = fo.status === 'fulfilled' ? fo.value : []
  } catch (e) {
    erro.value = e instanceof Error ? e.message : 'Não foi possível carregar os modelos.'
  } finally {
    carregando.value = false
  }
}

function editar(m: Modelo) { router.push({ name: 'editor-modelo', params: { id: m.Id } }) }

// ---------- novo ----------
const novoAberto = ref(false)
const novoForm = ref({ Nome: '', Descricao: '' })
function abrirNovo() { novoForm.value = { Nome: '', Descricao: '' }; novoAberto.value = true }
async function criar() {
  const nome = novoForm.value.Nome.trim()
  if (!nome) return
  ocupado.value = true
  try {
    const m = await odataPost<Modelo>('ModelosDocumento', { Nome: nome, Descricao: novoForm.value.Descricao.trim() || null, EntidadeAlvo: 'Proposta', Tipo: aba.value })
    novoAberto.value = false
    editar(m)
  } catch (e) {
    toast.error(e instanceof Error ? e.message : 'Não foi possível criar o modelo.')
  } finally {
    ocupado.value = false
  }
}

// ---------- duplicar ----------
async function duplicar(m: Modelo) {
  ocupado.value = true
  try {
    const copia = await odataRequest<{ Id: number; Nome: string }>('POST', `ModelosDocumento(${m.Id})/Duplicar`, {})
    toast.success(`Criado "${copia.Nome}".`)
    await carregar()
  } catch (e) {
    toast.error(e instanceof Error ? e.message : 'Não foi possível duplicar o modelo.')
  } finally {
    ocupado.value = false
  }
}

// ---------- excluir ----------
const excluindo = ref<Modelo | null>(null)
const confirmaAberta = ref(false)
function pedirExclusao(m: Modelo) { excluindo.value = m; confirmaAberta.value = true }
async function excluir() {
  if (!excluindo.value) return
  ocupado.value = true
  try {
    await odataDelete('ModelosDocumento', excluindo.value.Id)
    toast.success('Modelo excluído.')
    confirmaAberta.value = false
    await carregar()
  } catch (e) {
    toast.error(e instanceof Error ? e.message : 'Não foi possível excluir o modelo.')
    confirmaAberta.value = false
  } finally {
    ocupado.value = false
  }
}

// ---------- importar do Ploomes ----------
const importando = ref(false)
async function importarPloomes() {
  importando.value = true
  try {
    const r = await apiRequest<{ mensagem?: string; erro?: string }>('POST', '/api/importar-modelo-ploomes')
    toast.success(r?.mensagem || 'Importação concluída.')
    await carregar()
  } catch (e) {
    toast.error(e instanceof Error ? e.message : 'Não foi possível importar.')
  } finally {
    importando.value = false
  }
}

onMounted(carregar)
</script>

<template>
  <div class="adm-tela">
    <div class="adm-barra">
      <button type="button" class="adm-btn primario" @click="abrirNovo"><i aria-hidden="true" class="mdi mdi-plus"></i> Novo modelo</button>
      <button type="button" class="adm-btn" :disabled="importando" @click="importarPloomes">
        <i aria-hidden="true" class="mdi mdi-cloud-download-outline"></i> {{ importando ? 'Importando...' : 'Importar Ploomes' }}
      </button>
      <span class="adm-total">{{ modelos.length === 1 ? '1 modelo' : `${modelos.length} modelos` }}</span>
    </div>

    <UiTabs v-model="aba" :abas="abas" />
    <p v-if="carregando" class="adm-vazio" role="status">Carregando...</p>
    <div v-else-if="erro" class="adm-erro" role="alert">
      <p>{{ erro }}</p>
      <button type="button" class="adm-btn" @click="carregar">Tentar novamente</button>
    </div>
    <p v-else-if="!modelos.length" class="adm-vazio">
      {{ aba === 'Documento' ? 'Nenhum modelo de documento. Crie o primeiro para gerar contratos e termos.' : 'Nenhum modelo de proposta. Crie o primeiro para gerar o documento (e o PDF) das propostas.' }}
    </p>

    <div v-else class="adm-tabela-wrap">
      <table class="adm-tabela" aria-label="Modelos de documento">
        <thead>
          <tr><th>Nome</th><th>Onde vale</th><th></th></tr>
        </thead>
        <tbody>
          <tr v-for="m in modelos" :key="m.Id">
            <td class="adm-principal">
              <button type="button" class="md-nome" @click="editar(m)">{{ m.Nome }}</button>
              <div v-if="m.Descricao" class="adm-sub">{{ m.Descricao }}</div>
            </td>
            <td>
              <div class="md-chips">
                <UiBadge v-if="m.Padrao" tom="destaque">Padrão da empresa</UiBadge>
                <UiBadge v-if="m.FunisPadrao?.length" tom="info" :title="nomes(m.FunisPadrao, nomeFunil)">Padrão em {{ nomes(m.FunisPadrao, nomeFunil) }}</UiBadge>
                <UiBadge v-if="m.FormularioId" tom="info">Formulário: {{ nomeFormulario.get(m.FormularioId) ?? `#${m.FormularioId}` }}</UiBadge>
                <UiBadge :title="m.EquipesPermitidas?.length ? nomes(m.EquipesPermitidas, nomeEquipe) : undefined">
                  Equipes: {{ m.EquipesPermitidas?.length ? nomes(m.EquipesPermitidas, nomeEquipe) : 'todas' }}
                </UiBadge>
                <UiBadge :title="m.FunisPermitidos?.length ? nomes(m.FunisPermitidos, nomeFunil) : undefined">
                  Funis: {{ m.FunisPermitidos?.length ? nomes(m.FunisPermitidos, nomeFunil) : 'todos' }}
                </UiBadge>
              </div>
            </td>
            <td class="adm-acoes">
              <button type="button" class="adm-icone" :aria-label="`Editar ${m.Nome}`" title="Editar" @click="editar(m)"><i aria-hidden="true" class="mdi mdi-pencil-outline"></i></button>
              <button type="button" class="adm-icone" :disabled="ocupado" :aria-label="`Duplicar ${m.Nome}`" title="Duplicar" @click="duplicar(m)"><i aria-hidden="true" class="mdi mdi-content-copy"></i></button>
              <button type="button" class="adm-icone perigo" :disabled="ocupado" :aria-label="`Excluir ${m.Nome}`" title="Excluir" @click="pedirExclusao(m)"><i aria-hidden="true" class="mdi mdi-delete-outline"></i></button>
            </td>
          </tr>
        </tbody>
      </table>
    </div>

    <UiModal v-model="novoAberto" titulo="Novo modelo" largura="440px">
      <form class="adm-form" @submit.prevent="criar">
        <div class="adm-campo">
          <label for="md-nome">Nome <span class="adm-obrig">*</span></label>
          <input id="md-nome" v-model="novoForm.Nome" class="adm-input" :placeholder="aba === 'Documento' ? 'Ex.: Contrato de serviço' : 'Ex.: Proposta comercial'" maxlength="200" />
        </div>
        <div class="adm-campo">
          <label for="md-desc">Descrição</label>
          <input id="md-desc" v-model="novoForm.Descricao" class="adm-input" placeholder="Opcional" maxlength="500" />
        </div>
      </form>
      <template #rodape>
        <button type="button" class="adm-btn" :disabled="ocupado" @click="novoAberto = false">Cancelar</button>
        <button type="button" class="adm-btn primario" :disabled="ocupado || !novoForm.Nome.trim()" @click="criar">Criar e editar</button>
      </template>
    </UiModal>

    <UiModal v-model="confirmaAberta" titulo="Excluir modelo" largura="440px">
      <p class="confirma">Excluir o modelo <strong>{{ excluindo?.Nome }}</strong>? Documentos já gerados continuam nas propostas.</p>
      <template #rodape>
        <button type="button" class="adm-btn" :disabled="ocupado" @click="confirmaAberta = false">Cancelar</button>
        <button type="button" class="adm-btn perigo" :disabled="ocupado" @click="excluir">Excluir</button>
      </template>
    </UiModal>
  </div>
</template>

<style scoped>
.md-nome { background: none; border: none; padding: 0; color: var(--text-primary); font: inherit; font-weight: 500; cursor: pointer; text-align: left; }
.md-nome:hover { color: var(--accent); text-decoration: underline; }
.md-chips { display: flex; flex-wrap: wrap; gap: 6px; }
.confirma { margin: 0; font-size: 13px; color: var(--text-secondary); }
</style>
