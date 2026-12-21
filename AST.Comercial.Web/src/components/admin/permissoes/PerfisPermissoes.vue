<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import UiModal from '@/components/ui/UiModal.vue'
import UiBadge from '@/components/ui/UiBadge.vue'
import { useToast } from '@/composables/useToast'
import { usePermissoes } from '@/composables/usePermissoes'
import '../comum/admin-comum.css'
import {
  ESCOPOS, amplitude, carregarCatalogo, carregarMatriz, salvarMatriz, listarPerfis, criarPerfil, atualizarPerfil, excluirPerfil, salvarGerais,
  carregarModulosEmpresa, salvarModulosDoPerfil,
  type EntidadeCatalogo, type LinhaPermissao, type EscopoChave, type PerfilAcesso, type PermissoesGerais, type ModuloEmpresa,
} from './permissoesApi'

type CampoAcao = 'podeVer' | 'podeCriar' | 'podeEditar' | 'podeExcluir' | 'podeGanharPerder' | 'podeReabrir' | 'podeRemanejar' | 'podeMesclar'
type CampoEscopo = 'escopo' | 'escopoEditar' | 'escopoExcluir'

const toast = useToast()
const permissoesProprias = usePermissoes()

const carregando = ref(true)
const erro = ref('')
const salvando = ref(false)
const catalogo = ref<EntidadeCatalogo[]>([])
const perfis = ref<PerfilAcesso[]>([])
const perfilAtivoId = ref<number | null>(null)
const carregandoMatriz = ref(false)
// Linhas por "perfilId|entidade". As matrizes são carregadas sob demanda ao abrir cada perfil.
const original = ref<Record<string, LinhaPermissao>>({})
const atual = ref<Record<string, LinhaPermissao>>({})
const carregados = new Set<number>()

const chaveLinha = (perfilId: number, entidade: string) => `${perfilId}|${entidade}`

const perfilAtivo = computed(() => perfis.value.find((p) => p.id === perfilAtivoId.value) ?? null)
const somenteLeitura = computed(() => perfilAtivo.value?.administrador === true)

const grupos = computed(() => {
  const rotulos: Record<string, string> = { Comercial: 'Comercial', Administracao: 'Administração' }
  return ['Comercial', 'Administracao']
    .map((g) => ({ chave: g, rotulo: rotulos[g] ?? g, entidades: catalogo.value.filter((e) => e.grupo === g) }))
    .filter((g) => g.entidades.length > 0)
})

function igual(a: LinhaPermissao | undefined, b: LinhaPermissao | undefined): boolean {
  if (!a || !b) return a === b
  return a.podeVer === b.podeVer && a.podeCriar === b.podeCriar && a.podeEditar === b.podeEditar
    && a.podeExcluir === b.podeExcluir && a.escopo === b.escopo && a.escopoEditar === b.escopoEditar
    && a.escopoExcluir === b.escopoExcluir && a.podeGanharPerder === b.podeGanharPerder && a.podeReabrir === b.podeReabrir && a.podeRemanejar === b.podeRemanejar
    && a.podeMesclar === b.podeMesclar
}

function mudou(entidade: string): boolean {
  if (perfilAtivoId.value === null) return false
  const k = chaveLinha(perfilAtivoId.value, entidade)
  return !igual(original.value[k], atual.value[k])
}

function contarAlteracoes(perfilId?: number): number {
  return Object.keys(atual.value)
    .filter((k) => (perfilId === undefined || k.startsWith(`${perfilId}|`)) && !igual(original.value[k], atual.value[k])).length
}

const totalAlteracoes = computed(() => contarAlteracoes())

function linha(entidade: string): LinhaPermissao | undefined {
  if (perfilAtivoId.value === null) return undefined
  return atual.value[chaveLinha(perfilAtivoId.value, entidade)]
}

