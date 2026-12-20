<script setup lang="ts">
// Configurações > Campos > Listas de opções: listas reutilizáveis pelos campos Lista e Lista de múltipla escolha.
// Mudar a lista atualiza todos os campos que a usam. Item em uso, ao ser retirado, fica inativo (valores antigos continuam).
import { computed, onMounted, ref } from 'vue'
import { apiRequest } from '@/services/api'
import { useToast } from '@/composables/useToast'

export interface ItemLista { id: number; rotulo: string; ordem: number; cor: string | null; inativo: boolean; emUso: boolean }
export interface ListaOpcoes { id: number; nome: string; descricao: string | null; itens: ItemLista[]; campos: { id: number; nome: string; entidade: string }[] }

interface ItemEdicao { id?: number; rotulo: string; inativo: boolean; emUso: boolean }

const toast = useToast()
const listas = ref<ListaOpcoes[]>([])
const carregando = ref(false)
const editando = ref<ListaOpcoes | null>(null)
const aberto = ref(false)
const nome = ref('')
const descricao = ref('')
const itens = ref<ItemEdicao[]>([])
const novoItem = ref('')
const salvando = ref(false)
const erro = ref('')

const NOMES: Record<string, string> = { Negocio: 'Negócio', Cliente: 'Cliente', PessoaContato: 'Contato', Atividade: 'Atividade', Produto: 'Produto', Proposta: 'Proposta' }
const ativos = computed(() => itens.value.filter((i) => !i.inativo))

async function carregar() {
  carregando.value = true
  try { listas.value = await apiRequest<ListaOpcoes[]>('GET', '/api/listas-opcoes') }
  catch (e) { toast.error(e instanceof Error ? e.message : 'Não foi possível carregar as listas.') }
  finally { carregando.value = false }
}

function abrir(l: ListaOpcoes | null) {
  editando.value = l
  nome.value = l?.nome ?? ''
  descricao.value = l?.descricao ?? ''
  itens.value = (l?.itens ?? []).map((i) => ({ id: i.id, rotulo: i.rotulo, inativo: i.inativo, emUso: i.emUso }))
  novoItem.value = ''
  erro.value = ''
  aberto.value = true
}

function adicionar() {
  const r = novoItem.value.trim()
  if (!r) return
  const igual = itens.value.find((i) => i.rotulo.trim().toLowerCase() === r.toLowerCase())
  if (igual) { if (igual.inativo) igual.inativo = false; else toast.warning('Esse item já existe.'); novoItem.value = ''; return }
  itens.value.push({ rotulo: r, inativo: false, emUso: false })
  novoItem.value = ''
}
function mover(i: number, d: number) {
  const j = i + d
  if (j < 0 || j >= itens.value.length) return
  const l = [...itens.value]
  ;[l[i], l[j]] = [l[j]!, l[i]!]
  itens.value = l
}
/** Item sem uso sai da lista; em uso fica inativo (pode ser reativado). */
function remover(i: number) {
  const item = itens.value[i]!
  if (item.id && item.emUso) item.inativo = true
  else itens.value.splice(i, 1)
}

async function salvar() {
  if (!nome.value.trim()) { erro.value = 'Informe o nome da lista.'; return }
  salvando.value = true
  erro.value = ''
  const corpo = {
    nome: nome.value.trim(), descricao: descricao.value.trim() || null,
    itens: itens.value.filter((i) => i.rotulo.trim()).map((i, ordem) => ({ id: i.id ?? null, rotulo: i.rotulo.trim(), ordem, inativo: i.inativo })),
  }
  try {
    if (editando.value) await apiRequest('PUT', `/api/listas-opcoes/${editando.value.id}`, corpo)
    else await apiRequest('POST', '/api/listas-opcoes', corpo)
    toast.success(editando.value?.campos.length ? 'Lista salva. Os campos que a usam foram atualizados.' : 'Lista salva.')
    aberto.value = false
    await carregar()
  } catch (e) {
    erro.value = e instanceof Error ? e.message : 'Não foi possível salvar a lista.'
  } finally {
    salvando.value = false
  }
}

