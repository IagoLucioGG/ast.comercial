<script setup lang="ts">
// Colaboradores de um negócio ou cliente: usuários que trabalham o registro junto com o responsável.
// Com escopo "Próprios", o colaborador vê e edita o registro como se fosse dele.
import { computed, ref, watch } from 'vue'
import { apiRequest, odataTodos } from '@/services/api'
import { useToast } from '@/composables/useToast'
import { mensagemErro } from '@/composables/useEntidadeDetalhe'

interface Colaborador { id: number; nome: string; fotoUrl: string | null }
interface UsuarioOpcao { Id: number; Nome: string }

const props = defineProps<{
  entidade: 'negocios' | 'clientes'
  registroId: number | null
  podeEditar: boolean
  /** O responsável não aparece como opção de colaborador. */
  responsavelId?: number | null
}>()
const emit = defineEmits<{ alterado: [colaboradores: Colaborador[]] }>()

const toast = useToast()
const colaboradores = ref<Colaborador[]>([])
const carregando = ref(false)
const editando = ref(false)
const salvando = ref(false)
const usuarios = ref<UsuarioOpcao[]>([])
const selecionados = ref<number[]>([])
const busca = ref('')

const iniciais = (nome: string) => nome.split(/\s+/).filter(Boolean).slice(0, 2).map((p) => p[0]!.toUpperCase()).join('')

async function carregar() {
  if (props.registroId === null) { colaboradores.value = []; return }
  carregando.value = true
  try {
    colaboradores.value = await apiRequest<Colaborador[]>('GET', `/api/${props.entidade}/${props.registroId}/colaboradores`)
  } catch {
    colaboradores.value = [] // sem permissão ou registro fora do escopo: a seção fica vazia
  } finally {
    carregando.value = false
  }
}
watch(() => [props.entidade, props.registroId], () => { editando.value = false; void carregar() }, { immediate: true })

async function editar() {
  selecionados.value = colaboradores.value.map((c) => c.id)
  busca.value = ''
  editando.value = true
  if (usuarios.value.length) return
  try {
    const filtro = encodeURIComponent("Ativo eq true and Tipo eq 'Normal'")
    usuarios.value = await odataTodos<UsuarioOpcao>(`Usuarios?$select=Id,Nome&$filter=${filtro}&$orderby=Nome`)
  } catch (e) {
    toast.error(mensagemErro(e, 'Não foi possível carregar os usuários.'))
  }
}

const opcoes = computed(() => {
  const q = busca.value.trim().toLowerCase()
  return usuarios.value.filter((u) => u.Id !== props.responsavelId && (!q || u.Nome.toLowerCase().includes(q)))
})

function alternar(id: number) {
  selecionados.value = selecionados.value.includes(id) ? selecionados.value.filter((x) => x !== id) : [...selecionados.value, id]
}

async function salvar() {
  if (props.registroId === null || salvando.value) return
  salvando.value = true
  try {
    colaboradores.value = await apiRequest<Colaborador[]>('PUT', `/api/${props.entidade}/${props.registroId}/colaboradores`, { usuarioIds: selecionados.value })
    editando.value = false
    toast.success('Colaboradores atualizados.')
    emit('alterado', colaboradores.value)
  } catch (e) {
    toast.error(mensagemErro(e, 'Não foi possível salvar os colaboradores.'))
  } finally {
    salvando.value = false
  }
}
</script>

<template>
  <div class="colab">
    <div class="colab-cab">
      <h4>Colaboradores</h4>
      <button v-if="podeEditar && !editando" type="button" class="colab-link" @click="editar">Editar</button>
    </div>

    <template v-if="!editando">
      <p v-if="carregando" class="colab-vazio">Carregando…</p>
      <ul v-else-if="colaboradores.length" class="colab-lista">
        <li v-for="c in colaboradores" :key="c.id" class="colab-chip" :title="c.nome">
          <span class="av-iniciais colab-av"><img v-if="c.fotoUrl" :src="c.fotoUrl" :alt="''" /><template v-else>{{ iniciais(c.nome) }}</template></span>
          {{ c.nome }}
        </li>
      </ul>
      <p v-else class="colab-vazio">Ninguém além do responsável.</p>
    </template>

    <div v-else class="colab-editor">
      <input v-model="busca" type="search" class="colab-busca" placeholder="Buscar usuário…" aria-label="Buscar usuário para colaborar" />
      <ul class="colab-opcoes" role="group" aria-label="Usuários">
        <li v-for="u in opcoes" :key="u.Id">
          <label><input type="checkbox" :checked="selecionados.includes(u.Id)" @change="alternar(u.Id)" /> {{ u.Nome }}</label>
        </li>
        <li v-if="!opcoes.length" class="colab-vazio">Nenhum usuário encontrado.</li>
      </ul>
      <p class="colab-ajuda">Colaboradores enxergam e trabalham o registro mesmo quando o perfil deles só alcança os próprios registros.</p>
      <div class="colab-acoes">
        <button type="button" class="colab-btn" @click="editando = false">Cancelar</button>
        <button type="button" class="colab-btn pri" :disabled="salvando" @click="salvar">{{ salvando ? 'Salvando…' : 'Salvar' }}</button>
      </div>
    </div>
  </div>
</template>

<style scoped>
.colab { display: flex; flex-direction: column; gap: 8px; }
.colab-cab { display: flex; align-items: center; justify-content: space-between; }
.colab-cab h4 { margin: 0; font-size: 12px; font-weight: 600; text-transform: uppercase; letter-spacing: .4px; color: var(--text-muted); }
.colab-link { border: 0; background: none; color: var(--accent); font-size: 12px; cursor: pointer; padding: 0; }
.colab-link:hover { text-decoration: underline; }
.colab-lista { list-style: none; margin: 0; padding: 0; display: flex; flex-wrap: wrap; gap: 6px; }
.colab-chip { display: inline-flex; align-items: center; gap: 6px; padding: 3px 10px 3px 3px; border: 1px solid var(--border); border-radius: 999px; font-size: 12px; color: var(--text-primary); background: var(--bg-surface); }
.colab-av { width: 22px; height: 22px; font-size: 10px; overflow: hidden; }
.colab-av img { width: 100%; height: 100%; object-fit: cover; }
.colab-vazio { margin: 0; font-size: 12px; color: var(--text-muted); }
.colab-editor { display: flex; flex-direction: column; gap: 8px; }
.colab-busca { padding: 6px 10px; border: 1px solid var(--border); border-radius: 6px; background: var(--bg-secondary); color: var(--text-primary); font-size: 13px; }
.colab-opcoes { list-style: none; margin: 0; padding: 4px; max-height: 180px; overflow: auto; border: 1px solid var(--border); border-radius: 6px; }
.colab-opcoes label { display: flex; align-items: center; gap: 8px; padding: 5px 6px; font-size: 13px; color: var(--text-primary); cursor: pointer; border-radius: 4px; }
.colab-opcoes label:hover { background: var(--bg-secondary); }
.colab-opcoes input { accent-color: var(--accent); }
.colab-ajuda { margin: 0; font-size: 11px; color: var(--text-muted); line-height: 1.4; }
.colab-acoes { display: flex; justify-content: flex-end; gap: 6px; }
.colab-btn { padding: 5px 12px; border: 1px solid var(--border); border-radius: 6px; background: var(--bg-surface); color: var(--text-primary); font-size: 12px; cursor: pointer; }
.colab-btn.pri { background: var(--accent); border-color: var(--accent); color: #fff; }
.colab-btn:disabled { opacity: .6; cursor: not-allowed; }
</style>
