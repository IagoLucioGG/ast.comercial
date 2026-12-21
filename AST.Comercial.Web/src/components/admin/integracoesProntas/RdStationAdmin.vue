<script setup lang="ts">
// RD Station Marketing: o RD envia cada conversão de lead para uma URL secreta, e o sistema cria cliente, contato e negócio.
import { computed, onMounted, ref } from 'vue'
import UiModal from '@/components/ui/UiModal.vue'
import UiSwitch from '@/components/ui/UiSwitch.vue'
import { useToast } from '@/composables/useToast'
import { useFunisStore } from '@/stores/funis'
import { odataTodos } from '@/services/api'
import { dataHoraBr, ehIntegracao, msgErro } from '../comum/adminApi'
import { integracoesProntasApi as api, limparMapeamento, urlPublica, type CamposRd, type ConexaoRd, type EntradaConexaoRd, type MapeamentoRd } from './integracoesProntas'
import '../comum/admin-comum.css'
const toast = useToast()
const funisStore = useFunisStore()
const itens = ref<ConexaoRd[]>([])
const urlBase = ref<string | null>(null)
const carregando = ref(false)
const erro = ref('')
const campos = ref<CamposRd>({ origens: [], destinos: [], padrao: [] })
const usuarios = ref<{ id: number; nome: string }[]>([])
const etiquetas = ref<{ id: number; nome: string }[]>([])
async function carregar() {
  carregando.value = true
  erro.value = ''
  try {
    const r = await api.rd.listar()
    itens.value = r.conexoes
    urlBase.value = r.urlBase
  } catch (e) {
    erro.value = msgErro(e, 'Não foi possível carregar as conexões.')
  } finally { carregando.value = false }
}
async function carregarApoio() {
  const [c, u, e] = await Promise.allSettled([
    api.rd.campos(),
    odataTodos<{ Id: number; Nome: string; Tipo?: unknown }>('Usuarios?$select=Id,Nome,Tipo&$orderby=Nome asc'),
    odataTodos<{ Id: number; Nome: string }>('Etiquetas?$select=Id,Nome&$orderby=Nome asc'),
    funisStore.carregar(),
  ])
  if (c.status === 'fulfilled') campos.value = c.value
  if (u.status === 'fulfilled') usuarios.value = u.value.filter((x) => !ehIntegracao(x.Tipo)).map((x) => ({ id: x.Id, nome: x.Nome }))
  if (e.status === 'fulfilled') etiquetas.value = e.value.map((x) => ({ id: x.Id, nome: x.Nome }))
}
onMounted(() => { void carregar(); void carregarApoio() })

const linkDe = (c: ConexaoRd) => urlPublica(c.caminho, urlBase.value)
async function copiar(texto: string, mensagem: string) {
  try { await navigator.clipboard.writeText(texto); toast.success(mensagem) } catch { toast.error('Não foi possível copiar. Selecione o texto e copie manualmente.') }
}
const nomeFunil = (id: number) => funisStore.funis.find((f) => f.id === id)?.nome ?? ''

// ---------------------------------------------------------------- ativar / nova URL / excluir
const alterando = ref<number | null>(null)
async function alternar(c: ConexaoRd, ligada: boolean) {
  alterando.value = c.id
  try {
    const novo = await api.rd.definirHabilitada(c.id, ligada)
    itens.value = itens.value.map((x) => (x.id === c.id ? novo : x))
    toast.success(ligada ? 'Conexão ativada.' : 'Conexão desativada. A URL deixa de aceitar leads.')
  } catch (e) { toast.error(msgErro(e)) } finally { alterando.value = null }
}
const regenerando = ref<ConexaoRd | null>(null)
const confirmandoNovaUrl = computed({ get: () => !!regenerando.value, set: (v) => { if (!v) regenerando.value = null } })
async function gerarNovaUrl() {
  const c = regenerando.value
  if (!c) return
  try {
    const novo = await api.rd.regenerarToken(c.id)
    itens.value = itens.value.map((x) => (x.id === c.id ? novo : x))
    toast.success('Nova URL gerada. Atualize o webhook no RD Station.')
    regenerando.value = null
  } catch (e) { toast.error(msgErro(e)) }
}
const excluindo = ref<ConexaoRd | null>(null)
const confirmandoExclusao = computed({ get: () => !!excluindo.value, set: (v) => { if (!v) excluindo.value = null } })
async function excluir() {
  const c = excluindo.value
  if (!c) return
  try {
    await api.rd.remover(c.id)
    itens.value = itens.value.filter((x) => x.id !== c.id)
    toast.success('Conexão excluída.')
    excluindo.value = null
  } catch (e) { toast.error(msgErro(e)) }
}

