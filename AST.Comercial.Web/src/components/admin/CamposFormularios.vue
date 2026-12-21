<script setup lang="ts">
import { ref, onMounted, computed, watch } from 'vue'
import { apiRequest, montarQuery, odataGet, odataPost, odataPatch, odataDelete, odataGetOne, odataRequest } from '@/services/api'
import QuemDoCampo, { type Quem } from '@/components/admin/campos/QuemDoCampo.vue'
import RegrasDoCampo from '@/components/admin/campos/RegrasDoCampo.vue'
import type { ItemMarcavel } from '@/components/shared/ListaMarcavel.vue'
import TabelaEntidade, { type ColunaConfig, type CampoEstaticoConfig } from '@/components/shared/TabelaEntidade.vue'
import EditorFormula from '@/components/shared/EditorFormula.vue'
import BlocoFormula from '@/components/admin/BlocoFormula.vue'
import UiSwitch from '@/components/ui/UiSwitch.vue'
import FormulariosAdmin from '@/components/admin/FormulariosAdmin.vue'
import ListasOpcoesAdmin, { type ListaOpcoes } from '@/components/admin/campos/ListasOpcoesAdmin.vue'
import { useToast } from '@/composables/useToast'
import { descreverDataRelativa } from '@/composables/camposRaros'

const abaAtiva = ref<'campos' | 'formularios' | 'listas'>('campos')

// ---- listas de opções compartilhadas (Lista e MultiLista podem usar uma em vez de opções próprias)
const listasOpcoes = ref<ListaOpcoes[]>([])
async function carregarListasOpcoes() {
  try { listasOpcoes.value = await apiRequest<ListaOpcoes[]>('GET', '/api/listas-opcoes') } catch { listasOpcoes.value = [] }
}
const listaEscolhida = computed(() => listasOpcoes.value.find((l) => l.id === form.value.ListaOpcoesId) ?? null)

// ---- limitar itens listados (Lista, MultiLista, Referência): condições simples + fórmula
interface CondicaoFiltro { campo: string; operador: string; valor: string }
const OPERADORES_FILTRO = [
  { valor: 'Igual', rotulo: 'é igual a' }, { valor: 'Diferente', rotulo: 'é diferente de' },
  { valor: 'Contem', rotulo: 'contém' }, { valor: 'NaoContem', rotulo: 'não contém' },
  { valor: 'Maior', rotulo: 'é maior que' }, { valor: 'Menor', rotulo: 'é menor que' },
  { valor: 'Vazio', rotulo: 'está vazio' }, { valor: 'NaoVazio', rotulo: 'está preenchido' },
]
/** Sugestões de propriedade do item (o servidor confere o nome ao salvar). */
const PROPRIEDADES_ITEM: Record<string, string[]> = {
  Lista: ['Rotulo'], MultiLista: ['Rotulo'],
  Cliente: ['Nome', 'Ativo', 'Cidade', 'Estado', 'Documento', 'StatusClienteId', 'ResponsavelId'],
  PessoaContato: ['Nome', 'Ativo', 'ClienteId', 'Cargo', 'Decisor'],
  Negocio: ['Titulo', 'Ativo', 'ClienteId', 'FunilId', 'EtapaId', 'StatusId', 'ResponsavelId'],
  Produto: ['Nome', 'Ativo', 'Codigo', 'FamiliaProdutoId', 'GrupoProdutoId'],
  Usuario: ['Nome', 'Ativo', 'Perfil'],
}
const sugestoesFiltro = computed(() => PROPRIEDADES_ITEM[form.value.TipoCampo === 'Referencia' ? form.value.EntidadeReferencia : form.value.TipoCampo] ?? [])
const aceitaFiltroItens = computed(() => ['Lista', 'MultiLista', 'Referencia'].includes(form.value.TipoCampo))
function lerCondicoes(json: string | null | undefined): CondicaoFiltro[] {
  if (!json) return []
  try {
    return (JSON.parse(json) as { campo: string; operador: string; valor?: unknown }[])
      .map((c) => ({ campo: c.campo, operador: c.operador, valor: c.valor === undefined || c.valor === null ? '' : String(c.valor) }))
  } catch { return [] }
}
/** Valor da condição no tipo certo: verdadeiro/falso e números saem como tal; o resto, texto. */
function valorCondicao(v: string): unknown {
  const t = v.trim()
  if (/^(true|verdadeiro|sim)$/i.test(t)) return true
  if (/^(false|falso|não|nao)$/i.test(t)) return false
  if (/^-?\d+([.,]\d+)?$/.test(t)) return Number(t.replace(',', '.'))
  return t
}
function filtroParaEnvio(): string | null {
  const conds = form.value.FiltroItens.filter((c) => c.campo.trim())
  if (!conds.length) return null
  return JSON.stringify(conds.map((c) => ({ campo: c.campo.trim(), operador: c.operador,
    valor: c.operador === 'Vazio' || c.operador === 'NaoVazio' ? null : valorCondicao(c.valor) })))
}

// ---- vários valores e anexo
const aceitaMultiplos = computed(() => ['Texto', 'Email', 'Telefone', 'Numero', 'Anexo'].includes(form.value.TipoCampo))

interface Campo {
  Id: number; Nome: string; Chave: string; Tipo: string; EntidadeAlvo: string
  Obrigatorio: boolean; Visivel: boolean; SomenteLeitura: boolean; Ordem: number; Ativo: boolean
  Descricao: string | null; TamanhoMinimo: number | null; TamanhoMaximo: number | null
  ValorMinimo: number | null; ValorMaximo: number | null; Nativo: boolean; PermiteMultiplosValores: boolean; ValorUnico?: boolean; ExibirComoInterruptor?: boolean
  EntidadeReferencia?: string | null
  DadoPessoal?: boolean; RotuloEnUs?: string | null; RotuloEs?: string | null
  ConsentimentoTexto?: string | null; DataRelativaBase?: string | null; DataRelativaQuantidade?: number | null; DataRelativaUnidade?: string | null
  ArquivoTamanhoMaximoMb?: number | null; ArquivoTiposPermitidos?: string[]; ListaOpcoesId?: number | null
  FiltroItens?: string | null; FormulaFiltroItens?: string | null
  VisivelParaUsuarios?: number[]; VisivelParaEquipes?: number[]; VisivelParaPerfis?: number[]
  EditavelPorUsuarios?: number[]; EditavelPorEquipes?: number[]; EditavelPorPerfis?: number[]
  ObrigatorioParaUsuarios?: number[]; ObrigatorioParaEquipes?: number[]; ObrigatorioParaPerfis?: number[]
}

// ---- permissão por campo: visível para, editável por, obrigatório para (listas vazias = todos)
const quemVazio = (): Quem => ({ usuarios: [], equipes: [], perfis: [] })
const quem = ref({ visivel: quemVazio(), edicao: quemVazio(), obrigatorio: quemVazio() })
const temQuem = (q: Quem) => q.usuarios.length + q.equipes.length + q.perfis.length > 0
function quemDoCampo(c: Campo) {
  return {
    visivel: { usuarios: c.VisivelParaUsuarios ?? [], equipes: c.VisivelParaEquipes ?? [], perfis: c.VisivelParaPerfis ?? [] },
    edicao: { usuarios: c.EditavelPorUsuarios ?? [], equipes: c.EditavelPorEquipes ?? [], perfis: c.EditavelPorPerfis ?? [] },
    obrigatorio: { usuarios: c.ObrigatorioParaUsuarios ?? [], equipes: c.ObrigatorioParaEquipes ?? [], perfis: c.ObrigatorioParaPerfis ?? [] },
  }
}
const opcoesUsuarios = ref<ItemMarcavel[]>([])
const opcoesEquipes = ref<ItemMarcavel[]>([])
const opcoesPerfis = ref<ItemMarcavel[]>([])
async function carregarOpcoesQuem() {
  if (opcoesUsuarios.value.length || opcoesPerfis.value.length) return
  const item = (x: Record<string, unknown>) => ({ id: Number(x.Id ?? x.id), nome: String(x.Nome ?? x.nome ?? '') })
  const [u, e, p] = await Promise.allSettled([
    odataRequest<{ value: Record<string, unknown>[] }>('GET', `Usuarios${montarQuery({ $select: 'Id,Nome,Tipo', $orderby: 'Nome asc', $top: 100 })}`),
    odataRequest<{ value: Record<string, unknown>[] }>('GET', `Equipes${montarQuery({ $select: 'Id,Nome', $orderby: 'Nome asc', $top: 100 })}`),
    apiRequest<Record<string, unknown>[]>('GET', '/api/permissoes/perfis'),
  ])
  if (u.status === 'fulfilled') opcoesUsuarios.value = u.value.value.filter((x) => x.Tipo !== 'Integracao').map(item)
  if (e.status === 'fulfilled') opcoesEquipes.value = e.value.value.map(item)
  if (p.status === 'fulfilled') opcoesPerfis.value = p.value.map(item)
}