function alternar(entidade: string, campo: CampoAcao, valor: boolean) {
  if (somenteLeitura.value) return
  const l = linha(entidade)
  if (!l) return
  l[campo] = valor
  // Ver é pré-requisito das demais ações: tirar Ver zera o resto; marcar qualquer ação liga Ver.
  if (campo === 'podeVer' && !valor) {
    l.podeCriar = false
    l.podeEditar = false
    l.podeExcluir = false
    l.podeGanharPerder = false
    l.podeReabrir = false
    l.podeRemanejar = false
    l.podeMesclar = false
  } else if (campo !== 'podeVer' && valor) {
    l.podeVer = true
    // Mesclar exige poder editar os dois registros.
    if (campo === 'podeMesclar') l.podeEditar = true
  }
  if (campo === 'podeEditar' && !valor) l.podeMesclar = false
}

function definirEscopo(entidade: string, campo: CampoEscopo, escopo: EscopoChave) {
  if (somenteLeitura.value) return
  const l = linha(entidade)
  if (!l) return
  l[campo] = escopo
  // Editar/excluir não podem ir além do que o perfil enxerga.
  if (campo === 'escopo') {
    if (amplitude(l.escopoEditar) > amplitude(escopo)) l.escopoEditar = escopo
    if (amplitude(l.escopoExcluir) > amplitude(escopo)) l.escopoExcluir = escopo
  }
}

function aplicarDoServidor(linhas: LinhaPermissao[]) {
  for (const l of linhas) {
    const k = chaveLinha(l.perfilId, l.entidade)
    original.value[k] = { ...l }
    atual.value[k] = { ...l }
    carregados.add(l.perfilId)
  }
}

async function abrirPerfil(id: number) {
  perfilAtivoId.value = id
  if (carregados.has(id)) return
  carregandoMatriz.value = true
  try {
    aplicarDoServidor(await carregarMatriz(id))
  } catch (e) {
    toast.error(e instanceof Error ? e.message : 'Não foi possível carregar a matriz do perfil.')
  } finally {
    carregandoMatriz.value = false
  }
}

async function carregar() {
  carregando.value = true
  erro.value = ''
  try {
    const [cat, lista, modulos] = await Promise.all([carregarCatalogo(), listarPerfis(), carregarModulosEmpresa().catch(() => null)])
    catalogo.value = cat
    modulosEmpresa.value = modulos?.modulos ?? []
    perfis.value = lista
    const inicial = lista.find((p) => p.id === perfilAtivoId.value) ?? lista.find((p) => !p.administrador) ?? lista[0]
    if (inicial) await abrirPerfil(inicial.id)
  } catch (e) {
    erro.value = e instanceof Error ? e.message : 'Não foi possível carregar as permissões.'
  } finally {
    carregando.value = false
  }
}

async function recarregarPerfis() {
  try { perfis.value = await listarPerfis() } catch { /* a lista atual continua válida */ }
}

function desfazer() {
  for (const k of Object.keys(atual.value)) atual.value[k] = { ...(original.value[k] as LinhaPermissao) }
}

async function salvar() {
  const alteradas = Object.keys(atual.value)
    .filter((k) => !igual(original.value[k], atual.value[k]))
    .map((k) => atual.value[k] as LinhaPermissao)
  if (alteradas.length === 0) return
  salvando.value = true
  try {
    aplicarDoServidor(await salvarMatriz(alteradas))
    toast.success(`Permissões salvas (${alteradas.length} ${alteradas.length === 1 ? 'alteração' : 'alterações'}).`)
    void permissoesProprias.carregar(true)
  } catch (e) {
    toast.error(e instanceof Error ? e.message : 'Não foi possível salvar as permissões.')
  } finally {
    salvando.value = false
  }
}

// ---- criar / duplicar / renomear
const modalPerfil = ref(false)
const modoPerfil = ref<'novo' | 'copiar' | 'renomear'>('novo')
const formPerfil = ref({ nome: '', descricao: '' })
const erroPerfil = ref('')
const salvandoPerfil = ref(false)

function abrirNovoPerfil() {
  modoPerfil.value = 'novo'
  formPerfil.value = { nome: '', descricao: '' }
  erroPerfil.value = ''
  modalPerfil.value = true
}
function abrirCopia() {
  if (!perfilAtivo.value) return
  modoPerfil.value = 'copiar'
  formPerfil.value = { nome: `${perfilAtivo.value.nome} (cópia)`.slice(0, 80), descricao: perfilAtivo.value.descricao ?? '' }
  erroPerfil.value = ''
  modalPerfil.value = true
}
function abrirRenomear() {
  if (!perfilAtivo.value) return
  modoPerfil.value = 'renomear'
  formPerfil.value = { nome: perfilAtivo.value.nome, descricao: perfilAtivo.value.descricao ?? '' }
  erroPerfil.value = ''
  modalPerfil.value = true
}