async function excluir(l: ListaOpcoes) {
  if (!confirm(`Excluir a lista "${l.nome}"?`)) return
  try { await apiRequest('DELETE', `/api/listas-opcoes/${l.id}`); toast.success('Lista excluída.'); await carregar() }
  catch (e) { toast.error(e instanceof Error ? e.message : 'Não foi possível excluir a lista.') }
}

onMounted(carregar)
defineExpose({ carregar })
</script>

<template>
  <div class="lo">
    <div class="lo-topo">
      <p class="lo-ajuda">Listas que vários campos podem usar. Ao mudar uma lista, todos os campos que a usam mudam juntos.</p>
      <button type="button" class="lo-btn lo-primario" @click="abrir(null)"><i class="mdi mdi-plus" aria-hidden="true"></i> Nova lista</button>
    </div>
    <p v-if="carregando" class="lo-ajuda">Carregando…</p>
    <p v-else-if="!listas.length" class="lo-ajuda">Nenhuma lista cadastrada.</p>
    <ul v-else class="lo-lista">
      <li v-for="l in listas" :key="l.id">
        <div class="lo-info">
          <span class="lo-nome">{{ l.nome }}</span>
          <span class="lo-sub">{{ l.itens.filter((i) => !i.inativo).length }} itens · {{ l.campos.length ? `usada em ${l.campos.map((c) => `${c.nome} (${NOMES[c.entidade] ?? c.entidade})`).join(', ')}` : 'nenhum campo usa' }}</span>
        </div>
        <button type="button" class="lo-btn" :aria-label="`Editar lista ${l.nome}`" @click="abrir(l)"><i class="mdi mdi-pencil-outline" aria-hidden="true"></i></button>
        <button type="button" class="lo-btn perigo" :aria-label="`Excluir lista ${l.nome}`" @click="excluir(l)"><i class="mdi mdi-delete-outline" aria-hidden="true"></i></button>
      </li>
    </ul>

    <div v-if="aberto" class="lo-overlay" @click.self="aberto = false">
      <div class="lo-modal" role="dialog" aria-modal="true" :aria-label="editando ? 'Editar lista de opções' : 'Nova lista de opções'">
        <div class="lo-head"><h3>{{ editando ? 'Editar lista de opções' : 'Nova lista de opções' }}</h3><button type="button" aria-label="Fechar" @click="aberto = false"><i class="mdi mdi-close" aria-hidden="true"></i></button></div>
        <div class="lo-corpo">
          <label class="lo-campo"><span>Nome</span><input v-model="nome" maxlength="200" placeholder="Ex.: Segmentos" /></label>
          <label class="lo-campo"><span>Descrição</span><input v-model="descricao" maxlength="500" placeholder="Opcional" /></label>
          <div class="lo-campo">
            <span>Itens ({{ ativos.length }})</span>
            <ul class="lo-itens">
              <li v-for="(it, i) in itens" :key="it.id ?? `novo-${i}`" :class="{ inativo: it.inativo }">
                <input v-model="it.rotulo" maxlength="200" :aria-label="`Item ${i + 1}`" :disabled="it.inativo" />
                <template v-if="it.inativo">
                  <span class="lo-tag">Inativo</span>
                  <button type="button" class="lo-btn" @click="it.inativo = false">Reativar</button>
                </template>
                <template v-else>
                  <button type="button" class="lo-btn" title="Subir" :disabled="i === 0" @click="mover(i, -1)"><i class="mdi mdi-arrow-up" aria-hidden="true"></i></button>
                  <button type="button" class="lo-btn" title="Descer" :disabled="i === itens.length - 1" @click="mover(i, 1)"><i class="mdi mdi-arrow-down" aria-hidden="true"></i></button>
                  <button type="button" class="lo-btn perigo" :title="it.emUso ? 'Em uso: fica inativo' : 'Remover item'" :aria-label="`Remover item ${it.rotulo}`" @click="remover(i)"><i class="mdi mdi-close" aria-hidden="true"></i></button>
                </template>
              </li>
            </ul>
            <div class="lo-novo">
              <input v-model="novoItem" maxlength="200" placeholder="Novo item (Enter para adicionar)" @keydown.enter.prevent="adicionar" />
              <button type="button" class="lo-btn" :disabled="!novoItem.trim()" @click="adicionar"><i class="mdi mdi-plus" aria-hidden="true"></i> Adicionar</button>
            </div>
            <small class="lo-ajuda">Item em uso, ao ser removido, fica inativo: não pode ser escolhido de novo, mas os registros que já o têm continuam mostrando.</small>
          </div>
        </div>
        <div class="lo-pe">
          <span v-if="erro" class="lo-erro" role="alert">{{ erro }}</span>
          <span style="flex:1"></span>
          <button type="button" class="lo-btn" @click="aberto = false">Cancelar</button>
          <button type="button" class="lo-btn lo-primario" :disabled="salvando || !nome.trim()" @click="salvar">{{ salvando ? 'Salvando…' : 'Salvar' }}</button>
        </div>
      </div>
    </div>
  </div>