const tiposCampo = [
  { valor: 'Texto', label: 'Texto simples', icone: 'mdi-format-text' },
  { valor: 'TextoLongo', label: 'Texto longo', icone: 'mdi-text-long' },
  { valor: 'Numero', label: 'Número inteiro', icone: 'mdi-numeric' },
  { valor: 'Decimal', label: 'Número com decimais', icone: 'mdi-decimal' },
  { valor: 'Moeda', label: 'Moeda', icone: 'mdi-currency-usd' },
  { valor: 'Percentagem', label: 'Percentagem', icone: 'mdi-percent' },
  { valor: 'Lista', label: 'Lista de opções', icone: 'mdi-format-list-bulleted' },
  { valor: 'MultiLista', label: 'Lista de múltipla escolha', icone: 'mdi-format-list-checks' },
  { valor: 'Data', label: 'Data', icone: 'mdi-calendar' },
  { valor: 'DataHora', label: 'Data e hora', icone: 'mdi-clock-outline' },
  { valor: 'Booleano', label: 'Checkbox', icone: 'mdi-checkbox-marked-outline' },
  { valor: 'Email', label: 'Email', icone: 'mdi-email-outline' },
  { valor: 'Telefone', label: 'Telefone', icone: 'mdi-phone-outline' },
  { valor: 'Cpf', label: 'CPF', icone: 'mdi-card-account-details-outline' },
  { valor: 'Cnpj', label: 'CNPJ', icone: 'mdi-domain' },
  { valor: 'Cep', label: 'CEP', icone: 'mdi-map-marker-outline' },
  { valor: 'Endereco', label: 'Endereço', icone: 'mdi-home-outline' },
  { valor: 'Imagem', label: 'Imagem', icone: 'mdi-image-outline' },
  { valor: 'Html', label: 'HTML / Editor rico', icone: 'mdi-code-tags' },
  { valor: 'Referencia', label: 'Referência a cadastro', icone: 'mdi-link-variant' },
  { valor: 'Anexo', label: 'Arquivo (anexo)', icone: 'mdi-paperclip' },
  { valor: 'Duracao', label: 'Duração (horas e minutos)', icone: 'mdi-timer-outline' },
  { valor: 'Cor', label: 'Cor', icone: 'mdi-palette-outline' },
  { valor: 'DataRelativa', label: 'Data relativa (calculada)', icone: 'mdi-calendar-arrow-right' },
  { valor: 'Consentimento', label: 'Consentimento (aceite de termo)', icone: 'mdi-shield-check-outline' },
  { valor: 'Assinatura', label: 'Assinatura (desenho)', icone: 'mdi-draw-pen' },
]

/** Cadastros que um campo do tipo Referência pode apontar. */
const entidadesReferencia = [
  { valor: 'Cliente', label: 'Cliente' }, { valor: 'PessoaContato', label: 'Contato' }, { valor: 'Negocio', label: 'Negócio' },
  { valor: 'Produto', label: 'Produto' }, { valor: 'Usuario', label: 'Usuário' },
]
const ehLista = (t: string) => t === 'Lista' || t === 'MultiLista'

// Só as entidades em que um campo personalizado aparece e é preenchido nas telas (ValorCampoRegistroServico).
const entidades = ['Negocio', 'Cliente', 'PessoaContato', 'Atividade', 'Produto', 'Proposta', 'Usuario', 'Equipe']
const NOMES_ENTIDADE: Record<string, string> = {
  Negocio: 'Negócios', Cliente: 'Clientes', PessoaContato: 'Contatos', Atividade: 'Atividades', Produto: 'Produtos', Proposta: 'Propostas',
  Usuario: 'Usuários', Equipe: 'Equipes',
}
const nomeEntidade = (e: string | null) => (e ? NOMES_ENTIDADE[e] ?? e : '')

const entidadeSelecionada = ref<string | null>(null)
const contagens = ref<Record<string, number>>({})

const colunasTabela: ColunaConfig[] = [
  { campo: 'Nome', label: 'Nome' },
  { campo: 'Tipo', label: 'Tipo', tipo: 'enum', mapa: Object.fromEntries(tiposCampo.map((t) => [t.valor, { rotulo: t.label, tom: 'neutro' as const }])) },
  { campo: 'Nativo', label: 'Origem', tipo: 'enum', mapa: { true: { rotulo: 'Sistema', tom: 'neutro' }, false: { rotulo: 'Personalizado', tom: 'info' } } },
  { campo: 'Obrigatorio', label: 'Obrigatório', tipo: 'enum', mapa: { true: { rotulo: 'Sim', tom: 'aviso' }, false: { rotulo: 'Não', tom: 'neutro' } } },
  { campo: 'Visivel', label: 'Visível', tipo: 'enum', mapa: { true: { rotulo: 'Sim', tom: 'sucesso' }, false: { rotulo: 'Oculto', tom: 'neutro' } } },
]

const camposEstaticosTabela: CampoEstaticoConfig[] = [
  { nome: 'Nome', tipo: 'string' },
  { nome: 'Tipo', tipo: 'enum:Texto|TextoLongo|Numero|Decimal|Moeda|Data|DataHora|Booleano|Lista|Email|Telefone|Cpf|Cnpj|Cep|Percentagem|Endereco|Imagem|Html|MultiLista|Referencia|Anexo|Duracao|Cor|DataRelativa|Consentimento|Assinatura' },
  { nome: 'Obrigatorio', tipo: 'boolean' },
  { nome: 'Visivel', tipo: 'boolean' },
  { nome: 'Ativo', tipo: 'boolean' },
]

const modalAberto = ref(false)
const modoEdicao = ref(false)
const campoEditando = ref<Campo | null>(null)
const ehNativo = computed(() => campoEditando.value?.Nativo ?? false)
const form = ref({ Nome: '', Descricao: '', TipoCampo: 'Texto', Obrigatorio: false, Visivel: true, SomenteLeitura: false, EntidadeReferencia: '', TamanhoMinimo: null as number | null, TamanhoMaximo: null as number | null, ValorMinimo: null as number | null, ValorMaximo: null as number | null, Mascara: '', ValorUnico: false, ExibirComoInterruptor: false, Formula: '', FormulaVisibilidade: '', FormulaObrigatoriedade: '', FormulaSomenteLeitura: '', ...extrasVazios() })
function extrasVazios() {
  return { PermiteMultiplosValores: false, ArquivoTamanhoMaximoMb: null as number | null, ArquivoTipos: '', ListaOpcoesId: null as number | null, FiltroItens: [] as CondicaoFiltro[], FormulaFiltroItens: '',
    DadoPessoal: false, RotuloEnUs: '', RotuloEs: '', ConsentimentoTexto: '', DataRelativaBase: 'criacao', DataRelativaQuantidade: 30 as number | null, DataRelativaUnidade: 'dias' }
}
const secoes = ref<Record<string, boolean>>({ basicas: true, avancadas: false, obrigatoriedade: false, edicao: false, visualizacao: false, regras: false })

const formulaEditando = ref<string | null>(null)
const toast = useToast()
const salvandoCampo = ref(false)
const erroCampo = ref('')

// ---- opções do campo Lista (gravadas junto com o campo; no campo novo, depois de criado)
interface OpcaoEdicao { Id?: number; Rotulo: string; original?: string; ordemOriginal?: number; removida?: boolean }
const opcoes = ref<OpcaoEdicao[]>([])
const novaOpcao = ref('')
const opcoesVisiveis = computed(() => opcoes.value.filter((o) => !o.removida))
async function carregarOpcoes(campoId: number) {
  try {
    // Pelo próprio campo ($expand): a rota Campos@Opcoes não é entity set e o $filter do OData falha nela.
    // Coleção filtrada (o GET de um registro só não aplica $expand).
    const r = await odataRequest<{ value: { Opcoes?: { Id: number; Rotulo: string; Ordem: number; Inativa?: boolean }[] }[] }>('GET',
      `Campos?$filter=Id eq ${campoId}&$select=Id&$expand=Opcoes($select=Id,Rotulo,Ordem,Inativa;$orderby=Ordem,Id)`)
    // Inativas (retiradas, mas em uso) não voltam para a edição: continuam só nos registros que já as têm.
    opcoes.value = (r.value[0]?.Opcoes ?? []).filter((o) => !o.Inativa).map((o, i) => ({ Id: o.Id, Rotulo: o.Rotulo, original: o.Rotulo, ordemOriginal: o.Ordem ?? i }))
  } catch { opcoes.value = [] }
}
function adicionarOpcao() {
  const rotulo = novaOpcao.value.trim()
  if (!rotulo) return
  if (opcoesVisiveis.value.some((o) => o.Rotulo.trim().toLowerCase() === rotulo.toLowerCase())) { toast.warning('Essa opção já existe.'); return }
  opcoes.value.push({ Rotulo: rotulo })
  novaOpcao.value = ''
}
function moverOpcao(o: OpcaoEdicao, delta: number) {
  const lista = opcoesVisiveis.value
  const i = lista.indexOf(o), j = i + delta
  if (j < 0 || j >= lista.length) return
  const a = opcoes.value.indexOf(lista[i]!), b = opcoes.value.indexOf(lista[j]!)
  ;[opcoes.value[a], opcoes.value[b]] = [opcoes.value[b]!, opcoes.value[a]!]
}
function removerOpcao(o: OpcaoEdicao) {
  if (o.Id) o.removida = true
  else opcoes.value.splice(opcoes.value.indexOf(o), 1)
}
async function sincronizarOpcoes(campoId: number) {
  let ordem = 0
  for (const o of opcoes.value) {
    if (o.removida) { if (o.Id) await odataDelete('Campos@Opcoes', o.Id); continue }
    const rotulo = o.Rotulo.trim()
    if (!rotulo) continue
    if (!o.Id) await odataPost('Campos@Opcoes', { CampoId: campoId, Rotulo: rotulo, Valor: rotulo, Ordem: ordem } as any)
    else if (rotulo !== o.original || ordem !== o.ordemOriginal) await odataPatch('Campos@Opcoes', o.Id, { Rotulo: rotulo, Ordem: ordem } as any)
    ordem++
  }
}
/** Cálculo automático: só campos personalizados e tipos que a fórmula consegue preencher. */
const aceitaCalculo = computed(() => !ehNativo.value && !['Lista', 'MultiLista', 'Imagem', 'Referencia', 'Anexo', 'DataRelativa', 'Consentimento', 'Assinatura'].includes(form.value.TipoCampo))