const tituloModalPerfil = computed(() =>
  modoPerfil.value === 'novo' ? 'Novo perfil' : modoPerfil.value === 'copiar' ? `Duplicar "${perfilAtivo.value?.nome ?? ''}"` : 'Editar perfil')

async function salvarPerfil() {
  const nome = formPerfil.value.nome.trim()
  const descricao = formPerfil.value.descricao.trim() || null
  if (!nome) { erroPerfil.value = 'Informe o nome do perfil.'; return }
  if (salvandoPerfil.value) return
  salvandoPerfil.value = true
  try {
    if (modoPerfil.value === 'renomear' && perfilAtivo.value) {
      await atualizarPerfil(perfilAtivo.value.id, nome, descricao)
      toast.success('Perfil atualizado.')
      await recarregarPerfis()
    } else {
      const copiarDe = modoPerfil.value === 'copiar' ? perfilAtivo.value?.id ?? null : null
      const novo = await criarPerfil(nome, descricao, copiarDe)
      toast.success(copiarDe ? 'Perfil duplicado.' : 'Perfil criado. Ajuste as permissões e salve.')
      await recarregarPerfis()
      await abrirPerfil(novo.id)
    }
    modalPerfil.value = false
  } catch (e) {
    erroPerfil.value = e instanceof Error ? e.message : 'Não foi possível salvar o perfil.'
  } finally {
    salvandoPerfil.value = false
  }
}

// ---- excluir (com transferência dos usuários)
const modalExcluir = ref(false)
const destinoTransferencia = ref<number | ''>('')
const excluindo = ref(false)
const destinosPossiveis = computed(() => perfis.value.filter((p) => p.id !== perfilAtivoId.value))

function abrirExcluir() {
  if (!perfilAtivo.value || perfilAtivo.value.administrador) return
  destinoTransferencia.value = ''
  modalExcluir.value = true
}

async function confirmarExcluir() {
  const alvo = perfilAtivo.value
  if (!alvo || excluindo.value) return
  if (alvo.usuarios > 0 && destinoTransferencia.value === '') { toast.warning('Escolha o perfil que vai receber os usuários.'); return }
  excluindo.value = true
  try {
    await excluirPerfil(alvo.id, destinoTransferencia.value === '' ? null : Number(destinoTransferencia.value))
    toast.success('Perfil excluído.')
    for (const k of Object.keys(atual.value)) if (k.startsWith(`${alvo.id}|`)) { delete atual.value[k]; delete original.value[k] }
    carregados.delete(alvo.id)
    modalExcluir.value = false
    perfilAtivoId.value = null
    await carregar()
  } catch (e) {
    toast.error(e instanceof Error ? e.message : 'Não foi possível excluir o perfil.')
  } finally {
    excluindo.value = false
  }
}

// ---- permissões gerais (valem em qualquer entidade; salvam na hora, separadas da matriz)
const GERAIS: { chave: keyof PermissoesGerais; rotulo: string; ajuda: string }[] = [
  { chave: 'exportar', rotulo: 'Exportar grades', ajuda: 'Baixar CSV das listas.' },
  { chave: 'importar', rotulo: 'Importar planilhas', ajuda: 'Usar a importação de dados.' },
  { chave: 'verAtividadesDeTodos', rotulo: 'Ver atividades de todos', ajuda: 'Desligada, o escopo de atividades não passa de "Da equipe".' },
  { chave: 'configurarEtiquetas', rotulo: 'Configurar marcadores (etiquetas)', ajuda: 'Criar, editar e excluir etiquetas. Aplicá-las nos registros segue a matriz.' },
  { chave: 'configurarGrades', rotulo: 'Criar abas e alterar colunas das grades', ajuda: 'Abas salvas e escolha de colunas das listas.' },
]
const salvandoGerais = ref(false)

