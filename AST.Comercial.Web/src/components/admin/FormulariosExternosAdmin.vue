<script setup lang="ts">
// Formulários externos: página pública (sem login) que cria cliente, contato e negócio.
import { computed, onMounted, ref } from 'vue'
import { RouterLink } from 'vue-router'
import UiModal from '@/components/ui/UiModal.vue'
import UiSwitch from '@/components/ui/UiSwitch.vue'
import { useToast } from '@/composables/useToast'
import { useFunisStore } from '@/stores/funis'
import { odataTodos } from '@/services/api'
import { dataHoraBr, ehIntegracao, msgErro } from './comum/adminApi'
import {
  codigoIframe, formulariosExternosApi as api, linkPublico, mover, ROTULO_ENTIDADE,
  type CampoDisponivel, type EntradaFormularioExterno, type EnvioFormularioExterno, type FormularioExterno,
} from './formulariosExternos/formularioExterno'
import './comum/admin-comum.css'

const toast = useToast()
const funisStore = useFunisStore()

const itens = ref<FormularioExterno[]>([])
const urlBase = ref<string | null>(null)
const carregando = ref(false)
const erro = ref('')
const disponiveis = ref<CampoDisponivel[]>([])
const usuarios = ref<{ id: number; nome: string }[]>([])
const etiquetas = ref<{ id: number; nome: string }[]>([])

async function carregar() {
  carregando.value = true
  erro.value = ''
  try {
    const r = await api.listar()
    itens.value = r.itens
    urlBase.value = r.urlBase
  } catch (e) {
    erro.value = msgErro(e, 'Não foi possível carregar os formulários.')
  } finally { carregando.value = false }
}

async function carregarApoio() {
  // Dados de apoio do editor: se algum falhar, o editor mostra o que houver.
  const [d, u, e] = await Promise.allSettled([
    api.camposDisponiveis(),
    odataTodos<{ Id: number; Nome: string; Tipo?: unknown }>('Usuarios?$select=Id,Nome,Tipo&$orderby=Nome asc'),
    odataTodos<{ Id: number; Nome: string }>('Etiquetas?$select=Id,Nome&$orderby=Nome asc'),
    funisStore.carregar(),
  ])
  if (d.status === 'fulfilled') disponiveis.value = d.value
  if (u.status === 'fulfilled') usuarios.value = u.value.filter((x) => !ehIntegracao(x.Tipo)).map((x) => ({ id: x.Id, nome: x.Nome }))
  if (e.status === 'fulfilled') etiquetas.value = e.value.map((x) => ({ id: x.Id, nome: x.Nome }))
}

onMounted(() => { void carregar(); void carregarApoio() })

// ---------------------------------------------------------------- link e iframe
const linkDe = (f: FormularioExterno) => linkPublico(f.token, urlBase.value)

async function copiar(texto: string, mensagem: string) {
  try {
    await navigator.clipboard.writeText(texto)
    toast.success(mensagem)
  } catch {
    toast.error('Não foi possível copiar. Selecione o texto e copie manualmente.')
  }
}

// ---------------------------------------------------------------- ativar / excluir
const alterando = ref<number | null>(null)
async function alternar(f: FormularioExterno, ligado: boolean) {
  alterando.value = f.id
  try {
    const novo = await api.definirHabilitado(f.id, ligado)
    itens.value = itens.value.map((x) => (x.id === f.id ? novo : x))
    toast.success(ligado ? 'Formulário ativado.' : 'Formulário desativado. O link não abre mais.')
  } catch (e) { toast.error(msgErro(e)) } finally { alterando.value = null }
}

const excluindo = ref<FormularioExterno | null>(null)
const confirmandoExclusao = computed({ get: () => !!excluindo.value, set: (v) => { if (!v) excluindo.value = null } })
async function excluir() {
  const f = excluindo.value
  if (!f) return
  try {
    await api.remover(f.id)
    itens.value = itens.value.filter((x) => x.id !== f.id)
    toast.success('Formulário excluído.')
    excluindo.value = null
  } catch (e) { toast.error(msgErro(e)) }
}

// ---------------------------------------------------------------- editor
interface CampoEditavel { chave: string; rotulo: string; obrigatorio: boolean; fixo: boolean; obrigatorioNoSistema: boolean }
interface Rascunho {
  id: number | null
  nome: string; titulo: string; introducao: string; mensagemAgradecimento: string; urlRedirecionamento: string
  funilId: number | null; etapaId: number | null
  modoResponsavel: 'fixo' | 'rodizio'; responsavelId: number | null; usuariosRodizio: number[]
  etiquetaId: number | null
  duplicados: 'UsarExistente' | 'CriarNovo'
  campos: CampoEditavel[]
}