// ---- data relativa: conta a partir da criação do registro ou de outro campo de data da mesma entidade
const camposDeData = ref<{ apelido: string; nome: string }[]>([])
const UNIDADES = [{ valor: 'dias', rotulo: 'dias' }, { valor: 'semanas', rotulo: 'semanas' }, { valor: 'meses', rotulo: 'meses' }]
async function carregarCamposDeData() {
  if (!entidadeSelecionada.value) return
  try {
    const r = await odataGet<{ Id: number; Nome: string; Chave: string }>('Campos', {
      filter: `EntidadeAlvo eq '${entidadeSelecionada.value}' and Nativo eq false and Ativo eq true and (Tipo eq 'Data' or Tipo eq 'DataHora' or Tipo eq 'DataRelativa')`, select: 'Id,Nome,Chave', orderby: 'Ordem asc,Id asc', top: 100,
    })
    camposDeData.value = r.value.filter((c) => c.Id !== campoEditando.value?.Id)
      .map((c) => ({ apelido: c.Chave.startsWith(`_`) ? c.Chave.slice(entidadeSelecionada.value!.length + 1) : c.Chave, nome: c.Nome }))
  } catch { camposDeData.value = [] }
}
const resumoDataRelativa = computed(() => descreverDataRelativa({ base: form.value.DataRelativaBase, quantidade: form.value.DataRelativaQuantidade, unidade: form.value.DataRelativaUnidade },
  camposDeData.value.find((c) => c.apelido === form.value.DataRelativaBase)?.nome))
watch(() => form.value.TipoCampo, (t) => { if (t === 'DataRelativa') void carregarCamposDeData() })
const calculado = computed(() => aceitaCalculo.value && !!form.value.Formula?.trim())
// "Valor único" vale para tipos comparáveis (o servidor confere de novo).
const aceitaValorUnico = computed(() => ['Texto', 'Email', 'Cpf', 'Cnpj', 'Cep', 'Telefone', 'Numero', 'Decimal'].includes(form.value.TipoCampo))
const TITULOS_FORMULA: Record<string, string> = {
  Formula: 'Cálculo automático', FormulaObrigatoriedade: 'Tornar obrigatório quando…',
  FormulaSomenteLeitura: 'Bloquear a edição quando…', FormulaVisibilidade: 'Ocultar este campo quando…',
}
const tituloFormula = computed(() => {
  const base = TITULOS_FORMULA[formulaEditando.value ?? ''] ?? 'Fórmula'
  return form.value.Nome.trim() ? `${base} · ${form.value.Nome.trim()}` : base
})

function abrirEditorFormula(campo: string) { formulaEditando.value = campo }
function fecharEditorFormula() { formulaEditando.value = null }
function salvarFormula(campo: string, valor: string) { (form.value as any)[campo] = valor; formulaEditando.value = null }

const tituloContador = computed(() => `${form.value.Nome.length}/80`)
const descContador = computed(() => `${form.value.Descricao.length}/250`)

function iconeEntidade(e: string): string {
  const map: Record<string, string> = {
    Cliente: 'mdi-account-group-outline',
    Negocio: 'mdi-handshake-outline',
    Proposta: 'mdi-file-document-outline',
    Produto: 'mdi-package-variant-closed',
    Atividade: 'mdi-calendar-check-outline',
    PessoaContato: 'mdi-card-account-phone-outline',
    Usuario: 'mdi-account-outline',
    Equipe: 'mdi-account-supervisor-outline',
    Empresa: 'mdi-domain',
    Funil: 'mdi-filter-outline',
    EtapaFunil: 'mdi-format-list-numbered',
    Departamento: 'mdi-office-building-outline',
    Cargo: 'mdi-briefcase-outline',
  }
  return map[e] || 'mdi-form-textbox'
}

function contarCampos(e: string): number {
  return contagens.value[e] ?? 0
}

async function carregarContagens() {
  for (const e of entidades) {
    try {
      const res = await odataGet<any>('Campos', { filter: `EntidadeAlvo eq '${e}'`, top: 0, count: true })
      contagens.value[e] = res['@odata.count'] ?? 0
    } catch { contagens.value[e] = 0 }
  }
}

function selecionarEntidade(e: string) {
  entidadeSelecionada.value = e
}

function abrirNovo() {
  modoEdicao.value = false; campoEditando.value = null
  form.value = { Nome: '', Descricao: '', TipoCampo: 'Texto', Obrigatorio: false, Visivel: true, SomenteLeitura: false, EntidadeReferencia: '', TamanhoMinimo: null, TamanhoMaximo: null, ValorMinimo: null, ValorMaximo: null, Mascara: '', ValorUnico: false, ExibirComoInterruptor: false, Formula: '', FormulaVisibilidade: '', FormulaObrigatoriedade: '', FormulaSomenteLeitura: '', ...extrasVazios() }
  void carregarListasOpcoes()
  secoes.value = { basicas: true, avancadas: false, obrigatoriedade: false, edicao: false, visualizacao: false }
  erroCampo.value = ''
  opcoes.value = []
  novaOpcao.value = ''
  quem.value = { visivel: quemVazio(), edicao: quemVazio(), obrigatorio: quemVazio() }
  void carregarOpcoesQuem()
  modalAberto.value = true
}

function abrirEditar(campo: Campo) {
  modoEdicao.value = true; campoEditando.value = campo
  form.value = { Nome: campo.Nome, Descricao: campo.Descricao ?? '', TipoCampo: campo.Tipo, Obrigatorio: campo.Obrigatorio, Visivel: campo.Visivel, SomenteLeitura: campo.SomenteLeitura, EntidadeReferencia: campo.EntidadeReferencia ?? '', TamanhoMinimo: campo.TamanhoMinimo, TamanhoMaximo: campo.TamanhoMaximo, ValorMinimo: campo.ValorMinimo, ValorMaximo: campo.ValorMaximo, Mascara: (campo as any).Mascara ?? '', ValorUnico: !!campo.ValorUnico, ExibirComoInterruptor: !!campo.ExibirComoInterruptor, Formula: (campo as any).Formula ?? '', FormulaVisibilidade: (campo as any).FormulaVisibilidade ?? '', FormulaObrigatoriedade: (campo as any).FormulaObrigatoriedade ?? '', FormulaSomenteLeitura: (campo as any).FormulaSomenteLeitura ?? '',
    PermiteMultiplosValores: campo.Tipo !== 'MultiLista' && !!campo.PermiteMultiplosValores, ArquivoTamanhoMaximoMb: campo.ArquivoTamanhoMaximoMb ?? null,
    ArquivoTipos: (campo.ArquivoTiposPermitidos ?? []).join(', '), ListaOpcoesId: campo.ListaOpcoesId ?? null,
    FiltroItens: lerCondicoes(campo.FiltroItens), FormulaFiltroItens: campo.FormulaFiltroItens ?? '',
    DadoPessoal: !!campo.DadoPessoal, RotuloEnUs: campo.RotuloEnUs ?? '', RotuloEs: campo.RotuloEs ?? '', ConsentimentoTexto: campo.ConsentimentoTexto ?? '',
    DataRelativaBase: campo.DataRelativaBase || 'criacao', DataRelativaQuantidade: campo.DataRelativaQuantidade ?? 30, DataRelativaUnidade: campo.DataRelativaUnidade || 'dias' }
  void carregarListasOpcoes()
  // Abre já as seções que têm fórmula, para a regra configurada ficar à vista.
  const f = form.value
  quem.value = quemDoCampo(campo)
  const q = quem.value
  secoes.value = { basicas: true, avancadas: !!f.Formula || f.PermiteMultiplosValores || f.FiltroItens.length > 0 || !!f.FormulaFiltroItens || f.TipoCampo === 'Anexo', obrigatoriedade: !!f.FormulaObrigatoriedade || temQuem(q.obrigatorio), edicao: !!f.FormulaSomenteLeitura || temQuem(q.edicao), visualizacao: !!f.FormulaVisibilidade || temQuem(q.visivel) }
  void carregarOpcoesQuem()
  erroCampo.value = ''
  opcoes.value = []
  novaOpcao.value = ''
  if (ehLista(campo.Tipo)) void carregarOpcoes(campo.Id)
  modalAberto.value = true
}