async function alternarGeral(chave: keyof PermissoesGerais, valor: boolean) {
  const alvo = perfilAtivo.value
  if (!alvo || alvo.administrador || salvandoGerais.value) return
  salvandoGerais.value = true
  try {
    const atualizado = await salvarGerais(alvo.id, { ...alvo.gerais, [chave]: valor })
    const i = perfis.value.findIndex((p) => p.id === alvo.id)
    if (i >= 0) perfis.value[i] = atualizado
    void permissoesProprias.carregar(true)
  } catch (e) {
    toast.error(e instanceof Error ? e.message : 'Não foi possível salvar a permissão.')
  } finally {
    salvandoGerais.value = false
  }
}

// ---- módulos do perfil (salvam na hora; módulo desligado na empresa nem aparece aqui)
const modulosEmpresa = ref<ModuloEmpresa[]>([])
const modulosDoPerfil = computed(() => modulosEmpresa.value.filter((m) => m.ativo))
const salvandoModulos = ref(false)
async function alternarModulo(chave: string, ligado: boolean) {
  const alvo = perfilAtivo.value
  if (!alvo || alvo.administrador || salvandoModulos.value) return
  const atuais = (alvo.modulosDesativados ?? []).filter((c) => c !== chave)
  salvandoModulos.value = true
  try {
    const atualizado = await salvarModulosDoPerfil(alvo.id, ligado ? atuais : [...atuais, chave])
    const i = perfis.value.findIndex((p) => p.id === alvo.id)
    if (i >= 0) perfis.value[i] = atualizado
    void permissoesProprias.carregar(true)
  } catch (e) {
    toast.error(e instanceof Error ? e.message : 'Não foi possível salvar o módulo.')
  } finally {
    salvandoModulos.value = false
  }
}
const ACOES = [['podeVer', 'Ver'], ['podeCriar', 'Criar'], ['podeEditar', 'Editar'], ['podeExcluir', 'Excluir']] as const
const ESCOPOS_COLUNAS = [['escopo', 'Ver quais', 'podeVer'], ['escopoEditar', 'Editar quais', 'podeEditar'], ['escopoExcluir', 'Excluir quais', 'podeExcluir']] as const

onMounted(carregar)
</script>