// ---------------------------------------------------------------- editor
interface Rascunho {
  id: number | null
  nome: string
  funilId: number | null; etapaId: number | null
  modoResponsavel: 'fixo' | 'rodizio'; responsavelId: number | null; usuariosRodizio: number[]
  etiquetaId: number | null
  duplicados: 'UsarExistente' | 'CriarNovo'
  mapeamento: MapeamentoRd[]
}
const editando = ref<Rascunho | null>(null)
const aberto = computed({ get: () => !!editando.value, set: (v) => { if (!v) editando.value = null } })
const salvando = ref(false)
const erroEditor = ref('')
const etapasDoFunil = computed(() => funisStore.funis.find((f) => f.id === editando.value?.funilId)?.etapas ?? [])
function novo() {
  const funil = funisStore.funis[0]
  editando.value = {
    id: null, nome: 'RD Station', funilId: funil?.id ?? null, etapaId: funil?.etapas[0]?.id ?? null,
    modoResponsavel: 'fixo', responsavelId: usuarios.value[0]?.id ?? null, usuariosRodizio: [],
    etiquetaId: null, duplicados: 'UsarExistente', mapeamento: campos.value.padrao.map((m) => ({ ...m })),
  }
  erroEditor.value = ''
}
function editar(c: ConexaoRd) {
  editando.value = {
    id: c.id, nome: c.nome, funilId: c.funilId, etapaId: c.etapaId,
    modoResponsavel: c.usuariosRodizio.length ? 'rodizio' : 'fixo', responsavelId: c.responsavelId, usuariosRodizio: [...c.usuariosRodizio],
    etiquetaId: c.etiquetaId, duplicados: c.duplicados, mapeamento: c.mapeamento.map((m) => ({ ...m })),
  }
  erroEditor.value = ''
}
function trocarFunil() {
  if (editando.value) editando.value.etapaId = etapasDoFunil.value[0]?.id ?? null
}
function alternarRodizio(id: number, marcado: boolean) {
  const e = editando.value
  if (!e) return
  e.usuariosRodizio = marcado ? [...e.usuariosRodizio.filter((x) => x !== id), id] : e.usuariosRodizio.filter((x) => x !== id)
}
const adicionarLinha = () => editando.value?.mapeamento.push({ origem: '', destino: '' })
const removerLinha = (i: number) => editando.value?.mapeamento.splice(i, 1)
const restaurarPadrao = () => { if (editando.value) editando.value.mapeamento = campos.value.padrao.map((m) => ({ ...m })) }
function validar(e: Rascunho): string {
  if (!e.nome.trim()) return 'Informe o nome da conexão.'
  if (!e.funilId || !e.etapaId) return 'Escolha o funil e a etapa do negócio.'
  if (e.modoResponsavel === 'fixo' && !e.responsavelId) return 'Escolha o responsável.'
  if (e.modoResponsavel === 'rodizio' && !e.usuariosRodizio.length) return 'Escolha os usuários do rodízio.'
  const destinos = e.mapeamento.filter((m) => m.origem.trim() && m.destino).map((m) => m.destino)
  if (new Set(destinos).size !== destinos.length) return 'Cada campo do CRM pode receber só um campo do RD.'
  return ''
}
async function salvar() {
  const e = editando.value
  if (!e) return
  erroEditor.value = validar(e)
  if (erroEditor.value) return
  const dados: EntradaConexaoRd = {
    nome: e.nome.trim(), funilId: e.funilId!, etapaId: e.etapaId!,
    responsavelId: e.modoResponsavel === 'fixo' ? e.responsavelId : null,
    usuariosRodizio: e.modoResponsavel === 'rodizio' ? e.usuariosRodizio : [],
    etiquetaId: e.etiquetaId, duplicados: e.duplicados, mapeamento: limparMapeamento(e.mapeamento),
  }
  salvando.value = true
  try {
    const salvo = e.id ? await api.rd.atualizar(e.id, dados) : await api.rd.criar(dados)
    itens.value = e.id ? itens.value.map((x) => (x.id === salvo.id ? salvo : x)) : [...itens.value, salvo]
    toast.success(e.id ? 'Conexão atualizada.' : 'Conexão criada. Copie a URL e cadastre no RD Station.')
    editando.value = null
  } catch (err) {
    erroEditor.value = msgErro(err)
  } finally { salvando.value = false }
}
</script>
<template>
  <div class="adm-tela">
    <div class="adm-barra">
      <button type="button" class="adm-btn primario" @click="novo"><i class="mdi mdi-plus" aria-hidden="true"></i> Nova conexão</button>
      <span class="adm-total">{{ itens.length }} {{ itens.length === 1 ? 'conexão' : 'conexões' }}</span>
    </div>
    <p class="adm-ajuda-topo">
      No RD Station Marketing, cadastre a URL abaixo como webhook de conversão. Cada lead novo vira cliente, contato e negócio,
      com uma nota da conversão. O mesmo lead e a mesma conversão não entram duas vezes.
    </p>
    <div v-if="carregando" class="adm-vazio" role="status">Carregando...</div>
    <div v-else-if="erro" class="adm-erro" role="alert">{{ erro }}<br /><button type="button" class="adm-btn" @click="carregar">Tentar novamente</button></div>
    <div v-else-if="!itens.length" class="adm-vazio">Nenhuma conexão. Crie a primeira em "Nova conexão".</div>
    <div v-else class="rd-lista">
      <article v-for="c in itens" :key="c.id" class="rd-cartao" :class="{ desligado: !c.habilitado }">
        <header class="rd-topo">
          <div class="rd-titulo">
            <strong>{{ c.nome }}</strong>
            <span class="adm-sub">{{ nomeFunil(c.funilId) }} · {{ c.usuariosRodizio.length ? 'rodízio' : 'responsável fixo' }}</span>
          </div>
          <label class="rd-ativo">
            <UiSwitch :model-value="c.habilitado" :disabled="alterando === c.id" :aria-label="`Conexão ${c.nome} ativa`" @update:model-value="alternar(c, $event)" />
            <span>{{ c.habilitado ? 'Ativa' : 'Desativada' }}</span>
          </label>
        </header>
        <div class="rd-link">
          <code class="adm-token" :aria-label="`URL do webhook de ${c.nome}`">{{ linkDe(c) }}</code>
          <div class="rd-botoes">
            <button type="button" class="adm-btn" @click="copiar(linkDe(c), 'URL copiada.')"><i class="mdi mdi-link-variant" aria-hidden="true"></i> Copiar URL</button>
            <button type="button" class="adm-btn" @click="regenerando = c"><i class="mdi mdi-key-change" aria-hidden="true"></i> Gerar nova URL</button>
          </div>
        </div>
        <p v-if="c.ultimoErro" class="rd-erro" role="status">Último lead recusado{{ c.ultimoErroEm ? ` em ${dataHoraBr(c.ultimoErroEm)}` : '' }}: {{ c.ultimoErro }}</p>
        <footer class="rd-rodape">
          <span class="adm-sub">{{ c.totalRecebidos }} {{ c.totalRecebidos === 1 ? 'lead recebido' : 'leads recebidos' }}<template v-if="c.ultimoRecebimentoEm"> · último em {{ dataHoraBr(c.ultimoRecebimentoEm) }}</template></span>
          <span class="rd-acoes">
            <button type="button" class="adm-icone" :aria-label="`Editar ${c.nome}`" title="Editar" @click="editar(c)"><i class="mdi mdi-pencil-outline" aria-hidden="true"></i></button>
            <button type="button" class="adm-icone perigo" :aria-label="`Excluir ${c.nome}`" title="Excluir" @click="excluindo = c"><i class="mdi mdi-trash-can-outline" aria-hidden="true"></i></button>
          </span>
        </footer>
      </article>
    </div>

    <UiModal v-model="aberto" :titulo="editando?.id ? 'Editar conexão do RD Station' : 'Nova conexão do RD Station'" largura="760px" :fechar-ao-clicar-fora="false">
      <form v-if="editando" class="adm-form" @submit.prevent="salvar">
        <div class="adm-form-grade">
          <div class="adm-campo largo"><label for="rd-nome">Nome <span class="adm-obrig">*</span></label>
            <input id="rd-nome" v-model="editando.nome" class="adm-input" maxlength="150" /></div>
          <div class="adm-campo"><label for="rd-funil">Funil <span class="adm-obrig">*</span></label>
            <select id="rd-funil" v-model="editando.funilId" class="adm-select" @change="trocarFunil">
              <option v-for="f in funisStore.funis" :key="f.id" :value="f.id">{{ f.nome }}</option>
            </select></div>
          <div class="adm-campo"><label for="rd-etapa">Etapa <span class="adm-obrig">*</span></label>
            <select id="rd-etapa" v-model="editando.etapaId" class="adm-select">
              <option v-for="e in etapasDoFunil" :key="e.id" :value="e.id">{{ e.nome }}</option>
            </select></div>
          <div class="adm-campo"><label for="rd-resp-modo">Responsável</label>
            <select id="rd-resp-modo" v-model="editando.modoResponsavel" class="adm-select">
              <option value="fixo">Um usuário fixo</option>
              <option value="rodizio">Rodízio entre usuários</option>
            </select></div>
          <div v-if="editando.modoResponsavel === 'fixo'" class="adm-campo"><label for="rd-resp">Usuário <span class="adm-obrig">*</span></label>
            <select id="rd-resp" v-model="editando.responsavelId" class="adm-select">
              <option v-for="u in usuarios" :key="u.id" :value="u.id">{{ u.nome }}</option>
            </select></div>
          <fieldset v-else class="adm-campo rd-rodizio">
            <legend>Usuários do rodízio <span class="adm-obrig">*</span></legend>
            <label v-for="u in usuarios" :key="u.id" class="rd-check">
              <input type="checkbox" :checked="editando.usuariosRodizio.includes(u.id)" @change="alternarRodizio(u.id, ($event.target as HTMLInputElement).checked)" />
              {{ u.nome }}
            </label>
          </fieldset>
          <div class="adm-campo"><label for="rd-etq">Etiqueta do negócio</label>
            <select id="rd-etq" v-model="editando.etiquetaId" class="adm-select">
              <option :value="null">Nenhuma</option>
              <option v-for="e in etiquetas" :key="e.id" :value="e.id">{{ e.nome }}</option>
            </select></div>
          <div class="adm-campo"><label for="rd-dup">Cliente ou contato que já existe</label>
            <select id="rd-dup" v-model="editando.duplicados" class="adm-select">
              <option value="UsarExistente">Usar o existente (mesmo CNPJ ou e-mail)</option>
              <option value="CriarNovo">Criar um novo</option>
            </select></div>
        </div>
        <h4 class="rd-sec">Campos do lead</h4>
        <p class="adm-ajuda">Escolha de onde vem cada dado. Para campos personalizados do RD, digite <code>custom_fields.nome_do_campo</code>.</p>
        <datalist id="rd-origens"><option v-for="o in campos.origens" :key="o.valor" :value="o.valor">{{ o.rotulo }}</option></datalist>
        <ul class="rd-mapa" aria-label="Mapeamento de campos">
          <li v-for="(m, i) in editando.mapeamento" :key="i" class="rd-linha">
            <input v-model="m.origem" class="adm-input" list="rd-origens" maxlength="100" placeholder="Campo do RD" :aria-label="`Campo do RD da linha ${i + 1}`" />
            <i class="mdi mdi-arrow-right" aria-hidden="true"></i>
            <select v-model="m.destino" class="adm-select" :aria-label="`Campo do CRM da linha ${i + 1}`">
              <option value="">Campo do CRM...</option>
              <option v-for="d in campos.destinos" :key="d.valor" :value="d.valor">{{ d.rotulo }}</option>
            </select>
            <button type="button" class="adm-icone perigo" aria-label="Remover linha" title="Remover" @click="removerLinha(i)"><i class="mdi mdi-close" aria-hidden="true"></i></button>
          </li>
        </ul>
        <div class="rd-mapa-botoes">
          <button type="button" class="adm-btn" @click="adicionarLinha"><i class="mdi mdi-plus" aria-hidden="true"></i> Adicionar campo</button>
          <button type="button" class="adm-btn" @click="restaurarPadrao">Restaurar padrão</button>
        </div>
        <p v-if="erroEditor" class="adm-invalido" role="alert">{{ erroEditor }}</p>
      </form>
      <template #rodape>
        <button type="button" class="adm-btn" @click="editando = null">Cancelar</button>
        <button type="button" class="adm-btn primario" :disabled="salvando" @click="salvar">{{ salvando ? 'Salvando...' : 'Salvar' }}</button>
      </template>
    </UiModal>

    <UiModal v-model="confirmandoNovaUrl" titulo="Gerar nova URL" largura="460px">
      <p class="rd-txt">Gerar uma nova URL para <strong>{{ regenerando?.nome }}</strong>? A URL atual deixa de funcionar na hora, e o RD Station precisa ser atualizado.</p>
      <template #rodape>
        <button type="button" class="adm-btn" @click="regenerando = null">Cancelar</button>
        <button type="button" class="adm-btn perigo" @click="gerarNovaUrl">Gerar nova URL</button>
      </template>
    </UiModal>
    <UiModal v-model="confirmandoExclusao" titulo="Excluir conexão" largura="440px">
      <p class="rd-txt">Excluir <strong>{{ excluindo?.nome }}</strong>? Os leads já criados continuam no sistema; a URL deixa de funcionar.</p>
      <template #rodape>
        <button type="button" class="adm-btn" @click="excluindo = null">Cancelar</button>
        <button type="button" class="adm-btn perigo" @click="excluir">Excluir</button>
      </template>
    </UiModal>
  </div>