async function abrirEditarPorId(id: number) {
  try {
    const campo = await odataGetOne<Campo>('Campos', id)
    abrirEditar(campo)
  } catch {}
}

const tabelaCamposRef = ref<InstanceType<typeof TabelaEntidade> | null>(null)

async function salvar() {
  if (!form.value.Nome.trim()) return
  const payload: any = { Nome: form.value.Nome, Descricao: form.value.Descricao || null, Tipo: form.value.TipoCampo, EntidadeAlvo: entidadeSelecionada.value, Obrigatorio: form.value.Obrigatorio, Visivel: form.value.Visivel, SomenteLeitura: form.value.SomenteLeitura, EntidadeReferencia: form.value.TipoCampo === 'Referencia' ? form.value.EntidadeReferencia || null : null }
  if (form.value.TamanhoMinimo != null) payload.TamanhoMinimo = form.value.TamanhoMinimo
  if (form.value.TamanhoMaximo != null) payload.TamanhoMaximo = form.value.TamanhoMaximo
  if (form.value.ValorMinimo != null) payload.ValorMinimo = form.value.ValorMinimo
  if (form.value.ValorMaximo != null) payload.ValorMaximo = form.value.ValorMaximo
  // Máscara e opções vão sempre (null/false remove): apagar a máscara na tela também chega ao servidor.
  payload.Mascara = form.value.TipoCampo === 'Texto' ? form.value.Mascara.trim() || null : null
  payload.ValorUnico = aceitaValorUnico.value && !ehNativo.value && !calculado.value && form.value.ValorUnico
  payload.ExibirComoInterruptor = form.value.TipoCampo === 'Booleano' && form.value.ExibirComoInterruptor
  payload.PermiteMultiplosValores = aceitaMultiplos.value && !ehNativo.value && !calculado.value && form.value.PermiteMultiplosValores
  if (payload.PermiteMultiplosValores) payload.ValorUnico = false
  payload.ArquivoTamanhoMaximoMb = form.value.TipoCampo === 'Anexo' ? form.value.ArquivoTamanhoMaximoMb || null : null
  payload.ArquivoTiposPermitidos = form.value.TipoCampo === 'Anexo' ? form.value.ArquivoTipos.split(/[\s,;]+/).map((x) => x.trim()).filter(Boolean) : []
  payload.ListaOpcoesId = ehLista(form.value.TipoCampo) ? form.value.ListaOpcoesId : null
  payload.FiltroItens = aceitaFiltroItens.value ? filtroParaEnvio() : null
  payload.FormulaFiltroItens = aceitaFiltroItens.value ? form.value.FormulaFiltroItens.trim() || null : null
  // Fórmulas vão sempre (null remove): antes, apagar a fórmula na tela não chegava ao servidor.
  payload.Formula = aceitaCalculo.value ? form.value.Formula || null : null
  payload.FormulaVisibilidade = form.value.FormulaVisibilidade || null
  payload.FormulaObrigatoriedade = form.value.FormulaObrigatoriedade || null
  payload.FormulaSomenteLeitura = form.value.FormulaSomenteLeitura || null
  // Dado pessoal (LGPD), títulos em outros idiomas e a configuração dos tipos novos (null limpa o que não se aplica).
  payload.DadoPessoal = form.value.DadoPessoal
  payload.RotuloEnUs = form.value.RotuloEnUs.trim() || null
  payload.RotuloEs = form.value.RotuloEs.trim() || null
  payload.ConsentimentoTexto = form.value.TipoCampo === 'Consentimento' ? form.value.ConsentimentoTexto.trim() || null : null
  const relativa = form.value.TipoCampo === 'DataRelativa'
  payload.DataRelativaBase = relativa ? form.value.DataRelativaBase : null
  payload.DataRelativaQuantidade = relativa ? Number(form.value.DataRelativaQuantidade ?? 0) : null
  payload.DataRelativaUnidade = relativa ? form.value.DataRelativaUnidade : null
  if (relativa) payload.Formula = null // a fórmula é gerada pelo servidor a partir da configuração
  const q = quem.value
  Object.assign(payload, {
    VisivelParaUsuarios: ehNativo.value ? [] : q.visivel.usuarios, VisivelParaEquipes: ehNativo.value ? [] : q.visivel.equipes, VisivelParaPerfis: ehNativo.value ? [] : q.visivel.perfis,
    EditavelPorUsuarios: q.edicao.usuarios, EditavelPorEquipes: q.edicao.equipes, EditavelPorPerfis: q.edicao.perfis,
    ObrigatorioParaUsuarios: q.obrigatorio.usuarios, ObrigatorioParaEquipes: q.obrigatorio.equipes, ObrigatorioParaPerfis: q.obrigatorio.perfis,
  })
  if (form.value.TipoCampo === 'Referencia' && !form.value.EntidadeReferencia) {
    erroCampo.value = 'Escolha o cadastro que o campo vai apontar.'
    secoes.value.basicas = true
    return
  }
  if (form.value.TipoCampo === 'Consentimento' && !form.value.ConsentimentoTexto.trim()) {
    erroCampo.value = 'Escreva o texto do termo de consentimento.'
    secoes.value.basicas = true
    return
  }
  if (relativa && (form.value.DataRelativaQuantidade === null || !Number.isInteger(Number(form.value.DataRelativaQuantidade)))) {
    erroCampo.value = 'Informe a quantidade da data relativa (número inteiro; negativo conta para trás).'
    secoes.value.basicas = true
    return
  }
  if (ehLista(form.value.TipoCampo) && !form.value.ListaOpcoesId && !opcoesVisiveis.value.some((o) => o.Rotulo.trim())) {
    erroCampo.value = 'Cadastre ao menos uma opção para a lista.'
    secoes.value.basicas = true
    return
  }
  if (modoEdicao.value && campoEditando.value && campoEditando.value.Tipo !== form.value.TipoCampo
      && !confirm('Mudar o tipo do campo? Se ele já tiver valores preenchidos, o sistema vai recusar a mudança.')) return
  salvandoCampo.value = true
  erroCampo.value = ''
  try {
    let campoId: number
    if (modoEdicao.value && campoEditando.value) { await odataPatch('Campos', campoEditando.value.Id, payload); campoId = campoEditando.value.Id }
    else {
      const criado = await odataPost<Campo>('Campos', payload)
      campoId = criado.Id
      // Se algo falhar depois (opções), o próximo "Salvar" edita este campo em vez de criar outro.
      modoEdicao.value = true; campoEditando.value = criado
    }
    // Com lista de opções, as opções vêm dela (o servidor copia para o campo).
    if (ehLista(form.value.TipoCampo) && !form.value.ListaOpcoesId) await sincronizarOpcoes(campoId)
    toast.success(payload.Formula ? 'Campo salvo. Os valores calculados dos registros foram atualizados.' : 'Campo salvo.')
    modalAberto.value = false; tabelaCamposRef.value?.carregar()
  } catch (e) {
    erroCampo.value = e instanceof Error ? e.message : 'Não foi possível salvar o campo.'
  } finally {
    salvandoCampo.value = false
  }
}

// ---- ordem dos campos personalizados (aba Dados e ordem de cálculo das fórmulas)
interface ItemOrdem { Id: number; Nome: string; Ordem: number; Formula?: string | null }
const ordenacaoAberta = ref(false)
const itensOrdem = ref<ItemOrdem[]>([])
const salvandoOrdem = ref(false)
async function abrirOrdenacao() {
  if (!entidadeSelecionada.value) return
  ordenacaoAberta.value = true
  try {
    const r = await odataGet<ItemOrdem>('Campos', {
      filter: `EntidadeAlvo eq '${entidadeSelecionada.value}' and Nativo eq false`, select: 'Id,Nome,Ordem,Formula', orderby: 'Ordem asc,Id asc', top: 100,
    })
    itensOrdem.value = r.value
  } catch { itensOrdem.value = [] }
}
function moverItem(i: number, delta: number) {
  const j = i + delta
  if (j < 0 || j >= itensOrdem.value.length) return
  const lista = [...itensOrdem.value]
  ;[lista[i], lista[j]] = [lista[j]!, lista[i]!]
  itensOrdem.value = lista
}
async function salvarOrdem() {
  salvandoOrdem.value = true
  try {
    for (const [i, c] of itensOrdem.value.entries())
      if (c.Ordem !== i + 1) await odataPatch('Campos', c.Id, { Ordem: i + 1 } as any)
    toast.success('Ordem salva.')
    ordenacaoAberta.value = false
    tabelaCamposRef.value?.carregar()
  } catch (e) {
    toast.error(e instanceof Error ? e.message : 'Não foi possível salvar a ordem.')
  } finally {
    salvandoOrdem.value = false
  }
}