<template>
  <div class="perm-tela adm-tela">
    <div v-if="carregando" class="adm-vazio" role="status">Carregando permissões…</div>

    <div v-else-if="erro" class="adm-erro" role="alert">
      <p>{{ erro }}</p>
      <button type="button" class="adm-btn" @click="carregar">Tentar de novo</button>
    </div>

    <template v-else>
      <div class="adm-aviso">
        <strong>Como funciona:</strong> cada usuário tem um perfil. O servidor aplica as mudanças assim que você salva;
        quem já está com o sistema aberto vê os menus e botões novos ao recarregar a página.
        "Quais registros" limita ver, editar e excluir a todos, aos da equipe ou só aos próprios (pelo responsável).
      </div>

      <div class="perm-layout">
        <aside class="perm-perfis" aria-label="Perfis de acesso">
          <div class="perm-perfis-topo">
            <span>Perfis</span>
            <button type="button" class="adm-btn primario perm-novo" @click="abrirNovoPerfil"><i class="mdi mdi-plus" aria-hidden="true"></i> Novo</button>
          </div>
          <ul>
            <li v-for="p in perfis" :key="p.id">
              <button type="button" class="perm-perfil" :class="{ ativo: p.id === perfilAtivoId }" :aria-current="p.id === perfilAtivoId ? 'true' : undefined" @click="abrirPerfil(p.id)">
                <span class="perm-perfil-nome">
                  <i v-if="p.administrador" class="mdi mdi-shield-crown-outline" aria-hidden="true"></i>
                  {{ p.nome }}
                  <span v-if="contarAlteracoes(p.id)" class="perm-marca" title="Alterações não salvas"></span>
                </span>
                <span class="perm-perfil-sub">{{ p.usuarios }} {{ p.usuarios === 1 ? 'usuário' : 'usuários' }}</span>
              </button>
            </li>
          </ul>
        </aside>

        <section v-if="perfilAtivo" class="perm-conteudo" :aria-label="`Permissões do perfil ${perfilAtivo.nome}`">
          <header class="perm-cabecalho">
            <div>
              <h3>{{ perfilAtivo.nome }}
                <UiBadge v-if="perfilAtivo.administrador" tom="destaque">Acesso total</UiBadge>
                <UiBadge v-else-if="perfilAtivo.padrao" tom="neutro">Padrão</UiBadge>
              </h3>
              <p v-if="perfilAtivo.descricao" class="perm-descricao">{{ perfilAtivo.descricao }}</p>
            </div>
            <div class="perm-acoes-perfil">
              <button type="button" class="adm-btn" @click="abrirRenomear"><i class="mdi mdi-pencil-outline" aria-hidden="true"></i> Renomear</button>
              <button type="button" class="adm-btn" @click="abrirCopia"><i class="mdi mdi-content-copy" aria-hidden="true"></i> Duplicar</button>
              <button v-if="!perfilAtivo.administrador" type="button" class="adm-btn perigo" @click="abrirExcluir"><i class="mdi mdi-delete-outline" aria-hidden="true"></i> Excluir</button>
            </div>
          </header>

          <fieldset class="perm-gerais" :disabled="somenteLeitura || salvandoGerais">
            <legend>Permissões gerais</legend>
            <label v-for="g in GERAIS" :key="g.chave" class="perm-geral">
              <input
                type="checkbox"
                :checked="somenteLeitura || perfilAtivo.gerais?.[g.chave] !== false"
                @change="alternarGeral(g.chave, ($event.target as HTMLInputElement).checked)"
              />
              <span><strong>{{ g.rotulo }}</strong><small>{{ g.ajuda }}</small></span>
            </label>
          </fieldset>

          <fieldset v-if="!perfilAtivo.administrador" class="perm-gerais" :disabled="salvandoGerais">
            <legend>Clientes e contatos</legend>
            <label class="perm-geral">
              <input type="checkbox" :checked="perfilAtivo.gerais?.clientesDeNegociosDaEquipe === true"
                     @change="alternarGeral('clientesDeNegociosDaEquipe', ($event.target as HTMLInputElement).checked)" />
              <span>
                <strong>Incluir clientes e contatos de negócios da equipe</strong>
                <small>Com escopo "Da equipe" ou "Próprios", o perfil também vê os clientes e contatos ligados a negócios cujo responsável ou colaborador está nesse escopo.</small>
              </span>
            </label>
          </fieldset>
          <fieldset v-if="modulosDoPerfil.length" class="perm-gerais" :disabled="somenteLeitura || salvandoModulos">
            <legend>Módulos</legend>
            <label v-for="m in modulosDoPerfil" :key="m.chave" class="perm-geral">
              <input type="checkbox" :checked="somenteLeitura || !perfilAtivo.modulosDesativados?.includes(m.chave)"
                     @change="alternarModulo(m.chave, ($event.target as HTMLInputElement).checked)" />
              <span><strong>{{ m.rotulo }}</strong></span>
            </label>
          </fieldset>
          <div v-if="carregandoMatriz" class="adm-vazio" role="status">Carregando matriz…</div>
          <div v-else class="adm-tabela-wrap">
            <table class="adm-tabela perm-tabela">
              <caption class="sr-only">Permissões do perfil {{ perfilAtivo.nome }} por entidade</caption>
              <thead>
                <tr>
                  <th scope="col">Entidade</th>
                  <th v-for="a in ACOES" :key="a[0]" scope="col" class="perm-col">{{ a[1] }}</th>
                  <th v-for="c in ESCOPOS_COLUNAS" :key="c[0]" scope="col" class="perm-escopo-col">{{ c[1] }}</th>
                </tr>
              </thead>
              <tbody v-for="g in grupos" :key="g.chave">
                <tr class="perm-grupo">
                  <th scope="rowgroup" colspan="8">{{ g.rotulo }}</th>
                </tr>
                <template v-for="e in g.entidades" :key="e.chave">
                  <tr :class="{ alterada: mudou(e.chave) }">
                    <th scope="row" class="adm-principal perm-nome">
                      <span v-if="mudou(e.chave)" class="perm-marca" title="Alterado e ainda não salvo"></span>
                      {{ e.rotulo }}
                    </th>
                    <td v-for="a in ACOES" :key="a[0]" class="perm-col">
                      <input
                        type="checkbox"
                        :checked="linha(e.chave)?.[a[0]] ?? false"
                        :disabled="somenteLeitura"
                        :aria-label="`${e.rotulo}: ${a[1]}`"
                        @change="alternar(e.chave, a[0], ($event.target as HTMLInputElement).checked)"
                      />
                    </td>
                    <td v-for="c in ESCOPOS_COLUNAS" :key="c[0]" class="perm-escopo-col">
                      <select
                        v-if="e.suportaEscopo"
                        class="adm-select perm-escopo"
                        :value="linha(e.chave)?.[c[0]] ?? 'Todos'"
                        :disabled="somenteLeitura || !linha(e.chave)?.[c[2]]"
                        :aria-label="`${e.rotulo}: ${c[1]}`"
                        @change="definirEscopo(e.chave, c[0], ($event.target as HTMLSelectElement).value as EscopoChave)"
                      >
                        <option
                          v-for="s in ESCOPOS" :key="s.chave" :value="s.chave"
                          :disabled="c[0] !== 'escopo' && amplitude(s.chave) > amplitude(linha(e.chave)?.escopo ?? 'Todos')"
                        >{{ s.rotulo }}</option>
                      </select>
                      <span v-else class="perm-sem-escopo" title="Esta entidade não tem responsável; vale para todos os registros">—</span>
                    </td>
                  </tr>
                  <tr v-if="e.acoesNegocio" class="perm-sub" :class="{ alterada: mudou(e.chave) }">
                    <th scope="row" class="perm-nome perm-sub-nome">Ações do negócio</th>
                    <td colspan="7">
                      <label class="perm-toggle">
                        <input type="checkbox" :checked="linha(e.chave)?.podeGanharPerder ?? false" :disabled="somenteLeitura"
                               @change="alternar(e.chave, 'podeGanharPerder', ($event.target as HTMLInputElement).checked)" />
                        Ganhar e perder
                      </label>
                      <label class="perm-toggle">
                        <input type="checkbox" :checked="linha(e.chave)?.podeReabrir ?? false" :disabled="somenteLeitura"
                               @change="alternar(e.chave, 'podeReabrir', ($event.target as HTMLInputElement).checked)" />
                        Reabrir ganhos e perdidos
                      </label>
                      <label class="perm-toggle">
                        <input type="checkbox" :checked="linha(e.chave)?.podeRemanejar ?? false" :disabled="somenteLeitura"
                               @change="alternar(e.chave, 'podeRemanejar', ($event.target as HTMLInputElement).checked)" />
                        Remanejar para outro funil
                      </label>
                    </td>
                  </tr>
                  <tr v-if="e.acaoMesclar" class="perm-sub" :class="{ alterada: mudou(e.chave) }">
                    <th scope="row" class="perm-nome perm-sub-nome">Duplicados</th>
                    <td colspan="7">
                      <label class="perm-toggle">
                        <input type="checkbox" :checked="linha(e.chave)?.podeMesclar ?? false" :disabled="somenteLeitura"
                               @change="alternar(e.chave, 'podeMesclar', ($event.target as HTMLInputElement).checked)" />
                        Mesclar registros duplicados
                      </label>
                    </td>
                  </tr>
                </template>
              </tbody>
            </table>
          </div>
        </section>
      </div>

      <div class="perm-rodape">
        <span class="perm-contagem" role="status">
          {{ totalAlteracoes === 0 ? 'Nenhuma alteração pendente.' : `${totalAlteracoes} ${totalAlteracoes === 1 ? 'alteração não salva' : 'alterações não salvas'}.` }}
        </span>
        <button type="button" class="adm-btn" :disabled="totalAlteracoes === 0 || salvando" @click="desfazer">
          <i class="mdi mdi-undo" aria-hidden="true"></i> Desfazer
        </button>
        <button type="button" class="adm-btn primario" :disabled="totalAlteracoes === 0 || salvando" @click="salvar">
          <i class="mdi mdi-content-save-outline" aria-hidden="true"></i>
          {{ salvando ? 'Salvando…' : 'Salvar permissões' }}
        </button>
      </div>
    </template>

    <UiModal v-model="modalPerfil" :titulo="tituloModalPerfil" largura="480px">
      <form id="form-perfil" class="adm-form" @submit.prevent="salvarPerfil">
        <div class="adm-campo">
          <label for="pf-nome">Nome <span class="adm-obrig" aria-hidden="true">*</span></label>
          <input id="pf-nome" v-model="formPerfil.nome" class="adm-input" maxlength="80" />
        </div>
        <div class="adm-campo">
          <label for="pf-desc">Descrição</label>
          <textarea id="pf-desc" v-model="formPerfil.descricao" class="adm-input" rows="3" maxlength="300"></textarea>
        </div>
        <p v-if="modoPerfil === 'novo'" class="adm-ajuda">O perfil novo começa com as permissões de Vendedor. Para partir de outro perfil, use "Duplicar".</p>
        <p v-if="modoPerfil === 'copiar' && perfilAtivo?.administrador" class="adm-ajuda">A cópia do Administrador vira um perfil comum com todas as permissões marcadas, que você pode restringir.</p>
        <span v-if="erroPerfil" class="adm-invalido" role="alert">{{ erroPerfil }}</span>
      </form>
      <template #rodape>
        <button class="adm-btn" type="button" @click="modalPerfil = false">Cancelar</button>
        <button class="adm-btn primario" type="submit" form="form-perfil" :disabled="salvandoPerfil">{{ salvandoPerfil ? 'Salvando…' : 'Salvar' }}</button>
      </template>
    </UiModal>

    <UiModal v-model="modalExcluir" :titulo="`Excluir perfil: ${perfilAtivo?.nome ?? ''}`" largura="480px">
      <div class="adm-form">
        <p v-if="!perfilAtivo?.usuarios" class="txt">O perfil não tem usuários. Excluir mesmo assim?</p>
        <template v-else>
          <p class="txt">O perfil tem <strong>{{ perfilAtivo.usuarios }}</strong> {{ perfilAtivo.usuarios === 1 ? 'usuário' : 'usuários' }}. Escolha para qual perfil transferi-los.</p>
          <div class="adm-campo">
            <label for="pf-destino">Transferir para</label>
            <select id="pf-destino" v-model="destinoTransferencia" class="adm-select">
              <option value="">(escolha)</option>
              <option v-for="p in destinosPossiveis" :key="p.id" :value="p.id">{{ p.nome }}</option>
            </select>
          </div>
        </template>
      </div>
      <template #rodape>
        <button class="adm-btn" type="button" @click="modalExcluir = false">Cancelar</button>
        <button class="adm-btn perigo" type="button" :disabled="excluindo" @click="confirmarExcluir">{{ excluindo ? 'Excluindo…' : 'Excluir' }}</button>
      </template>
    </UiModal>
  </div>