</template>

<style scoped>
.lo { padding: 16px; display: flex; flex-direction: column; gap: 12px; }
.lo-topo { display: flex; align-items: center; gap: 12px; }
.lo-topo .lo-ajuda { flex: 1; margin: 0; }
.lo-ajuda { font-size: 12px; color: var(--text-muted); }
.lo-lista { list-style: none; margin: 0; padding: 0; display: flex; flex-direction: column; gap: 8px; }
.lo-lista li { display: flex; align-items: center; gap: 8px; padding: 10px 12px; border: 1px solid var(--border); border-radius: 8px; background: var(--bg-surface); }
.lo-info { flex: 1; min-width: 0; display: flex; flex-direction: column; gap: 2px; }
.lo-nome { font-size: 14px; font-weight: 500; color: var(--text-primary); }
.lo-sub { font-size: 12px; color: var(--text-muted); overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.lo-btn { display: inline-flex; align-items: center; gap: 4px; padding: 6px 10px; border: 1px solid var(--border); border-radius: 6px; background: var(--bg-surface); color: var(--text-secondary); font-size: 12px; cursor: pointer; }
.lo-btn:hover:not(:disabled) { color: var(--accent); border-color: var(--accent); }
.lo-btn:disabled { opacity: .4; cursor: not-allowed; }
.lo-btn.perigo:hover { color: var(--danger); border-color: var(--danger); }
.lo-primario { background: var(--accent); border-color: var(--accent); color: #000; font-weight: 600; }
.lo-primario:hover:not(:disabled) { color: #000; background: var(--accent-hover); }
.lo-overlay { position: fixed; inset: 0; background: rgba(0, 0, 0, .7); z-index: 1000; display: flex; align-items: center; justify-content: center; }
.lo-modal { background: var(--bg-primary); border: 1px solid var(--border); border-radius: 14px; width: 560px; max-width: 95vw; max-height: 88vh; display: flex; flex-direction: column; }
.lo-head { display: flex; align-items: center; justify-content: space-between; padding: 14px 20px; border-bottom: 1px solid var(--border); }
.lo-head h3 { margin: 0; font-size: 16px; color: var(--text-primary); }
.lo-head button { border: 0; background: none; color: var(--text-muted); font-size: 20px; cursor: pointer; }
.lo-corpo { padding: 16px 20px; overflow-y: auto; display: flex; flex-direction: column; gap: 14px; }
.lo-campo { display: flex; flex-direction: column; gap: 6px; }
.lo-campo > span { font-size: 11px; font-weight: 600; color: var(--text-muted); text-transform: uppercase; letter-spacing: .3px; }
.lo-campo input, .lo-novo input, .lo-itens input { padding: 8px 10px; border: 1px solid var(--border); border-radius: 8px; background: var(--bg-surface); color: var(--text-primary); font-size: 13px; font-family: inherit; outline: none; }
.lo-itens { list-style: none; margin: 0; padding: 0; display: flex; flex-direction: column; gap: 6px; }
.lo-itens li { display: flex; align-items: center; gap: 4px; }
.lo-itens input { flex: 1; }
.lo-itens li.inativo input { opacity: .55; text-decoration: line-through; }
.lo-tag { font-size: 11px; padding: 2px 8px; border-radius: 999px; background: var(--bg-secondary); color: var(--text-muted); }
.lo-novo { display: flex; gap: 8px; }
.lo-novo input { flex: 1; }
.lo-pe { display: flex; align-items: center; gap: 8px; padding: 12px 20px; border-top: 1px solid var(--border); }
.lo-erro { font-size: 12px; color: var(--danger); }
</style>