async function excluirCampo() {
  if (!campoEditando.value || !confirm(`Excluir o campo "${campoEditando.value.Nome}"? Ele some das telas; os valores já preenchidos deixam de aparecer.`)) return
  try {
    await odataDelete('Campos', campoEditando.value.Id)
    toast.success('Campo excluído.')
    modalAberto.value = false; tabelaCamposRef.value?.carregar(); void carregarContagens()
  } catch (e) {
    erroCampo.value = e instanceof Error ? e.message : 'Não foi possível excluir o campo.'
  }
}

onMounted(carregarContagens)
</script>

<template>
  <div class="cf-root">
    <!-- Abas: Campos | Formulários -->
    <div class="cf-abas">
      <button class="cf-aba" :class="{ ativa: abaAtiva === 'campos' }" @click="abaAtiva = 'campos'"><i class="mdi mdi-form-textbox"></i> Campos</button>
      <button class="cf-aba" :class="{ ativa: abaAtiva === 'formularios' }" @click="abaAtiva = 'formularios'"><i class="mdi mdi-form-select"></i> Formulários</button>
      <button class="cf-aba" :class="{ ativa: abaAtiva === 'listas' }" @click="abaAtiva = 'listas'"><i class="mdi mdi-format-list-bulleted-square"></i> Listas de opções</button>
    </div>

    <!-- Tab: Formulários -->
    <FormulariosAdmin v-if="abaAtiva === 'formularios'" />
    <!-- Tab: Listas de opções -->
    <ListasOpcoesAdmin v-if="abaAtiva === 'listas'" />

    <!-- Tab: Campos -->
    <template v-if="abaAtiva === 'campos'">
    <!-- View: Entity Cards -->
    <div v-if="!entidadeSelecionada" class="cf-cards">
      <div class="cf-cards-grid">
        <button v-for="e in entidades" :key="e" class="cf-card" @click="selecionarEntidade(e)">
          <i class="mdi" :class="iconeEntidade(e)"></i>
          <span class="cf-card-nome">{{ nomeEntidade(e) }}</span>
          <span class="cf-card-count">{{ contarCampos(e) }} campos</span>
        </button>
      </div>
    </div>

    <!-- View: Fields of entity -->
    <div v-else class="cf-campos">
      <div class="cf-campos-header">
        <button class="cf-btn-voltar" @click="entidadeSelecionada = null">
          <i class="mdi mdi-arrow-left"></i>
        </button>
        <h3>Campos de {{ nomeEntidade(entidadeSelecionada).toLowerCase() }}</h3>
        <button type="button" class="cf-btn-formula cf-btn-ordenar" @click="abrirOrdenacao"><i class="mdi mdi-sort"></i> Ordenar campos personalizados</button>
      </div>
      <TabelaEntidade
        ref="tabelaCamposRef"
        :key="entidadeSelecionada"
        entidade="Campo"
        endpoint="Campos"
        :titulo="nomeEntidade(entidadeSelecionada) || 'Campo'"
        :colunas="colunasTabela"
        :campos-busca="['Nome', 'Chave']"
        placeholder-busca="Buscar campo..."
        ordenacao-padrao="Ordem asc,Nome asc"
        :campos-estaticos="camposEstaticosTabela"
        :filtro-base="`EntidadeAlvo eq '${entidadeSelecionada}'`"
        sem-form-interno
        @novo="abrirNovo"
        @editar="abrirEditarPorId"
      />
    </div>
    </template>

    <!-- Modal criar/editar -->
    <div v-if="modalAberto" class="cf-overlay" @click.self="modalAberto = false">
      <div class="cf-modal" role="dialog" aria-modal="true" :aria-label="modoEdicao ? 'Editar campo' : 'Novo campo'">
        <div class="cf-modal-head"><h3>{{ modoEdicao ? 'Editar campo' : 'Novo campo' }}</h3><button aria-label="Fechar" @click="modalAberto = false"><i class="mdi mdi-close" aria-hidden="true"></i></button></div>
        <div class="cf-modal-body">
          <div class="cf-tipos">
            <p class="cf-tipos-title">Tipo do campo</p>
            <p v-if="ehNativo" class="cf-nativo"><i class="mdi mdi-lock-outline"></i> Campo do sistema: o tipo não muda. Dá para renomear, ajustar as regras e ocultar.</p>
            <button v-for="t in tiposCampo" :key="t.valor" type="button" class="cf-tipo" :aria-pressed="form.TipoCampo === t.valor" :class="{ active: form.TipoCampo === t.valor }" :disabled="ehNativo && form.TipoCampo !== t.valor" @click="form.TipoCampo = t.valor"><i class="mdi" :class="t.icone"></i><span>{{ t.label }}</span></button>
          </div>
          <div class="cf-config">
            <button class="cf-sec-head cf-sec-blue" @click="secoes.basicas = !secoes.basicas"><span>Configurações básicas</span><i class="mdi" :class="secoes.basicas ? 'mdi-chevron-up' : 'mdi-chevron-down'"></i></button>
            <div v-if="secoes.basicas" class="cf-sec-body">
              <div class="cf-field"><div class="cf-field-top"><label for="cf-nome">Título do campo</label><span>{{ tituloContador }}</span></div><input id="cf-nome" v-model="form.Nome" maxlength="80" placeholder="Nome do campo" /></div>
              <div class="cf-field"><div class="cf-field-top"><label>Texto informativo do campo</label><span>{{ descContador }}</span></div><textarea v-model="form.Descricao" maxlength="250" rows="3" placeholder="Escreva um texto informativo para os usuários..."></textarea></div>
              <div class="cf-row2">
                <div class="cf-field"><label for="cf-rotulo-en">Título em inglês (en-US)</label><input id="cf-rotulo-en" v-model="form.RotuloEnUs" maxlength="80" placeholder="Opcional" /></div>
                <div class="cf-field"><label for="cf-rotulo-es">Título em espanhol (es)</label><input id="cf-rotulo-es" v-model="form.RotuloEs" maxlength="80" placeholder="Opcional" /></div>
              </div>
              <small class="cf-field-desc">Formulários e documentos usam o título do idioma da conta; sem tradução, vale o título em português.</small>
              <div v-if="form.TipoCampo === 'DataRelativa'" class="cf-field">
                <div class="cf-field-top"><label>Data relativa</label></div>
                <div class="cf-row2">
                  <div class="cf-field"><label for="cf-rel-qtd">Quantidade</label><input id="cf-rel-qtd" v-model.number="form.DataRelativaQuantidade" type="number" step="1" /></div>
                  <div class="cf-field"><label for="cf-rel-un">Unidade</label><select id="cf-rel-un" v-model="form.DataRelativaUnidade"><option v-for="u in UNIDADES" :key="u.valor" :value="u.valor">{{ u.rotulo }}</option></select></div>
                </div>
                <label for="cf-rel-base">A partir de</label>
                <select id="cf-rel-base" v-model="form.DataRelativaBase">
                  <option value="criacao">Criação do registro</option>
                  <option v-for="c in camposDeData" :key="c.apelido" :value="c.apelido">Campo: {{ c.nome }}</option>
                </select>
                <small class="cf-field-desc">{{ resumoDataRelativa }}. O campo é calculado e somente leitura; recalcula ao salvar o registro e ao mudar esta configuração.</small>
              </div>
              <div v-if="form.TipoCampo === 'Consentimento'" class="cf-field">
                <div class="cf-field-top"><label for="cf-termo">Texto do termo</label><span>{{ form.ConsentimentoTexto.length }}/4000</span></div>
                <textarea id="cf-termo" v-model="form.ConsentimentoTexto" maxlength="4000" rows="4" placeholder="Ex.: Autorizo o uso dos meus dados para contato comercial."></textarea>
                <small class="cf-field-desc">Mudar o texto cria uma nova versão do termo{{ campoEditando?.ConsentimentoTexto ? ' (hoje: versão ' + ((campoEditando as any).ConsentimentoVersao ?? 1) + ')' : '' }}. Cada aceite guarda a versão, a data, a origem e quem marcou; desfazer exige revogação registrada.</small>
              </div>
              <div v-if="form.TipoCampo === 'Referencia'" class="cf-field">
                <div class="cf-field-top"><label for="cf-entidade-ref">Cadastro de referência</label></div>
                <select id="cf-entidade-ref" v-model="form.EntidadeReferencia" :disabled="modoEdicao && !!campoEditando?.EntidadeReferencia">
                  <option value="">Escolha...</option>
                  <option v-for="e in entidadesReferencia" :key="e.valor" :value="e.valor">{{ e.label }}</option>
                </select>
                <small class="cf-field-desc">O campo mostra uma busca nesse cadastro. Depois de criado, não muda de cadastro.</small>
              </div>
              <div v-if="ehLista(form.TipoCampo) && listasOpcoes.length" class="cf-field">
                <div class="cf-field-top"><label for="cf-lista-opcoes">Origem das opções</label></div>
                <select id="cf-lista-opcoes" v-model="form.ListaOpcoesId">
                  <option :value="null">Opções próprias deste campo</option>
                  <option v-for="l in listasOpcoes" :key="l.id" :value="l.id">Lista: {{ l.nome }}</option>
                </select>
                <small class="cf-field-desc">Com uma lista de opções, mudar a lista (em "Listas de opções") atualiza todos os campos que a usam.</small>
                <ul v-if="listaEscolhida" class="cf-opcoes cf-opcoes-lista">
                  <li v-for="it in listaEscolhida.itens.filter((x) => !x.inativo)" :key="it.id">{{ it.rotulo }}</li>
                </ul>
              </div>
              <div v-if="ehLista(form.TipoCampo) && !form.ListaOpcoesId" class="cf-field">
                <div class="cf-field-top"><label>Opções da lista</label><span>{{ opcoesVisiveis.length }}</span></div>
                <ul v-if="opcoesVisiveis.length" class="cf-opcoes">
                  <li v-for="(o, i) in opcoesVisiveis" :key="o.Id ?? `nova-${i}`">
                    <input v-model="o.Rotulo" maxlength="120" :aria-label="`Opção ${i + 1}`" />
                    <button type="button" class="cf-op-btn" title="Subir" :disabled="i === 0" @click="moverOpcao(o, -1)"><i class="mdi mdi-arrow-up"></i></button>
                    <button type="button" class="cf-op-btn" title="Descer" :disabled="i === opcoesVisiveis.length - 1" @click="moverOpcao(o, 1)"><i class="mdi mdi-arrow-down"></i></button>
                    <button type="button" class="cf-op-btn perigo" title="Remover opção" @click="removerOpcao(o)"><i class="mdi mdi-close"></i></button>
                  </li>
                </ul>
                <div class="cf-op-nova">
                  <input v-model="novaOpcao" maxlength="120" placeholder="Nova opção (Enter para adicionar)" @keydown.enter.prevent="adicionarOpcao" />
                  <button type="button" class="cf-btn-formula" :disabled="!novaOpcao.trim()" @click="adicionarOpcao"><i class="mdi mdi-plus"></i> Adicionar</button>
                </div>
                <small class="cf-field-desc">Renomear uma opção atualiza os registros que já a usam. Remover tira a opção da lista para novos preenchimentos; quem já a escolheu continua vendo.</small>
              </div>
            </div>
            <button class="cf-sec-head cf-sec-cyan" @click="secoes.avancadas = !secoes.avancadas"><span>Configurações avançadas</span><i class="mdi" :class="secoes.avancadas ? 'mdi-chevron-up' : 'mdi-chevron-down'"></i></button>
            <div v-if="secoes.avancadas" class="cf-sec-body">
              <div v-if="['Texto', 'TextoLongo'].includes(form.TipoCampo)" class="cf-row2"><div class="cf-field"><label>Tam. mínimo</label><input v-model.number="form.TamanhoMinimo" type="number" min="0" placeholder="Sem limite" /></div><div class="cf-field"><label>Tam. máximo</label><input v-model.number="form.TamanhoMaximo" type="number" min="0" placeholder="Sem limite" /></div></div>
              <div v-if="['Numero', 'Duracao', 'Decimal', 'Moeda', 'Percentagem', 'Data', 'DataHora'].includes(form.TipoCampo)" class="cf-row2"><div class="cf-field"><label>{{ form.TipoCampo === 'Duracao' ? 'Mínimo (minutos)' : 'Valor mínimo' }}</label><input v-model.number="form.ValorMinimo" type="number" placeholder="Sem limite" /></div><div class="cf-field"><label>Valor máximo</label><input v-model.number="form.ValorMaximo" type="number" placeholder="Sem limite" /></div></div>
              <div v-if="form.TipoCampo === 'Texto'" class="cf-field"><label for="cf-mascara">Máscara de entrada</label><input id="cf-mascara" v-model="form.Mascara" maxlength="100" placeholder="Ex.: AAA-9999 (placa)" aria-describedby="cf-mascara-ajuda" /><small id="cf-mascara-ajuda" class="cf-field-desc">9 = dígito, A = letra, * = qualquer caractere. O resto é fixo. O valor precisa ter exatamente esse formato.</small></div>
              <div v-if="aceitaValorUnico && !form.PermiteMultiplosValores" class="cf-toggle"><div><span class="cf-tl">Valor único</span><span class="cf-td">{{ ehNativo ? 'Campos do sistema não aceitam' : calculado ? 'Campo calculado não aceita' : 'Dois registros não podem ter o mesmo valor' }}</span></div><UiSwitch aria-label="Valor único" :model-value="form.ValorUnico && !calculado" :disabled="ehNativo || calculado" @update:model-value="form.ValorUnico = $event" /></div>
              <div v-if="aceitaMultiplos && !ehNativo" class="cf-toggle"><div><span class="cf-tl">Vários valores</span><span class="cf-td">{{ calculado ? 'Campo calculado não aceita' : form.TipoCampo === 'Anexo' ? 'Aceita mais de um arquivo' : 'Uma lista de valores no mesmo campo (ex.: vários e-mails)' }}</span></div><UiSwitch aria-label="Vários valores" :model-value="form.PermiteMultiplosValores && !calculado" :disabled="calculado" @update:model-value="form.PermiteMultiplosValores = $event; if ($event) form.ValorUnico = false" /></div>
              <div v-if="form.TipoCampo === 'Anexo'" class="cf-row2">
                <div class="cf-field"><label for="cf-arq-mb">Tamanho máximo (MB)</label><input id="cf-arq-mb" v-model.number="form.ArquivoTamanhoMaximoMb" type="number" min="1" max="25" placeholder="10" /></div>
                <div class="cf-field"><label for="cf-arq-tipos">Tipos aceitos</label><input id="cf-arq-tipos" v-model="form.ArquivoTipos" maxlength="300" placeholder="Todos (ex.: pdf, docx, png)" /></div>
              </div>
              <small v-if="form.TipoCampo === 'Anexo'" class="cf-field-desc">Executáveis e scripts são sempre bloqueados. O servidor confere o conteúdo real do arquivo, não só a extensão.</small>
              <div v-if="aceitaFiltroItens" class="cf-field">
                <label>Limitar itens listados</label>
                <small class="cf-field-desc">Só os itens que atendem a todas as condições aparecem e podem ser gravados.{{ form.TipoCampo === 'Referencia' ? ' Use $campos.Apelido para um campo personalizado do item.' : '' }}</small>
                <div v-for="(c, i) in form.FiltroItens" :key="i" class="cf-cond">
                  <input v-model="c.campo" list="cf-props-item" :aria-label="`Campo da condição ${i + 1}`" placeholder="Campo" />
                  <select v-model="c.operador" :aria-label="`Operador da condição ${i + 1}`"><option v-for="o in OPERADORES_FILTRO" :key="o.valor" :value="o.valor">{{ o.rotulo }}</option></select>
                  <input v-if="c.operador !== 'Vazio' && c.operador !== 'NaoVazio'" v-model="c.valor" :aria-label="`Valor da condição ${i + 1}`" placeholder="Valor" />
                  <button type="button" class="cf-op-btn perigo" :aria-label="`Remover condição ${i + 1}`" @click="form.FiltroItens.splice(i, 1)"><i class="mdi mdi-close"></i></button>
                </div>
                <datalist id="cf-props-item"><option v-for="p in sugestoesFiltro" :key="p" :value="p" /></datalist>
                <button type="button" class="cf-btn-formula cf-btn-cond" @click="form.FiltroItens.push({ campo: '', operador: 'Igual', valor: '' })"><i class="mdi mdi-plus"></i> Nova condição</button>
                <label for="cf-filtro-formula">Fórmula do filtro</label>
                <textarea id="cf-filtro-formula" v-model="form.FormulaFiltroItens" rows="2" maxlength="4000" placeholder="Ex.: $item.ClienteId == $registro.ClienteId"></textarea>
                <small class="cf-field-desc">$item é o item da lista; $registro e $campos, o registro que está sendo editado. Verdadeiro = o item aparece.</small>
              </div>
              <div class="cf-toggle"><div><span class="cf-tl">Dado pessoal (LGPD)</span><span class="cf-td">Entra na exportação do titular, é anonimizado a pedido e o valor antigo some da auditoria para quem não é administrador</span></div><UiSwitch aria-label="Dado pessoal (LGPD)" v-model="form.DadoPessoal" /></div>
              <div v-if="form.TipoCampo === 'Booleano'" class="cf-toggle"><div><span class="cf-tl">Exibir como interruptor</span><span class="cf-td">Nos formulários, em vez de caixa de seleção</span></div><UiSwitch aria-label="Exibir como interruptor" v-model="form.ExibirComoInterruptor" /></div>
              <div v-if="aceitaCalculo" class="cf-field">
                <label>Cálculo automático (fórmula)</label>
                <small class="cf-field-desc">O sistema calcula o valor sozinho ao salvar o registro, a partir de outros campos. Ex.: comissão = <code>$registro.Valor * 0.05</code></small>
                <div v-if="form.Formula" class="cf-formula">
                  <pre class="cf-formula-codigo">{{ form.Formula }}</pre>
                  <div class="cf-formula-acoes">
                    <button type="button" class="cf-btn-formula" @click="abrirEditorFormula('Formula')"><i class="mdi mdi-pencil-outline"></i> Editar fórmula</button>
                    <button type="button" class="cf-btn-link" @click="form.Formula = ''">Remover</button>
                  </div>
                </div>
                <button v-else type="button" class="cf-btn-formula" @click="abrirEditorFormula('Formula')"><i class="mdi mdi-function-variant"></i> Configurar fórmula</button>
              </div>
              <p v-else-if="ehNativo" class="cf-field-desc">Campos nativos não têm cálculo automático. Crie um campo personalizado para calcular um valor.</p>
            </div>
            <button v-if="form.TipoCampo !== 'Booleano'" class="cf-sec-head cf-sec-orange" @click="secoes.obrigatoriedade = !secoes.obrigatoriedade"><span>Configurações de obrigatoriedade</span><i class="mdi" :class="secoes.obrigatoriedade ? 'mdi-chevron-up' : 'mdi-chevron-down'"></i></button>
            <div v-if="secoes.obrigatoriedade && form.TipoCampo !== 'Booleano'" class="cf-sec-body"><div class="cf-toggle"><div><span class="cf-tl">Obrigatório</span><span class="cf-td">{{ calculado ? 'Campo calculado: o valor vem da fórmula, não é exigido do usuário' : 'O campo deve ser preenchido para salvar' }}</span></div><UiSwitch aria-label="Obrigatório" :model-value="form.Obrigatorio && !calculado" :disabled="calculado" @update:model-value="form.Obrigatorio = $event" /></div><BlocoFormula v-if="!calculado" rotulo="Tornar obrigatório quando…" descricao="Com a regra verdadeira, o campo passa a ser exigido ao salvar o registro." exemplo="$registro.Valor > 10000" :formula="form.FormulaObrigatoriedade" @editar="abrirEditorFormula('FormulaObrigatoriedade')" @remover="form.FormulaObrigatoriedade = ''" /><QuemDoCampo v-if="!calculado" v-model="quem.obrigatorio" rotulo="Obrigatório para" todos="Todos os usuários" :usuarios="opcoesUsuarios" :equipes="opcoesEquipes" :perfis="opcoesPerfis" /></div>
            <button class="cf-sec-head cf-sec-orange" @click="secoes.edicao = !secoes.edicao"><span>Configurações de edição e bloqueio</span><i class="mdi" :class="secoes.edicao ? 'mdi-chevron-up' : 'mdi-chevron-down'"></i></button>
            <div v-if="secoes.edicao" class="cf-sec-body"><div class="cf-toggle"><div><span class="cf-tl">Somente leitura</span><span class="cf-td">{{ calculado ? 'Campo calculado: sempre somente leitura' : 'O campo não pode ser editado' }}</span></div><UiSwitch aria-label="Somente leitura" :model-value="form.SomenteLeitura || calculado" :disabled="calculado" @update:model-value="form.SomenteLeitura = $event" /></div><BlocoFormula v-if="!calculado" rotulo="Bloquear a edição quando…" descricao="Com a regra verdadeira, ninguém consegue alterar o campo naquele registro." exemplo="$status.Nome === 'Ganho'" :formula="form.FormulaSomenteLeitura" @editar="abrirEditorFormula('FormulaSomenteLeitura')" @remover="form.FormulaSomenteLeitura = ''" /><QuemDoCampo v-if="!calculado" v-model="quem.edicao" rotulo="Quem pode editar" todos="Todos que podem editar o registro" :usuarios="opcoesUsuarios" :equipes="opcoesEquipes" :perfis="opcoesPerfis" /></div>
            <button class="cf-sec-head cf-sec-orange" @click="secoes.visualizacao = !secoes.visualizacao"><span>Configurações de visualização</span><i class="mdi" :class="secoes.visualizacao ? 'mdi-chevron-up' : 'mdi-chevron-down'"></i></button>
            <div v-if="secoes.visualizacao" class="cf-sec-body"><div class="cf-toggle"><div><span class="cf-tl">Visível</span><span class="cf-td">O campo aparece nos formulários</span></div><UiSwitch aria-label="Visível" v-model="form.Visivel" /></div><BlocoFormula rotulo="Ocultar este campo quando…" descricao="Com a regra verdadeira, o campo some da tela do registro (e deixa de ser exigido)." exemplo="$etapa.Nome === 'Prospecção'" :formula="form.FormulaVisibilidade" @editar="abrirEditorFormula('FormulaVisibilidade')" @remover="form.FormulaVisibilidade = ''" /><QuemDoCampo v-if="!ehNativo" v-model="quem.visivel" rotulo="Quem pode ver" todos="Todos que veem o registro" :usuarios="opcoesUsuarios" :equipes="opcoesEquipes" :perfis="opcoesPerfis" /><p v-else class="cf-field-desc">Campos do sistema sempre aparecem para quem vê o registro. Para restringir a edição, use "Quem pode editar".</p></div>
            <button class="cf-sec-head cf-sec-cyan" @click="secoes.regras = !secoes.regras"><span>Regras pelo valor de outro campo</span><i class="mdi" :class="secoes.regras ? 'mdi-chevron-up' : 'mdi-chevron-down'"></i></button>
            <div v-if="secoes.regras" class="cf-sec-body">
              <RegrasDoCampo v-if="modoEdicao && campoEditando" :campo-id="campoEditando.Id" :entidade="campoEditando.EntidadeAlvo" />
              <p v-else class="cf-field-desc">Salve o campo primeiro para criar regras.</p>
            </div>
          </div>
        </div>
        <div class="cf-modal-foot">
          <button v-if="modoEdicao && !ehNativo" class="cf-btn-del" title="Excluir campo" aria-label="Excluir campo" @click="excluirCampo"><i class="mdi mdi-delete-outline"></i></button>
          <div style="flex:1"></div>
          <span v-if="erroCampo" class="cf-erro" role="alert">{{ erroCampo }}</span>
          <button class="cf-btn-save" :disabled="!form.Nome.trim() || salvandoCampo" @click="salvar">{{ salvandoCampo ? 'Salvando…' : 'Salvar' }}</button>
        </div>
      </div>
    </div>

    <div v-if="ordenacaoAberta" class="cf-overlay" @click.self="ordenacaoAberta = false">
      <div class="cf-modal cf-modal-ordem">
        <div class="cf-modal-head"><h3>Ordem dos campos personalizados</h3><button @click="ordenacaoAberta = false"><i class="mdi mdi-close"></i></button></div>
        <div class="cf-ordem-corpo">
          <p class="cf-field-desc">É a ordem em que os campos aparecem na aba Dados. Fórmulas são calculadas nessa ordem: um campo pode usar o resultado de outro que vem antes dele.</p>
          <p v-if="!itensOrdem.length" class="cf-field-desc">Nenhum campo personalizado nesta entidade.</p>
          <ol class="cf-ordem">
            <li v-for="(c, i) in itensOrdem" :key="c.Id">
              <span class="cf-ordem-n">{{ i + 1 }}</span>
              <span class="cf-ordem-nome">{{ c.Nome }}<i v-if="c.Formula" class="mdi mdi-function-variant" title="Calculado por fórmula"></i></span>
              <button type="button" class="cf-op-btn" title="Subir" :disabled="i === 0" @click="moverItem(i, -1)"><i class="mdi mdi-arrow-up"></i></button>
              <button type="button" class="cf-op-btn" title="Descer" :disabled="i === itensOrdem.length - 1" @click="moverItem(i, 1)"><i class="mdi mdi-arrow-down"></i></button>
            </li>
          </ol>
        </div>
        <div class="cf-modal-foot"><div style="flex:1"></div><button class="cf-btn-save" :disabled="salvandoOrdem || !itensOrdem.length" @click="salvarOrdem">{{ salvandoOrdem ? 'Salvando…' : 'Salvar ordem' }}</button></div>
      </div>
    </div>

    <EditorFormula
      v-if="formulaEditando"
      :model-value="(form as any)[formulaEditando] || ''"
      :entidade="entidadeSelecionada || 'Cliente'"
      :titulo="tituloFormula"
      :tipo-retorno="formulaEditando === 'Formula' ? 'valor' : 'booleano'"
      :tipo-campo="form.TipoCampo"
      :campo-id="campoEditando?.Id ?? null"
      @salvar="(v: string) => salvarFormula(formulaEditando!, v)"
      @fechar="fecharEditorFormula"
    />
  </div>