const editando = ref<Rascunho | null>(null)
const aberto = computed({ get: () => !!editando.value, set: (v) => { if (!v) editando.value = null } })
const salvando = ref(false)
const erroEditor = ref('')
const novoCampo = ref('')

const infoCampo = (chave: string) => disponiveis.value.find((d) => d.chave === chave)

function novo() {
  const funil = funisStore.funis[0]
  editando.value = {
    id: null, nome: '', titulo: '', introducao: '', mensagemAgradecimento: 'Recebemos suas informações. Obrigado!', urlRedirecionamento: '',
    funilId: funil?.id ?? null, etapaId: funil?.etapas[0]?.id ?? null,
    modoResponsavel: 'fixo', responsavelId: usuarios.value[0]?.id ?? null, usuariosRodizio: [],
    etiquetaId: null, duplicados: 'UsarExistente',
    campos: ['Cliente.Nome', 'Cliente.Email', 'Cliente.Telefone']
      .map((c) => infoCampo(c)).filter((c): c is CampoDisponivel => !!c)
      .map((c) => ({ chave: c.chave, rotulo: c.nome, obrigatorio: c.fixo, fixo: c.fixo, obrigatorioNoSistema: c.obrigatorioNoSistema })),
  }
  erroEditor.value = ''
  novoCampo.value = ''
}

function editar(f: FormularioExterno) {
  editando.value = {
    id: f.id, nome: f.nome, titulo: f.titulo, introducao: f.introducao ?? '', mensagemAgradecimento: f.mensagemAgradecimento ?? '',
    urlRedirecionamento: f.urlRedirecionamento ?? '', funilId: f.funilId, etapaId: f.etapaId,
    modoResponsavel: f.usuariosRodizio.length ? 'rodizio' : 'fixo', responsavelId: f.responsavelId, usuariosRodizio: [...f.usuariosRodizio],
    etiquetaId: f.etiquetaId, duplicados: f.duplicados,
    campos: f.campos.map((c) => ({
      chave: c.chave, rotulo: c.rotulo, obrigatorio: c.obrigatorio, fixo: c.chave === 'Cliente.Nome', obrigatorioNoSistema: c.obrigatorioNoSistema,
    })),
  }
  erroEditor.value = ''
  novoCampo.value = ''
}

const etapasDoFunil = computed(() => funisStore.funis.find((f) => f.id === editando.value?.funilId)?.etapas ?? [])
function trocarFunil() {
  if (editando.value) editando.value.etapaId = etapasDoFunil.value[0]?.id ?? null
}

/** Campos que ainda não estão no formulário, agrupados por cadastro. */
const grupos = computed(() => {
  const usados = new Set(editando.value?.campos.map((c) => c.chave))
  return ['Cliente', 'PessoaContato', 'Negocio'].map((entidade) => ({
    entidade,
    rotulo: ROTULO_ENTIDADE[entidade]!,
    campos: disponiveis.value.filter((d) => d.entidade === entidade && !usados.has(d.chave)),
  })).filter((g) => g.campos.length)
}) 

function adicionarCampo() {
  const e = editando.value
  const d = infoCampo(novoCampo.value)
  if (!e || !d) return
  e.campos.push({ chave: d.chave, rotulo: d.nome, obrigatorio: d.obrigatorioNoSistema, fixo: d.fixo, obrigatorioNoSistema: d.obrigatorioNoSistema })
  novoCampo.value = ''
}
function moverCampo(i: number, delta: number) {
  if (editando.value) editando.value.campos = mover(editando.value.campos, i, i + delta)
}
function removerCampo(i: number) {
  editando.value?.campos.splice(i, 1)
}

function alternarRodizio(id: number, marcado: boolean) {
  const e = editando.value
  if (!e) return
  e.usuariosRodizio = marcado ? [...e.usuariosRodizio.filter((x) => x !== id), id] : e.usuariosRodizio.filter((x) => x !== id)
}