</template>
<style scoped>
.rd-lista { display: flex; flex-direction: column; gap: 12px; }
.rd-cartao { border: 1px solid var(--border); border-radius: 10px; padding: 14px; background: var(--bg-surface); display: flex; flex-direction: column; gap: 10px; }
.rd-cartao.desligado { opacity: 0.7; }
.rd-topo, .rd-rodape { display: flex; align-items: center; justify-content: space-between; gap: 12px; }
.rd-titulo { display: flex; flex-direction: column; gap: 2px; }
.rd-ativo { display: flex; align-items: center; gap: 8px; font-size: 13px; color: var(--text-secondary); }
.rd-link { display: flex; flex-direction: column; gap: 8px; }
.rd-botoes, .rd-acoes { display: flex; gap: 8px; align-items: center; flex-wrap: wrap; }
.rd-erro { margin: 0; font-size: 12px; color: #ef4444; }
.rd-sec { margin: 16px 0 4px; font-size: 14px; color: var(--text-primary); }
.rd-mapa { list-style: none; margin: 8px 0; padding: 0; display: flex; flex-direction: column; gap: 6px; }
.rd-linha { display: grid; grid-template-columns: 1fr auto 1fr auto; gap: 8px; align-items: center; }
.rd-mapa-botoes { display: flex; gap: 8px; }
.rd-rodizio { display: flex; flex-direction: column; gap: 4px; border: 1px solid var(--border); border-radius: 8px; padding: 8px; }
.rd-check { display: flex; align-items: center; gap: 6px; font-size: 13px; }
.rd-txt { font-size: 14px; color: var(--text-secondary); line-height: 1.5; }
code { background: var(--bg-secondary); padding: 1px 5px; border-radius: 4px; font-size: 12px; }
</style>