</template>

<style scoped>
.cf-root{display:flex;flex-direction:column;height:100%}
.cf-abas{display:flex;gap:0;border-bottom:1px solid var(--border);flex-shrink:0;padding:0 16px}
.cf-aba{padding:12px 20px;border:none;background:transparent;color:var(--text-muted);font-size:13px;font-weight:500;cursor:pointer;border-bottom:2px solid transparent;display:flex;align-items:center;gap:6px;transition:all .15s}
.cf-aba:hover{color:var(--text-primary)}
.cf-aba.ativa{color:var(--accent);border-bottom-color:var(--accent);font-weight:600}
.cf-aba .mdi{font-size:16px}
.cf-campos{display:flex;flex-direction:column;flex:1;overflow:hidden}
.cf-cards-grid{display:grid;grid-template-columns:repeat(auto-fill,minmax(200px,1fr));gap:12px;padding:16px}
.cf-card{display:flex;flex-direction:column;align-items:center;gap:8px;padding:24px 16px;border:1px solid var(--border);background:var(--bg-surface);border-radius:10px;cursor:pointer;transition:all .15s}
.cf-card:hover{border-color:var(--accent);transform:translateY(-2px);box-shadow:0 4px 12px rgba(6,182,212,.1)}
.cf-card .mdi{font-size:28px;color:var(--accent)}
.cf-card-nome{font-size:14px;font-weight:500;color:var(--text-primary)}
.cf-card-count{font-size:12px;color:var(--text-muted)}
.cf-campos-header{display:flex;align-items:center;gap:12px;flex-shrink:0;padding:12px 16px;border-bottom:1px solid var(--border)}
.cf-campos-header h3{font-size:16px;font-weight:600;color:var(--text-primary);margin:0}
.cf-btn-voltar{width:36px;height:36px;border-radius:8px;border:1px solid var(--border);background:var(--bg-surface);color:var(--text-secondary);cursor:pointer;display:flex;align-items:center;justify-content:center}
.cf-btn-voltar:hover{background:var(--bg-elevated);color:var(--text-primary)}
.cf-overlay{position:fixed;inset:0;background:rgba(0,0,0,.7);z-index:1000;display:flex;align-items:center;justify-content:center}
.cf-modal{background:var(--bg-primary);border:1px solid var(--border);border-radius:14px;width:860px;max-width:95vw;max-height:88vh;display:flex;flex-direction:column;box-shadow:0 24px 64px rgba(0,0,0,.5)}
.cf-modal-head{display:flex;align-items:center;justify-content:space-between;padding:16px 24px;border-bottom:1px solid var(--border)}
.cf-modal-head h3{font-size:16px;font-weight:600;color:var(--text-primary)}
.cf-modal-head button{background:none;border:none;color:var(--text-muted);cursor:pointer;font-size:20px}
.cf-modal-head button:hover{color:var(--text-primary)}
.cf-modal-body{display:flex;flex:1;overflow:hidden}
.cf-tipos{width:240px;border-right:1px solid var(--border);overflow-y:auto;padding:12px 8px;display:flex;flex-direction:column;gap:2px;flex-shrink:0}
.cf-tipos-title{font-size:12px;font-weight:600;color:var(--text-muted);padding:4px 12px 8px;text-transform:uppercase;letter-spacing:.5px}
.cf-tipo{display:flex;align-items:center;gap:10px;padding:10px 12px;border:none;background:transparent;color:var(--text-secondary);font-size:13px;cursor:pointer;border-radius:8px;text-align:left;transition:all .12s}
.cf-tipo:hover{background:var(--bg-elevated);color:var(--text-primary)}
.cf-tipo.active{background:var(--accent);color:#000;font-weight:600}
.cf-tipo .mdi{font-size:18px;width:22px;text-align:center}
.cf-config{flex:1;overflow-y:auto;display:flex;flex-direction:column}
.cf-sec-head{display:flex;align-items:center;justify-content:space-between;width:100%;padding:12px 20px;border:none;background:transparent;cursor:pointer;font-size:13px;font-weight:600;border-bottom:1px solid var(--border)}
.cf-sec-head:hover{background:var(--bg-elevated)}
.cf-sec-blue{color:#06b6d4}
.cf-sec-cyan{color:#06b6d4}
.cf-sec-orange{color:#f59e0b}
.cf-sec-head .mdi{font-size:18px}
.cf-sec-body{padding:16px 20px;border-bottom:1px solid var(--border);display:flex;flex-direction:column;gap:14px}
.cf-field{display:flex;flex-direction:column;gap:5px}
.cf-field label{font-size:11px;font-weight:600;color:var(--text-muted);text-transform:uppercase;letter-spacing:.3px}
.cf-field-top{display:flex;align-items:center;justify-content:space-between}
.cf-field-top span{font-size:11px;color:var(--text-muted)}
.cf-field input,.cf-field textarea,.cf-field select{background:var(--bg-surface);border:1px solid var(--border);border-radius:8px;padding:10px 12px;color:var(--text-primary);font-size:14px;outline:none;resize:none;font-family:inherit;width:100%;box-sizing:border-box}
.cf-field input:focus,.cf-field textarea:focus,.cf-field select:focus{border-color:var(--accent)}
.cf-row2{display:grid;grid-template-columns:1fr 1fr;gap:12px}
.cf-toggle{display:flex;align-items:center;justify-content:space-between;gap:12px}
.cf-tl{font-size:13px;font-weight:500;color:var(--text-primary);display:block}
.cf-td{font-size:11px;color:var(--text-muted);display:block}
.cf-modal-foot{display:flex;align-items:center;gap:10px;padding:14px 24px;border-top:1px solid var(--border)}
.cf-btn-del{width:36px;height:36px;border-radius:8px;border:1px solid rgba(239,68,68,.3);background:transparent;color:#ef4444;cursor:pointer;display:flex;align-items:center;justify-content:center;font-size:18px}
.cf-btn-del:hover{background:rgba(239,68,68,.1)}
.cf-btn-save{padding:10px 28px;border:none;border-radius:8px;background:var(--accent);color:#000;font-size:14px;font-weight:600;cursor:pointer}
.cf-btn-save:hover{background:var(--accent-hover)}
.cf-btn-save:disabled{opacity:.4;cursor:not-allowed}
.cf-btn-formula{display:flex;align-items:center;gap:8px;padding:10px 16px;border:1px solid var(--border);border-radius:8px;background:var(--bg-surface);color:var(--text-secondary);font-size:13px;cursor:pointer;width:100%}
.cf-btn-formula:hover{background:var(--bg-elevated);color:var(--accent);border-color:var(--accent)}
.cf-btn-formula .mdi{color:var(--accent)}
.cf-formula{display:flex;flex-direction:column;gap:8px}
.cf-opcoes{list-style:none;margin:0;padding:0;display:flex;flex-direction:column;gap:6px}
.cf-opcoes li{display:flex;align-items:center;gap:4px}
.cf-opcoes input,.cf-op-nova input{flex:1;padding:8px 10px;border:1px solid var(--border);border-radius:8px;background:var(--bg-surface);color:var(--text-primary);font-size:13px;font-family:inherit;outline:none}
.cf-opcoes input:focus,.cf-op-nova input:focus{border-color:var(--accent)}
.cf-op-btn{width:30px;height:30px;border:1px solid var(--border);border-radius:6px;background:var(--bg-surface);color:var(--text-muted);cursor:pointer}
.cf-op-btn:hover:not(:disabled){color:var(--accent);border-color:var(--accent)}
.cf-op-btn:disabled{opacity:.35;cursor:not-allowed}
.cf-op-btn.perigo:hover{color:var(--danger,#dc2626);border-color:var(--danger,#dc2626)}
.cf-op-nova{display:flex;gap:8px;margin-top:6px}
.cf-opcoes-lista li{font-size:13px;color:var(--text-secondary);padding:2px 0}
.cf-cond{display:flex;gap:6px;align-items:center}
.cf-cond input,.cf-cond select{flex:1;min-width:0;padding:8px 10px!important;font-size:13px!important}
.cf-btn-cond{width:auto;align-self:flex-start;padding:7px 12px;font-size:12px}
.cf-op-nova .cf-btn-formula{width:auto}
.cf-btn-ordenar{width:auto;margin-left:auto;padding:7px 12px;font-size:12px}
.cf-modal-ordem{width:520px}
.cf-ordem-corpo{padding:16px 24px;overflow-y:auto;display:flex;flex-direction:column;gap:10px}
.cf-ordem{list-style:none;margin:0;padding:0;display:flex;flex-direction:column;gap:6px}
.cf-ordem li{display:flex;align-items:center;gap:8px;padding:8px 10px;border:1px solid var(--border);border-radius:8px;background:var(--bg-surface)}
.cf-ordem-n{width:22px;text-align:center;font-size:12px;color:var(--text-muted)}
.cf-ordem-nome{flex:1;font-size:13px;color:var(--text-primary);display:flex;align-items:center;gap:6px}
.cf-ordem-nome .mdi{color:var(--accent)}
.cf-nativo{margin:0 4px 8px;padding:8px 10px;border-radius:8px;background:var(--bg-secondary);color:var(--text-secondary);font-size:12px;line-height:1.4}
.cf-tipo:disabled{opacity:.4;cursor:not-allowed}
.cf-tipo:disabled:hover{background:transparent;color:var(--text-secondary)}
.cf-formula-codigo{margin:0;padding:10px 12px;border:1px solid var(--border);border-radius:8px;background:var(--bg-secondary);color:var(--text-primary);font-family:Consolas,'Courier New',monospace;font-size:12px;white-space:pre-wrap;word-break:break-word;max-height:140px;overflow:auto}
.cf-formula-acoes{display:flex;align-items:center;gap:10px}
.cf-formula-acoes .cf-btn-formula{width:auto}
.cf-btn-link{border:0;background:none;color:var(--danger,#dc2626);font-size:12px;cursor:pointer;padding:0}
.cf-btn-link:hover{text-decoration:underline}
.cf-erro{margin-right:12px;font-size:12px;color:var(--danger,#dc2626);max-width:60%}
.cf-field-desc{font-size:11px;color:var(--text-muted);margin-top:-2px;margin-bottom:4px;display:block}
</style>