</template>

<style scoped>
.perm-tela { max-width: 1240px; }
.perm-layout { display: grid; grid-template-columns: 220px 1fr; gap: 16px; align-items: start; }
.perm-perfis { border: 1px solid var(--border); border-radius: 8px; background: var(--bg-surface); overflow: hidden; }
.perm-perfis-topo { display: flex; align-items: center; justify-content: space-between; padding: 10px 12px; font-size: 11px; font-weight: 600; text-transform: uppercase; letter-spacing: .5px; color: var(--text-muted); border-bottom: 1px solid var(--border); }
.perm-novo { padding: 4px 10px; font-size: 12px; }
.perm-perfis ul { list-style: none; margin: 0; padding: 4px; }
.perm-perfil { width: 100%; display: flex; flex-direction: column; align-items: flex-start; gap: 2px; padding: 8px 10px; border: 0; border-radius: 6px; background: transparent; cursor: pointer; text-align: left; color: var(--text-primary); }
.perm-perfil:hover { background: var(--bg-secondary); }
.perm-perfil.ativo { background: var(--accent-soft); box-shadow: inset 3px 0 0 var(--accent); }
.perm-perfil:focus-visible { outline: 2px solid var(--accent); outline-offset: 1px; }
.perm-perfil-nome { font-size: 13px; font-weight: 500; display: flex; align-items: center; gap: 6px; }
.perm-perfil-sub { font-size: 11px; color: var(--text-muted); }
.perm-conteudo { min-width: 0; display: flex; flex-direction: column; gap: 10px; }
.perm-cabecalho { display: flex; align-items: flex-start; justify-content: space-between; gap: 12px; flex-wrap: wrap; }
.perm-cabecalho h3 { margin: 0; font-size: 16px; display: flex; align-items: center; gap: 8px; }
.perm-acoes-perfil { display: flex; gap: 6px; flex-wrap: wrap; }
.perm-gerais { border: 1px solid var(--border); border-radius: 8px; padding: 10px 14px; margin: 0; display: grid; grid-template-columns: repeat(auto-fill, minmax(280px, 1fr)); gap: 8px 18px; }
.perm-gerais legend { padding: 0 6px; font-size: 12px; color: var(--text-muted); }
.perm-geral { display: flex; align-items: flex-start; gap: 8px; cursor: pointer; }
.perm-geral input { margin-top: 2px; }
.perm-geral strong { display: block; font-size: 13px; font-weight: 500; color: var(--text-primary); }
.perm-geral small { display: block; font-size: 12px; color: var(--text-muted); margin-top: 1px; }
.perm-descricao { margin: 4px 0 0; font-size: 13px; color: var(--text-secondary); }
.perm-tabela { table-layout: auto; }
.perm-col { width: 64px; text-align: center; }
.perm-escopo-col { width: 128px; }
.perm-grupo th { background: var(--bg-secondary); color: var(--text-muted); font-size: 11px; text-transform: uppercase; letter-spacing: .5px; text-align: left; padding: 8px 14px; }
.perm-tabela tbody th[scope='row'] {
  background: var(--bg-surface); color: var(--text-primary); text-transform: none; letter-spacing: 0;
  font-size: 13px; font-weight: 500; padding: 10px 14px;
}
.perm-tabela thead th.perm-col { text-align: center; }
.perm-nome { text-align: left; }
.perm-sub td, .perm-sub th { padding-top: 4px; padding-bottom: 8px; border-top: 0; }
.perm-tabela tbody th.perm-sub-nome { font-weight: 400; font-size: 12px; color: var(--text-muted); padding-left: 28px; }
.perm-toggle { display: inline-flex; align-items: center; gap: 6px; margin-right: 18px; font-size: 12px; color: var(--text-secondary); cursor: pointer; }
.perm-marca { display: inline-block; width: 6px; height: 6px; border-radius: 50%; background: var(--accent); margin-right: 8px; vertical-align: middle; }
tr.alterada td, tr.alterada th.perm-nome { background: var(--accent-soft); }
input[type='checkbox'] { width: 16px; height: 16px; accent-color: var(--accent); cursor: pointer; }
input[type='checkbox']:disabled { cursor: not-allowed; }
input[type='checkbox']:focus-visible { outline: 2px solid var(--accent); outline-offset: 2px; }
.perm-escopo { padding: 4px 6px; font-size: 12px; width: 100%; }
.perm-sem-escopo { color: var(--text-muted); }
/* Fixo no rodapé: o botão Salvar fica visível enquanto se rola a matriz. */
.perm-rodape {
  position: sticky; bottom: 0; z-index: 2; display: flex; align-items: center; gap: 10px; justify-content: flex-end; flex-wrap: wrap;
  padding: 10px 14px; background: var(--bg-surface); border: 1px solid var(--border); border-radius: 10px;
  box-shadow: 0 -4px 12px rgba(16, 24, 40, .06);
}
.perm-contagem { margin-right: auto; font-size: 12px; color: var(--text-muted); }
.txt { font-size: 14px; color: var(--text-secondary); line-height: 1.5; margin: 0; }
.sr-only { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0 0 0 0); white-space: nowrap; }
@media (max-width: 900px) { .perm-layout { grid-template-columns: 1fr; } }
</style>