function validar(e: Rascunho): string {
  if (!e.nome.trim()) return 'Informe o nome do formulário.'
  if (!e.funilId || !e.etapaId) return 'Escolha o funil e a etapa do negócio.'
  if (e.modoResponsavel === 'fixo' && !e.responsavelId) return 'Escolha o responsável.'
  if (e.modoResponsavel === 'rodizio' && !e.usuariosRodizio.length) return 'Escolha os usuários do rodízio.'
  if (!e.campos.some((c) => c.chave === 'Cliente.Nome')) return 'O nome do cliente é obrigatório no formulário.'
  if (e.campos.some((c) => c.chave.startsWith('PessoaContato.')) && !e.campos.some((c) => c.chave === 'PessoaContato.Nome'))
    return 'Para pedir dados do contato, inclua o nome do contato.'
  if (e.urlRedirecionamento.trim() && !/^https?:\/\//i.test(e.urlRedirecionamento.trim())) return 'O endereço de redirecionamento precisa começar com http:// ou https://.'
  return ''
}

async function salvar() {
  const e = editando.value
  if (!e) return
  erroEditor.value = validar(e)
  if (erroEditor.value) return
  const texto = (s: string) => s.trim() || null
  const dados: EntradaFormularioExterno = {
    nome: e.nome.trim(), titulo: e.titulo.trim() || e.nome.trim(), introducao: texto(e.introducao),
    mensagemAgradecimento: texto(e.mensagemAgradecimento), urlRedirecionamento: texto(e.urlRedirecionamento),
    funilId: e.funilId!, etapaId: e.etapaId!,
    responsavelId: e.modoResponsavel === 'fixo' ? e.responsavelId : null,
    usuariosRodizio: e.modoResponsavel === 'rodizio' ? e.usuariosRodizio : [],
    etiquetaId: e.etiquetaId, duplicados: e.duplicados,
    campos: e.campos.map((c) => ({ chave: c.chave, rotulo: c.rotulo.trim(), obrigatorio: c.obrigatorio || c.fixo || c.obrigatorioNoSistema })),
  }
  salvando.value = true
  try {
    const salvo = e.id ? await api.atualizar(e.id, dados) : await api.criar(dados)
    itens.value = e.id ? itens.value.map((x) => (x.id === salvo.id ? salvo : x)) : [...itens.value, salvo]
    toast.success(e.id ? 'Formulário atualizado.' : 'Formulário criado. Copie o link para divulgar.')
    editando.value = null
  } catch (err) {
    erroEditor.value = msgErro(err)
  } finally { salvando.value = false }
}

// ---------------------------------------------------------------- envios
const verEnvios = ref<FormularioExterno | null>(null)
const enviosAberto = computed({ get: () => !!verEnvios.value, set: (v) => { if (!v) verEnvios.value = null } })
const envios = ref<EnvioFormularioExterno[]>([])
const carregandoEnvios = ref(false)
const erroEnvios = ref('')
async function abrirEnvios(f: FormularioExterno) {
  verEnvios.value = f
  envios.value = []
  erroEnvios.value = ''
  carregandoEnvios.value = true
  try { envios.value = await api.envios(f.id) } catch (e) { erroEnvios.value = msgErro(e) } finally { carregandoEnvios.value = false }
}

const nomeFunil = (id: number) => funisStore.funis.find((f) => f.id === id)?.nome ?? ''
</script>

<template>
  <div class="adm-tela">
    <div class="adm-barra">
      <button type="button" class="adm-btn primario" @click="novo"><i class="mdi mdi-plus" aria-hidden="true"></i> Novo formulário</button>
      <span class="adm-total">{{ itens.length }} {{ itens.length === 1 ? 'formulário' : 'formulários' }}</span>
    </div>
    <p class="adm-ajuda-topo">Páginas públicas, sem login, que criam cliente, contato e negócio no funil escolhido. Divulgue o link ou incorpore no seu site.</p>

    <div v-if="carregando" class="adm-vazio" role="status">Carregando...</div>
    <div v-else-if="erro" class="adm-erro" role="alert">{{ erro }}<br /><button type="button" class="adm-btn" @click="carregar">Tentar novamente</button></div>
    <div v-else-if="!itens.length" class="adm-vazio">Nenhum formulário externo. Crie o primeiro em "Novo formulário".</div>

    <div v-else class="fx-lista">
      <article v-for="f in itens" :key="f.id" class="fx-cartao" :class="{ desligado: !f.habilitado }">
        <header class="fx-topo">
          <div class="fx-titulo">
            <strong>{{ f.nome }}</strong>
            <span class="adm-sub">{{ f.campos.length }} campos · {{ nomeFunil(f.funilId) }}</span>
          </div>
          <label class="fx-ativo">
            <UiSwitch :model-value="f.habilitado" :disabled="alterando === f.id" :aria-label="`Formulário ${f.nome} ativo`" @update:model-value="alternar(f, $event)" />
            <span>{{ f.habilitado ? 'Ativo' : 'Desativado' }}</span>
          </label>
        </header>
        <div class="fx-link">
          <code class="adm-token" :aria-label="`Link público de ${f.nome}`">{{ linkDe(f) }}</code>
          <div class="fx-botoes">
            <button type="button" class="adm-btn" @click="copiar(linkDe(f), 'Link copiado.')"><i class="mdi mdi-link-variant" aria-hidden="true"></i> Copiar link</button>
            <button type="button" class="adm-btn" @click="copiar(codigoIframe(linkDe(f), f.titulo), 'Código para incorporar copiado.')"><i class="mdi mdi-code-tags" aria-hidden="true"></i> Copiar iframe</button>
            <a class="adm-btn" :href="linkDe(f)" target="_blank" rel="noopener"><i class="mdi mdi-open-in-new" aria-hidden="true"></i> Abrir</a>
          </div>
        </div>
        <footer class="fx-rodape">
          <span class="adm-sub">{{ f.totalEnvios }} {{ f.totalEnvios === 1 ? 'envio' : 'envios' }}<template v-if="f.ultimoEnvioEm"> · último em {{ dataHoraBr(f.ultimoEnvioEm) }}</template></span>
          <span class="fx-acoes">
            <button type="button" class="adm-btn" @click="abrirEnvios(f)"><i class="mdi mdi-format-list-bulleted" aria-hidden="true"></i> Envios</button>
            <button type="button" class="adm-icone" :aria-label="`Editar ${f.nome}`" title="Editar" @click="editar(f)"><i class="mdi mdi-pencil-outline" aria-hidden="true"></i></button>
            <button type="button" class="adm-icone perigo" :aria-label="`Excluir ${f.nome}`" title="Excluir" @click="excluindo = f"><i class="mdi mdi-trash-can-outline" aria-hidden="true"></i></button>
          </span>
        </footer>
      </article>
    </div>

    <!-- Editor -->
    <UiModal v-model="aberto" :titulo="editando?.id ? 'Editar formulário externo' : 'Novo formulário externo'" largura="760px" :fechar-ao-clicar-fora="false">
      <form v-if="editando" class="adm-form" @submit.prevent="salvar">
        <div class="adm-form-grade">
          <div class="adm-campo"><label for="fx-nome">Nome (uso interno) <span class="adm-obrig">*</span></label>
            <input id="fx-nome" v-model="editando.nome" class="adm-input" maxlength="150" /></div>
          <div class="adm-campo"><label for="fx-titulo">Título da página</label>
            <input id="fx-titulo" v-model="editando.titulo" class="adm-input" maxlength="200" placeholder="Igual ao nome, se vazio" /></div>
          <div class="adm-campo largo"><label for="fx-intro">Texto de introdução</label>
            <textarea id="fx-intro" v-model="editando.introducao" class="adm-textarea" maxlength="2000"></textarea></div>
        </div>

        <h4 class="fx-sec">Campos</h4>
        <ul class="fx-campos" aria-label="Campos do formulário">
          <li v-for="(c, i) in editando.campos" :key="c.chave" class="fx-campo">
            <span class="fx-campo-tipo" :title="infoCampo(c.chave)?.personalizado ? 'Campo personalizado' : 'Campo do sistema'">
              {{ ROTULO_ENTIDADE[infoCampo(c.chave)?.entidade ?? ''] ?? '' }}
            </span>
            <input v-model="c.rotulo" class="adm-input" maxlength="150" :aria-label="`Rótulo do campo ${infoCampo(c.chave)?.nome ?? c.chave}`" />
            <label class="fx-obrig">
              <input v-model="c.obrigatorio" type="checkbox" :disabled="c.fixo || c.obrigatorioNoSistema" />
              Obrigatório
            </label>
            <button type="button" class="adm-icone" :disabled="i === 0" aria-label="Subir" title="Subir" @click="moverCampo(i, -1)"><i class="mdi mdi-arrow-up" aria-hidden="true"></i></button>
            <button type="button" class="adm-icone" :disabled="i === editando.campos.length - 1" aria-label="Descer" title="Descer" @click="moverCampo(i, 1)"><i class="mdi mdi-arrow-down" aria-hidden="true"></i></button>
            <button type="button" class="adm-icone perigo" :disabled="c.fixo" aria-label="Remover campo" title="Remover" @click="removerCampo(i)"><i class="mdi mdi-close" aria-hidden="true"></i></button>
          </li>
        </ul>
        <div class="fx-add">
          <select v-model="novoCampo" class="adm-select" aria-label="Campo para adicionar">
            <option value="">Adicionar campo...</option>
            <optgroup v-for="g in grupos" :key="g.entidade" :label="g.rotulo">
              <option v-for="d in g.campos" :key="d.chave" :value="d.chave">{{ d.nome }}{{ d.personalizado ? ' (personalizado)' : '' }}</option>
            </optgroup>
          </select>
          <button type="button" class="adm-btn" :disabled="!novoCampo" @click="adicionarCampo">Adicionar</button>
        </div>
        <p class="adm-ajuda">O nome do cliente é sempre pedido. Para pedir dados do contato, inclua o nome do contato.</p>

        <h4 class="fx-sec">Destino do negócio</h4>
        <div class="adm-form-grade">
          <div class="adm-campo"><label for="fx-funil">Funil <span class="adm-obrig">*</span></label>
            <select id="fx-funil" v-model="editando.funilId" class="adm-select" @change="trocarFunil">
              <option v-for="f in funisStore.funis" :key="f.id" :value="f.id">{{ f.nome }}</option>
            </select></div>
          <div class="adm-campo"><label for="fx-etapa">Etapa <span class="adm-obrig">*</span></label>
            <select id="fx-etapa" v-model="editando.etapaId" class="adm-select">
              <option v-for="e in etapasDoFunil" :key="e.id" :value="e.id">{{ e.nome }}</option>
            </select></div>
          <div class="adm-campo"><label for="fx-resp-modo">Responsável</label>
            <select id="fx-resp-modo" v-model="editando.modoResponsavel" class="adm-select">
              <option value="fixo">Um usuário fixo</option>
              <option value="rodizio">Rodízio entre usuários</option>
            </select></div>
          <div v-if="editando.modoResponsavel === 'fixo'" class="adm-campo"><label for="fx-resp">Usuário <span class="adm-obrig">*</span></label>
            <select id="fx-resp" v-model="editando.responsavelId" class="adm-select">
              <option v-for="u in usuarios" :key="u.id" :value="u.id">{{ u.nome }}</option>
            </select></div>
          <fieldset v-else class="adm-campo fx-rodizio">
            <legend>Usuários do rodízio <span class="adm-obrig">*</span></legend>
            <label v-for="u in usuarios" :key="u.id" class="fx-check">
              <input type="checkbox" :checked="editando.usuariosRodizio.includes(u.id)" @change="alternarRodizio(u.id, ($event.target as HTMLInputElement).checked)" />
              {{ u.nome }}
            </label>
          </fieldset>
          <div class="adm-campo"><label for="fx-etq">Etiqueta do negócio</label>
            <select id="fx-etq" v-model="editando.etiquetaId" class="adm-select">
              <option :value="null">Nenhuma</option>
              <option v-for="e in etiquetas" :key="e.id" :value="e.id">{{ e.nome }}</option>
            </select></div>
          <div class="adm-campo"><label for="fx-dup">Se o cliente ou contato já existir</label>
            <select id="fx-dup" v-model="editando.duplicados" class="adm-select">
              <option value="UsarExistente">Usar o existente (CNPJ ou e-mail)</option>
              <option value="CriarNovo">Criar novo mesmo assim</option>
            </select></div>
        </div>

        <h4 class="fx-sec">Depois do envio</h4>
        <div class="adm-form-grade">
          <div class="adm-campo largo"><label for="fx-msg">Mensagem de agradecimento</label>
            <textarea id="fx-msg" v-model="editando.mensagemAgradecimento" class="adm-textarea" maxlength="2000"></textarea></div>
          <div class="adm-campo largo"><label for="fx-url">Redirecionar para (opcional)</label>
            <input id="fx-url" v-model="editando.urlRedirecionamento" class="adm-input" maxlength="500" placeholder="https://www.seusite.com.br/obrigado" />
            <span class="adm-ajuda">Com um endereço aqui, o visitante vai para ele em vez de ver a mensagem.</span></div>
        </div>

        <p v-if="erroEditor" class="adm-invalido" role="alert">{{ erroEditor }}</p>
      </form>
      <template #rodape>
        <button type="button" class="adm-btn" @click="aberto = false">Cancelar</button>
        <button type="button" class="adm-btn primario" :disabled="salvando" @click="salvar">{{ salvando ? 'Salvando...' : 'Salvar' }}</button>
      </template>
    </UiModal>

    <!-- Excluir -->
    <UiModal v-model="confirmandoExclusao" titulo="Excluir formulário" largura="440px">
      <p>Excluir o formulário <strong>{{ excluindo?.nome }}</strong>? O link público deixa de funcionar. Clientes e negócios já criados continuam no sistema.</p>
      <template #rodape>
        <button type="button" class="adm-btn" @click="excluindo = null">Cancelar</button>
        <button type="button" class="adm-btn perigo" @click="excluir">Excluir</button>
      </template>
    </UiModal>

    <!-- Envios -->
    <UiModal v-model="enviosAberto" :titulo="`Envios recentes: ${verEnvios?.nome ?? ''}`" largura="760px">
      <p v-if="carregandoEnvios" class="adm-vazio" role="status">Carregando...</p>
      <p v-else-if="erroEnvios" class="adm-erro" role="alert">{{ erroEnvios }}</p>
      <p v-else-if="!envios.length" class="adm-vazio">Nenhum envio ainda.</p>
      <div v-else class="adm-tabela-wrap">
        <table class="adm-tabela">
          <thead><tr><th>Data</th><th>Cliente</th><th>Negócio</th></tr></thead>
          <tbody>
            <tr v-for="e in envios" :key="e.id">
              <td>{{ dataHoraBr(e.em) }}</td>
              <td>
                <RouterLink :to="{ name: 'cliente-detalhe', params: { id: e.clienteId } }" @click="enviosAberto = false">{{ e.clienteNome }}</RouterLink>
                <span class="adm-sub"> {{ e.clienteNovo ? '(novo)' : '(já existia)' }}</span>
              </td>
              <td><RouterLink :to="{ name: 'negocio-detalhe', params: { id: e.negocioId } }" @click="enviosAberto = false">{{ e.negocioTitulo }}</RouterLink></td>
            </tr>
          </tbody>
        </table>
      </div>
    </UiModal>
  </div>
</template>

<style scoped>
.adm-ajuda-topo { margin: -4px 0 0; font-size: 13px; color: var(--text-secondary); }
.fx-lista { display: flex; flex-direction: column; gap: 12px; overflow-y: auto; min-height: 0; }
.fx-cartao { border: 1px solid var(--border); border-radius: 10px; background: var(--bg-surface); padding: 14px 16px; display: flex; flex-direction: column; gap: 10px; }
.fx-cartao.desligado { opacity: .75; }
.fx-topo { display: flex; align-items: center; justify-content: space-between; gap: 12px; flex-wrap: wrap; }
.fx-titulo { display: flex; flex-direction: column; gap: 2px; min-width: 0; }
.fx-titulo strong { color: var(--text-primary); overflow-wrap: anywhere; }
.fx-ativo { display: inline-flex; align-items: center; gap: 8px; font-size: 13px; color: var(--text-secondary); }
.fx-link { display: flex; flex-direction: column; gap: 8px; }
.fx-botoes, .fx-acoes { display: flex; gap: 8px; flex-wrap: wrap; align-items: center; }
.fx-botoes .adm-btn { text-decoration: none; }
.fx-rodape { display: flex; align-items: center; justify-content: space-between; gap: 12px; flex-wrap: wrap; }
.fx-sec { margin: 6px 0 -4px; font-size: 13px; font-weight: 600; color: var(--text-primary); }
.fx-campos { list-style: none; margin: 0; padding: 0; display: flex; flex-direction: column; gap: 6px; }
.fx-campo { display: grid; grid-template-columns: 70px 1fr auto auto auto auto; gap: 8px; align-items: center; }
.fx-campo-tipo { font-size: 11px; color: var(--text-muted); text-transform: uppercase; letter-spacing: .4px; }
.fx-obrig, .fx-check { display: inline-flex; align-items: center; gap: 6px; font-size: 12px; color: var(--text-secondary); white-space: nowrap; }
.fx-add { display: flex; gap: 8px; }
.fx-rodizio { border: 1px solid var(--border); border-radius: 8px; padding: 8px 10px; margin: 0; max-height: 140px; overflow-y: auto; }
.fx-rodizio legend { font-size: 11px; font-weight: 600; color: var(--text-muted); text-transform: uppercase; padding: 0 4px; }
@media (max-width: 640px) { .fx-campo { grid-template-columns: 1fr auto auto auto auto; } .fx-campo-tipo { grid-column: 1 / -1; } }
</style>
