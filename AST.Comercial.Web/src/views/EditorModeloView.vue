<script setup lang="ts">
import { ref, computed, onMounted, onBeforeUnmount, nextTick } from 'vue'
import { onBeforeRouteLeave, useRoute, useRouter } from 'vue-router'
import UiSlideOver from '@/components/ui/UiSlideOver.vue'
import { odataGet, odataPatch, odataPost, odataDelete, odataRequest, apiRequest, montarQuery } from '@/services/api'
import { useToast } from '@/composables/useToast'
import { baixarPdf } from '@/composables/usePropostaApi'

/**
 * Editor de modelo de documento: seções (páginas), cabeçalho, rodapé e margens; campos do catálogo do servidor
 * (os mesmos que o documento preenche), blocos prontos (tabela de itens, blocos, parcelas, condição) e
 * pré-visualização com uma proposta real, com os avisos do modelo.
 */
interface Secao { Id: number; Nome: string; Ordem: number; ConteudoHtml: string; ModeloDocumentoId: number }
interface CampoCatalogo { caminho: string; rotulo: string; tipo: string }
interface GrupoCatalogo { raiz: string; rotulo: string; repeticao: string | null; campos: CampoCatalogo[] }
interface Modelo {
  Id: number; Nome: string; CabecalhoHtml?: string | null; RodapeHtml?: string | null
  MargemSuperior?: number | null; MargemInferior?: number | null; MargemLateral?: number | null; QuebraEntreSecoes?: boolean
  AlturaCabecalho?: number | null; AlturaRodape?: number | null; NumerarPaginas?: boolean; Tipo?: string; FormularioId?: number | null; Padrao?: boolean; EquipesPermitidas?: number[]; FunisPermitidos?: number[]; FunisPadrao?: number[]
}

const route = useRoute()
const router = useRouter()
const toast = useToast()
const modeloId = Number(route.params.id)

const modelo = ref<Modelo | null>(null)
const secoes = ref<Secao[]>([])
/** Parte em edição: uma seção, o cabeçalho ou o rodapé. */
const parte = ref<{ tipo: 'secao'; secao: Secao } | { tipo: 'cabecalho' | 'rodape' } | null>(null)
const salvando = ref(false)
const modoFonte = ref(false)
const editorRef = ref<HTMLDivElement | null>(null)
/** Gaveta de configurações (uso, página e seções). */
const configAberta = ref(false)
// ---------- uso: equipes, funis e padrão ----------
const equipes = ref<{ Id: number; Nome: string }[]>([])
const funis = ref<{ Id: number; Nome: string }[]>([])
/** Formulários de proposta que o modelo pode usar no lugar do padrão. */
const formularios = ref<{ Id: number; Nome: string }[]>([])
async function carregarListas() {
  // Cada lista por si (uma falha não esconde a outra); o servidor limita a 100 por consulta.
  const [e, f, fo] = await Promise.allSettled([
    odataRequest<{ value: { Id: number; Nome: string }[] }>('GET', `Equipes${montarQuery({ $select: 'Id,Nome', $orderby: 'Nome', $top: 100 })}`),
    odataRequest<{ value: { Id: number; Nome: string }[] }>('GET', `Funis${montarQuery({ $select: 'Id,Nome', $orderby: 'Ordem,Nome', $top: 100 })}`),
    odataRequest<{ value: { Id: number; Nome: string }[] }>('GET', `Formularios${montarQuery({ $filter: "EntidadeAlvo eq 'Proposta'", $select: 'Id,Nome', $orderby: 'Nome', $top: 100 })}`),
  ])
  equipes.value = e.status === 'fulfilled' ? e.value.value ?? [] : []
  funis.value = f.status === 'fulfilled' ? f.value.value ?? [] : []
  formularios.value = fo.status === 'fulfilled' ? fo.value.value ?? [] : []
}
type Lista = 'EquipesPermitidas' | 'FunisPermitidos' | 'FunisPadrao'
const marcado = (lista: Lista, id: number) => (modelo.value?.[lista] ?? []).includes(id)
function alternar(lista: Lista, id: number) {
  if (!modelo.value) return
  const atual = modelo.value[lista] ?? []
  modelo.value[lista] = atual.includes(id) ? atual.filter((x) => x !== id) : [...atual, id]
  // Padrão num funil exige poder ser usado nele (quando há funis marcados).
  if (lista === 'FunisPadrao' && modelo.value.FunisPadrao?.includes(id) && (modelo.value.FunisPermitidos?.length ?? 0) > 0 && !modelo.value.FunisPermitidos!.includes(id))
    modelo.value.FunisPermitidos = [...modelo.value.FunisPermitidos!, id]
  // Tirou um funil dos permitidos: deixa de ser padrão nele (se ainda houver outros funis marcados).
  const tirouPermitido = lista === 'FunisPermitidos' && atual.includes(id)
  if (tirouPermitido && (modelo.value.FunisPermitidos ?? []).length > 0)
    modelo.value.FunisPadrao = (modelo.value.FunisPadrao ?? []).filter((x) => x !== id)
}

const abaLateral = ref<'campos' | 'blocos'>('campos')
const catalogo = ref<GrupoCatalogo[]>([])
const grupoAberto = ref<string | null>('proposta')
const busca = ref('')
const formato = ref('')
const modalSecao = ref(false)
const novaSecaoNome = ref('')

const FORMATOS = [
  { valor: '', rotulo: 'Automático' }, { valor: 'moeda', rotulo: 'Moeda (R$ 1.234,56)' }, { valor: 'extenso', rotulo: 'Por extenso' },
  { valor: 'data', rotulo: 'Data (31/12/2026)' }, { valor: 'datahora', rotulo: 'Data e hora' }, { valor: 'numero', rotulo: 'Número inteiro' },
  { valor: 'decimal', rotulo: 'Número com 2 casas' }, { valor: 'percentual', rotulo: 'Percentual' }, { valor: 'maiusculas', rotulo: 'MAIÚSCULAS' },
]

const gruposFiltrados = computed(() => {
  const termo = busca.value.trim().toLowerCase()
  if (!termo) return catalogo.value
  return catalogo.value
    .map((g) => ({ ...g, campos: g.campos.filter((c) => c.rotulo.toLowerCase().includes(termo) || c.caminho.toLowerCase().includes(termo)) }))
    .filter((g) => g.campos.length > 0)
})

const htmlAtual = computed({
  get: () => {
    const p = parte.value
    if (!p) return ''
    if (p.tipo === 'secao') return p.secao.ConteudoHtml
    return (p.tipo === 'cabecalho' ? modelo.value?.CabecalhoHtml : modelo.value?.RodapeHtml) ?? ''
  },
  set: (v: string) => {
    const p = parte.value
    if (!p) return
    if (p.tipo === 'secao') p.secao.ConteudoHtml = v
    else if (modelo.value) modelo.value[p.tipo === 'cabecalho' ? 'CabecalhoHtml' : 'RodapeHtml'] = v
  },
})

async function carregar() {
  const res = await odataGet<Modelo>('ModelosDocumento', { filter: `Id eq ${modeloId}`, top: 1 })
  modelo.value = res.value[0] ?? null
  const resS = await odataGet<Secao>('SecoesModelo', { filter: `ModeloDocumentoId eq ${modeloId}`, orderby: 'Ordem asc', top: 50 })
  secoes.value = resS.value
  if (!parte.value && secoes.value[0]) { parte.value = { tipo: 'secao', secao: secoes.value[0] }; await nextTick(); sincronizarEditor() }
  marcarSalvo()
}

async function carregarCatalogo() {
  try { catalogo.value = await apiRequest<GrupoCatalogo[]>('GET', '/api/campos-documento') } catch { catalogo.value = [] }
  // Os campos sem texto foram rotulados com o caminho antes do catálogo chegar: troca pelo rótulo.
  editorRef.value?.querySelectorAll('field').forEach((f) => {
    const caminho = f.getAttribute('path')
    if (caminho && f.textContent === `[${caminho}]`) f.textContent = `[${rotuloDoCaminho(caminho)}]`
  })
}

function guardarEditor() { if (editorRef.value && parte.value && !modoFonte.value) htmlAtual.value = editorRef.value.innerHTML }
function abrir(p: NonNullable<typeof parte.value>) { guardarEditor(); parte.value = p; modoFonte.value = false; nextTick(() => sincronizarEditor()) }
function sincronizarEditor() {
  if (!editorRef.value) return
  editorRef.value.innerHTML = htmlAtual.value
  rotularCampos()
  destacarCamposTexto()
}
function onEditorInput() { if (editorRef.value) htmlAtual.value = editorRef.value.innerHTML; destacarCamposTexto() }

/** Rótulo de um caminho do catálogo ("$cliente.Nome" → "Cliente · Nome"); sem catálogo, o próprio caminho. */
function rotuloDoCaminho(caminho: string): string {
  for (const g of catalogo.value) {
    const c = g.campos.find((x) => x.caminho.toLowerCase() === caminho.toLowerCase())
    if (c) return `${g.rotulo} · ${c.rotulo}`
  }
  return caminho
}
/** Campo sem texto (modelos importados) vira uma etiqueta com o nome do campo; o servidor troca a etiqueta inteira pelo valor. */
function rotularCampos() {
  editorRef.value?.querySelectorAll('field').forEach((f) => {
    const caminho = f.getAttribute('path')
    if (caminho && !f.textContent?.trim()) f.textContent = `[${rotuloDoCaminho(caminho)}]`
    if (!f.hasAttribute('contenteditable')) f.setAttribute('contenteditable', 'false')
  })
}

/**
 * Campos escritos como texto ($cliente.Nome) ganham destaque via CSS Custom Highlight API, que não mexe no HTML.
 * Navegador sem a API: segue sem destaque.
 */
const REGEX_CAMPO_TEXTO = /\$\p{L}[\p{L}\p{N}_]*(?:\.[\p{L}\p{N}_]+)*(?:\|[A-Za-z0-9]+)?/gu
type RegistroDestaques = { set(nome: string, h: unknown): void; delete(nome: string): void }
function destaques(): { registro: RegistroDestaques; Destaque: new (...r: Range[]) => unknown } | null {
  const registro = (globalThis.CSS as unknown as { highlights?: RegistroDestaques } | undefined)?.highlights
  const Destaque = (globalThis as unknown as { Highlight?: new (...r: Range[]) => unknown }).Highlight
  return registro && Destaque ? { registro, Destaque } : null
}
/** Estilo do destaque injetado em tempo de execução (o minificador de CSS do build ainda não aceita ::highlight). */
function garantirEstiloDestaque() {
  if (document.getElementById('estilo-campo-texto')) return
  const s = document.createElement('style')
  s.id = 'estilo-campo-texto'
  s.textContent = '::highlight(campo-texto){background-color:#fff3cd;color:#8a5a00}'
  document.head.appendChild(s)
}
function destacarCamposTexto() {
  const api = destaques()
  const raiz = editorRef.value
  if (!api) return
  garantirEstiloDestaque()
  if (!raiz || modoFonte.value) { api.registro.delete('campo-texto'); return }
  const faixas: Range[] = []
  const percurso = document.createTreeWalker(raiz, NodeFilter.SHOW_TEXT)
  for (let n = percurso.nextNode(); n; n = percurso.nextNode()) {
    if (n.parentElement?.closest('field')) continue
    for (const m of (n.nodeValue ?? '').matchAll(REGEX_CAMPO_TEXTO)) {
      const r = document.createRange()
      r.setStart(n, m.index ?? 0)
      r.setEnd(n, (m.index ?? 0) + m[0].length)
      faixas.push(r)
    }
  }
  api.registro.set('campo-texto', new api.Destaque(...faixas))
}
onBeforeUnmount(() => destaques()?.registro.delete('campo-texto'))
const ehAtiva = (tipo: string, id?: number) => parte.value?.tipo === tipo && (id === undefined || (parte.value.tipo === 'secao' && parte.value.secao.Id === id))

function toggleFonte() {
  if (modoFonte.value) { modoFonte.value = false; nextTick(() => sincronizarEditor()) }
  else { guardarEditor(); modoFonte.value = true; destacarCamposTexto() }
}

function inserirHtml(html: string) {
  if (!parte.value) { toast.warning('Escolha uma seção para inserir.'); return }
  if (modoFonte.value) { htmlAtual.value += html; return }
  editorRef.value?.focus()
  document.execCommand('insertHTML', false, html)
  onEditorInput()
}

const escapar = (s: string) => s.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;')

/** Campo como etiqueta não editável; o servidor lê path e format. */
function campoHtml(c: CampoCatalogo, grupo: string, fmt = formato.value) {
  const f = fmt ? ` format="${fmt}"` : ''
  return `<field path="${escapar(c.caminho)}"${f} contenteditable="false">[${escapar(grupo)} · ${escapar(c.rotulo)}]</field>&nbsp;`
}
function inserirCampo(c: CampoCatalogo, g: GrupoCatalogo) { inserirHtml(campoHtml(c, g.rotulo)) }

const c = (caminho: string, rotulo: string, grupo: string, fmt = '') => campoHtml({ caminho, rotulo, tipo: '' }, grupo, fmt)
const BLOCOS = [
  {
    nome: 'Tabela de itens', icone: 'mdi-table', dica: 'Uma linha por item da proposta, com subtotal e total.',
    html: () => `<table style="width:100%;border-collapse:collapse" border="1" cellpadding="6"><thead><tr><th>Produto</th><th>Qtd.</th><th>Preço unit.</th><th>Desc.</th><th>Total</th></tr></thead>`
      + `<tbody><tr data-each="itens"><td>${c('$item.ProdutoNome', 'Produto', 'Item')}</td><td>${c('$item.Quantidade', 'Quantidade', 'Item')}</td><td>${c('$item.PrecoUnitario', 'Preço unitário', 'Item')}</td><td>${c('$item.Desconto', 'Desconto', 'Item')}</td><td>${c('$item.Total', 'Total', 'Item')}</td></tr></tbody>`
      + `<tfoot><tr><td colspan="4"><b>Total</b></td><td><b>${c('$proposta.Valor', 'Valor total', 'Proposta')}</b></td></tr></tfoot></table><p></p>`,
  },
  {
    nome: 'Itens por bloco', icone: 'mdi-view-split-horizontal', dica: 'Um título e uma tabela para cada bloco de produtos, com o subtotal do bloco.',
    html: () => `<div data-each="blocos"><h3>${c('$bloco.Nome', 'Nome do bloco', 'Bloco')}</h3><table style="width:100%;border-collapse:collapse" border="1" cellpadding="6"><tbody>`
      + `<tr data-each="itens"><td>${c('$item.ProdutoNome', 'Produto', 'Item')}</td><td>${c('$item.Quantidade', 'Quantidade', 'Item')}</td><td>${c('$item.Total', 'Total', 'Item')}</td></tr>`
      + `<tr><td colspan="2"><b>Subtotal</b></td><td><b>${c('$bloco.Subtotal', 'Subtotal', 'Bloco')}</b></td></tr></tbody></table></div><p></p>`,
  },
  {
    nome: 'Parcelas', icone: 'mdi-calendar-month-outline', dica: 'Uma linha por parcela.',
    html: () => `<table style="width:100%;border-collapse:collapse" border="1" cellpadding="6"><thead><tr><th>Parcela</th><th>Vencimento</th><th>Valor</th></tr></thead>`
      + `<tbody><tr data-each="parcelas"><td>${c('$parcela.Numero', 'Número', 'Parcela')}</td><td>${c('$parcela.DataVencimento', 'Vencimento', 'Parcela')}</td><td>${c('$parcela.Valor', 'Valor', 'Parcela')}</td></tr></tbody></table><p></p>`,
  },
  {
    nome: 'Valor por extenso', icone: 'mdi-alphabetical-variant', dica: 'Total da proposta em reais por extenso.',
    html: () => `${c('$proposta.Valor', 'Valor total', 'Proposta')} (${c('$proposta.Valor', 'Valor por extenso', 'Proposta', 'extenso')})`,
  },
  {
    nome: 'Mostrar só se houver desconto', icone: 'mdi-eye-check-outline', dica: 'Exemplo de condição. Edite a condição no código fonte (data-if).',
    html: () => `<div data-if="$proposta.Desconto > 0"><p>Desconto concedido: ${c('$proposta.Desconto', 'Desconto', 'Proposta')}</p></div><p></p>`,
  },
  { nome: 'Data de hoje', icone: 'mdi-calendar-today', dica: 'Data em que o documento é gerado.', html: () => c('$hoje', 'Data de hoje', 'Data') },
  { nome: 'Quebra de página', icone: 'mdi-format-page-break', dica: 'Começa uma página nova na impressão e no PDF.', html: () => '<div style="break-after:page;page-break-after:always"></div><p></p>' },
]

function execCmd(cmd: string, val?: string) { document.execCommand(cmd, false, val); editorRef.value?.focus(); onEditorInput() }

async function salvarTudo(avisar = true) {
  guardarEditor()
  salvando.value = true
  try {
    for (const s of secoes.value) await odataPatch('SecoesModelo', s.Id, { ConteudoHtml: s.ConteudoHtml })
    if (modelo.value) {
      const m = modelo.value
      await odataPatch('ModelosDocumento', modeloId, {
        CabecalhoHtml: m.CabecalhoHtml || null, RodapeHtml: m.RodapeHtml || null,
        MargemSuperior: numeroOuNulo(m.MargemSuperior), MargemInferior: numeroOuNulo(m.MargemInferior), MargemLateral: numeroOuNulo(m.MargemLateral),
        QuebraEntreSecoes: m.QuebraEntreSecoes !== false,
        AlturaCabecalho: numeroOuNulo(m.AlturaCabecalho), AlturaRodape: numeroOuNulo(m.AlturaRodape), NumerarPaginas: m.NumerarPaginas !== false,
        Tipo: m.Tipo === 'Documento' ? 'Documento' : 'Proposta', FormularioId: m.FormularioId || null,
        Padrao: !!m.Padrao, EquipesPermitidas: m.EquipesPermitidas ?? [], FunisPermitidos: m.FunisPermitidos ?? [], FunisPadrao: m.FunisPadrao ?? [],
      } as Partial<Modelo>)
    }
    marcarSalvo()
    if (avisar) toast.success('Modelo salvo.')
    return true
  } catch (e) {
    toast.error(e instanceof Error ? e.message : 'Não foi possível salvar o modelo.')
    return false
  } finally { salvando.value = false }
}
const numeroOuNulo = (v: unknown) => (v === '' || v === null || v === undefined || Number.isNaN(Number(v)) ? null : Math.max(0, Math.min(60, Number(v))))

/** Margens do modelo na folha do editor (padrão 15 mm, como no documento). */
const estiloFolha = computed(() => {
  const mm = (v: number | null | undefined) => `${v === null || v === undefined || Number.isNaN(Number(v)) ? 15 : Number(v)}mm`
  const m = modelo.value
  return { padding: `${mm(m?.MargemSuperior)} ${mm(m?.MargemLateral)} ${mm(m?.MargemInferior)}` }
})

// ---------- alterações não salvas ----------
const fotografia = ref('')
const estadoAtual = () => JSON.stringify({ s: secoes.value.map((s) => [s.Id, s.ConteudoHtml]), m: modelo.value })
function marcarSalvo() { fotografia.value = estadoAtual() }
const alterado = computed(() => !!fotografia.value && estadoAtual() !== fotografia.value)
onBeforeRouteLeave(() => !alterado.value || confirm('Há alterações não salvas no modelo. Sair mesmo assim?'))
function avisarAoFechar(e: BeforeUnloadEvent) { if (alterado.value) { e.preventDefault(); e.returnValue = '' } }
window.addEventListener('beforeunload', avisarAoFechar)
onBeforeUnmount(() => window.removeEventListener('beforeunload', avisarAoFechar))

// ---------- seções: renomear e ordenar ----------
async function renomearSecao(s: Secao, nome: string) {
  const novo = nome.trim()
  if (!novo || novo === s.Nome) return
  try { await odataPatch('SecoesModelo', s.Id, { Nome: novo }); s.Nome = novo }
  catch (e) { toast.error(e instanceof Error ? e.message : 'Não foi possível renomear a seção.') }
}
async function moverSecao(i: number, direcao: -1 | 1) {
  const j = i + direcao
  const lista = [...secoes.value]
  if (j < 0 || j >= lista.length) return
  ;[lista[i], lista[j]] = [lista[j]!, lista[i]!]
  lista.forEach((s, k) => { s.Ordem = k })
  secoes.value = lista
  try { await Promise.all([lista[i]!, lista[j]!].map((s) => odataPatch('SecoesModelo', s.Id, { Ordem: s.Ordem }))) }
  catch (e) { toast.error(e instanceof Error ? e.message : 'Não foi possível mudar a ordem.') }
}

async function criarSecao() {
  if (!novaSecaoNome.value.trim()) return
  await odataPost('SecoesModelo', { Nome: novaSecaoNome.value, Ordem: secoes.value.length, ConteudoHtml: '<p></p>', ModeloDocumentoId: modeloId })
  modalSecao.value = false; novaSecaoNome.value = ''; await carregar()
}
async function excluirSecao(s: Secao) {
  if (!confirm(`Excluir "${s.Nome}"?`)) return
  await odataDelete('SecoesModelo', s.Id)
  if (parte.value?.tipo === 'secao' && parte.value.secao.Id === s.Id) parte.value = null
  await carregar()
}
function voltar() { router.push({ name: 'admin-painel', params: { painel: 'modelos-documentos' } }) }

// ---------- pré-visualização com uma proposta ----------
const previaAberta = ref(false)
const propostas = ref<{ Id: number; Titulo: string | null; Numero: number | null; Prefixo: string | null; Revisao: number | null }[]>([])
const propostaPrevia = ref<number | null>(null)
const previaHtml = ref('')
const previaAvisos = ref<string[]>([])
const previaCarregando = ref(false)

async function abrirPrevia() {
  if (!(await salvarTudo(false))) return
  previaAberta.value = true
  if (!propostas.value.length) {
    try {
      const r = await odataRequest<{ value: typeof propostas.value }>('GET', `Propostas${montarQuery({ $select: 'Id,Titulo,Numero,Prefixo,Revisao', $filter: 'IsTemplate eq false and UltimaRevisao eq true', $orderby: 'CriadoEm desc', $top: 30 })}`)
      propostas.value = r.value ?? []
      propostaPrevia.value ??= propostas.value[0]?.Id ?? null
    } catch { propostas.value = [] }
  }
  await renderizarPrevia()
}
async function renderizarPrevia() {
  previaHtml.value = ''; previaAvisos.value = []
  if (!propostaPrevia.value) return
  previaCarregando.value = true
  try {
    const r = await odataRequest<{ html: string | null; avisos: string[] }>('POST', `Propostas(${propostaPrevia.value})/RenderizarDocumento`, { modeloId })
    previaHtml.value = r.html ?? ''; previaAvisos.value = r.avisos ?? []
  } catch (e) {
    toast.error(e instanceof Error ? e.message : 'Não foi possível pré-visualizar.')
  } finally { previaCarregando.value = false }
}
const baixandoPdf = ref(false)
async function baixarPdfTeste() {
  if (!propostaPrevia.value) return
  baixandoPdf.value = true
  try { await baixarPdf(`/odata/Propostas(${propostaPrevia.value})/Pdf?modeloId=${modeloId}`) }
  catch (e) { toast.error(e instanceof Error ? e.message : 'Não foi possível gerar o PDF.') }
  finally { baixandoPdf.value = false }
}
const codigo = (p: { Id: number; Numero: number | null; Prefixo: string | null; Revisao: number | null }) => `${p.Prefixo || 'PRO'}-${p.Numero ?? p.Id}-${p.Revisao ?? 1}`

onMounted(async () => { await carregar(); await Promise.all([carregarCatalogo(), carregarListas()]) })
</script>

<template>
<div class="em-root">
  <div class="em-header">
    <button class="em-back" aria-label="Voltar" @click="voltar"><i aria-hidden="true" class="mdi mdi-arrow-left"></i></button>
    <span class="em-titulo">{{ modelo?.Nome }}</span>
    <div style="flex:1"></div>
    <span v-if="alterado" class="em-alterado" role="status"><i class="mdi mdi-circle-medium" aria-hidden="true"></i> Alterações não salvas</span>
    <button class="em-btn-sec" :class="{ ativo: configAberta }" title="Uso (equipes, funis, padrão), página e seções" @click="configAberta = true"><i class="mdi mdi-cog-outline" aria-hidden="true"></i> Configurações</button>
    <button class="em-btn-sec" :disabled="salvando" title="Salva e monta o modelo com uma proposta real" @click="abrirPrevia"><i class="mdi mdi-eye-outline" aria-hidden="true"></i> Pré-visualizar</button>
    <button class="em-btn-save" :disabled="salvando" @click="salvarTudo()"><i class="mdi mdi-content-save" aria-hidden="true"></i> Salvar</button>
  </div>
  <UiSlideOver v-model="configAberta" titulo="Configurações do modelo" largura="460px">
  <div class="em-config">
  <div v-if="modelo" class="em-uso" role="group" aria-label="Uso do modelo">
    <h4>Uso</h4>
    <label class="em-linha">Tipo do modelo
      <select :value="modelo.Tipo === 'Documento' ? 'Documento' : 'Proposta'" @change="modelo.Tipo = ($event.target as HTMLSelectElement).value">
        <option value="Proposta">Proposta</option>
        <option value="Documento">Documento</option>
      </select>
    </label>
    <label class="em-linha">Formulário da proposta
      <select :value="modelo.FormularioId ?? ''" @change="modelo.FormularioId = Number(($event.target as HTMLSelectElement).value) || null">
        <option value="">Padrão da empresa</option>
        <option v-for="f in formularios" :key="f.Id" :value="f.Id">{{ f.Nome }}</option>
      </select>
    </label>
    <p class="em-dica">Com formulário, a proposta que usa este modelo mostra os campos, as seções e os obrigatórios dele.</p>
    <label class="em-check"><input :checked="!!modelo.Padrao" type="checkbox" @change="modelo.Padrao = ($event.target as HTMLInputElement).checked" /> Modelo padrão da empresa</label>
    <fieldset>
      <legend>Equipes que usam <small>(nenhuma marcada = todos)</small></legend>
      <label v-for="e in equipes" :key="e.Id" class="em-check"><input type="checkbox" :checked="marcado('EquipesPermitidas', e.Id)" @change="alternar('EquipesPermitidas', e.Id)" /> {{ e.Nome }}</label>
      <span v-if="!equipes.length" class="em-dica">Nenhuma equipe cadastrada. <RouterLink :to="{ name: 'admin-painel', params: { painel: 'equipes' } }">Criar equipes</RouterLink></span>
    </fieldset>
    <fieldset>
      <legend>Funis em que pode ser usado <small>(nenhum = todos)</small></legend>
      <label v-for="f in funis" :key="f.Id" class="em-check"><input type="checkbox" :checked="marcado('FunisPermitidos', f.Id)" @change="alternar('FunisPermitidos', f.Id)" /> {{ f.Nome }}</label>
    </fieldset>
    <fieldset>
      <legend>Padrão nos funis <small>(vale antes do padrão da empresa)</small></legend>
      <label v-for="f in funis" :key="f.Id" class="em-check"><input type="checkbox" :checked="marcado('FunisPadrao', f.Id)" @change="alternar('FunisPadrao', f.Id)" :aria-label="`Padrão no funil ${f.Nome}`" /> {{ f.Nome }}</label>
    </fieldset>
    <p class="em-dica">Marcar este modelo como padrão (da empresa ou de um funil) tira a marca dos outros. O administrador vê todos os modelos.</p>
  </div>
  <div v-if="modelo" class="em-pagina" role="group" aria-label="Configuração da página">
    <h4>Página</h4>
    <span>Margens (mm):</span>
    <label>Superior <input v-model.number="modelo.MargemSuperior" type="number" min="0" max="60" placeholder="15" /></label>
    <label>Inferior <input v-model.number="modelo.MargemInferior" type="number" min="0" max="60" placeholder="15" /></label>
    <label>Laterais <input v-model.number="modelo.MargemLateral" type="number" min="0" max="60" placeholder="15" /></label>
    <label class="em-check"><input v-model="modelo.QuebraEntreSecoes" type="checkbox" /> Cada seção começa em página nova</label>
    <span title="O cabeçalho e o rodapé se repetem em toda página do PDF, dentro destas alturas">No PDF (mm):</span>
    <label>Cabeçalho <input v-model.number="modelo.AlturaCabecalho" type="number" min="0" max="60" placeholder="20" aria-label="Altura do cabeçalho no PDF" /></label>
    <label>Rodapé <input v-model.number="modelo.AlturaRodape" type="number" min="0" max="60" placeholder="15" aria-label="Altura do rodapé no PDF" /></label>
    <label class="em-check"><input :checked="modelo.NumerarPaginas !== false" type="checkbox" @change="modelo.NumerarPaginas = ($event.target as HTMLInputElement).checked" /> Numerar páginas</label>
  </div>
  <div class="em-secoes-cfg" role="group" aria-label="Seções do modelo">
    <h4>Seções</h4>
    <p class="em-dica">Renomeie e mude a ordem; vale na hora.</p>
    <ol>
      <li v-for="(s, i) in secoes" :key="s.Id">
        <input :value="s.Nome" maxlength="200" :aria-label="`Nome da seção ${i + 1}`" @change="renomearSecao(s, ($event.target as HTMLInputElement).value)" />
        <button type="button" :disabled="i === 0" :aria-label="`Subir ${s.Nome}`" title="Subir" @click="moverSecao(i, -1)"><i class="mdi mdi-arrow-up" aria-hidden="true"></i></button>
        <button type="button" :disabled="i === secoes.length - 1" :aria-label="`Descer ${s.Nome}`" title="Descer" @click="moverSecao(i, 1)"><i class="mdi mdi-arrow-down" aria-hidden="true"></i></button>
      </li>
    </ol>
  </div>
  <p class="em-dica">As mudanças de uso e de página valem depois de <strong>Salvar</strong>.</p>
  </div>
  <template #rodape><button class="em-btn-sec" @click="configAberta = false">Concluir</button></template>
  </UiSlideOver>
  <div class="em-toolbar">
    <button title="Negrito" aria-label="Negrito" @click="execCmd('bold')"><i aria-hidden="true" class="mdi mdi-format-bold"></i></button>
    <button title="Itálico" aria-label="Itálico" @click="execCmd('italic')"><i aria-hidden="true" class="mdi mdi-format-italic"></i></button>
    <button title="Sublinhado" aria-label="Sublinhado" @click="execCmd('underline')"><i aria-hidden="true" class="mdi mdi-format-underline"></i></button>
    <button title="Tachado" aria-label="Tachado" @click="execCmd('strikethrough')"><i aria-hidden="true" class="mdi mdi-format-strikethrough"></i></button>
    <span class="em-sep"></span>
    <button title="Alinhar à esquerda" aria-label="Alinhar à esquerda" @click="execCmd('justifyLeft')"><i aria-hidden="true" class="mdi mdi-format-align-left"></i></button>
    <button title="Centralizar" aria-label="Centralizar" @click="execCmd('justifyCenter')"><i aria-hidden="true" class="mdi mdi-format-align-center"></i></button>
    <button title="Alinhar à direita" aria-label="Alinhar à direita" @click="execCmd('justifyRight')"><i aria-hidden="true" class="mdi mdi-format-align-right"></i></button>
    <span class="em-sep"></span>
    <button title="Lista com marcadores" aria-label="Lista com marcadores" @click="execCmd('insertUnorderedList')"><i aria-hidden="true" class="mdi mdi-format-list-bulleted"></i></button>
    <button title="Lista numerada" aria-label="Lista numerada" @click="execCmd('insertOrderedList')"><i aria-hidden="true" class="mdi mdi-format-list-numbered"></i></button>
    <span class="em-sep"></span>
    <button title="Linha horizontal" aria-label="Linha horizontal" @click="execCmd('insertHorizontalRule')"><i aria-hidden="true" class="mdi mdi-minus"></i></button>
    <button title="Tabela" aria-label="Inserir tabela" @click="execCmd('insertHTML','&lt;table border=1 cellpadding=5 style=width:100%&gt;&lt;tr&gt;&lt;td&gt;&lt;/td&gt;&lt;td&gt;&lt;/td&gt;&lt;/tr&gt;&lt;/table&gt;')"><i aria-hidden="true" class="mdi mdi-table"></i></button>
    <span class="em-sep"></span>
    <button class="em-tb-texto" :class="{ativo:modoFonte}" @click="toggleFonte"><i aria-hidden="true" class="mdi mdi-code-tags"></i> Código fonte</button>
  </div>
  <div class="em-tabs" role="tablist" aria-label="Partes do modelo">
    <button class="em-tab" :class="{ativo:ehAtiva('cabecalho')}" @click="abrir({ tipo: 'cabecalho' })"><i aria-hidden="true" class="mdi mdi-page-layout-header"></i> Cabeçalho</button>
    <button v-for="s in secoes" :key="s.Id" class="em-tab" :class="{ativo:ehAtiva('secao', s.Id)}" @click="abrir({ tipo: 'secao', secao: s })">{{s.Nome}}<i class="mdi mdi-close em-tab-x" :aria-label="`Excluir ${s.Nome}`" @click.stop="excluirSecao(s)"></i></button>
    <button class="em-tab" :class="{ativo:ehAtiva('rodape')}" @click="abrir({ tipo: 'rodape' })"><i aria-hidden="true" class="mdi mdi-page-layout-footer"></i> Rodapé</button>
    <button class="em-tab em-tab-new" @click="modalSecao=true"><i aria-hidden="true" class="mdi mdi-plus"></i> Nova seção</button>
  </div>
  <div class="em-body">
    <aside class="em-sidebar">
      <div class="em-sidebar-tabs"><button :class="{ativo:abaLateral==='campos'}" @click="abaLateral='campos'">Campos</button><button :class="{ativo:abaLateral==='blocos'}" @click="abaLateral='blocos'">Blocos</button></div>
      <div v-if="abaLateral==='campos'" class="em-entities">
        <div class="em-filtros">
          <input v-model="busca" type="search" placeholder="Buscar campo..." aria-label="Buscar campo" />
          <select v-model="formato" aria-label="Formato ao inserir"><option v-for="f in FORMATOS" :key="f.valor" :value="f.valor">{{ f.rotulo }}</option></select>
        </div>
        <div v-for="g in gruposFiltrados" :key="g.raiz" class="em-ent">
          <button class="em-ent-head" @click="grupoAberto=grupoAberto===g.raiz?null:g.raiz"><span>{{ g.rotulo }}</span><i aria-hidden="true" class="mdi" :class="grupoAberto===g.raiz||busca?'mdi-chevron-down':'mdi-chevron-right'"></i></button>
          <div v-if="grupoAberto===g.raiz||busca" class="em-campos">
            <p v-if="g.repeticao" class="em-dica">Use dentro de uma repetição de {{ g.repeticao }} (aba Blocos).</p>
            <button v-for="c2 in g.campos" :key="c2.caminho" class="em-campo" :title="c2.caminho" @click="inserirCampo(c2, g)">{{ c2.rotulo }}</button>
          </div>
        </div>
      </div>
      <div v-else class="em-blocos">
        <button v-for="b in BLOCOS" :key="b.nome" class="em-bloco" :title="b.dica" @click="inserirHtml(b.html())"><i aria-hidden="true" class="mdi" :class="b.icone"></i> {{ b.nome }}</button>
        <p class="em-dica">Repetições (data-each) e condições (data-if) aparecem com borda tracejada. A condição usa a mesma linguagem das fórmulas, por exemplo <code>$proposta.Valor &gt; 10000</code>.</p>
      </div>
    </aside>
    <div class="em-main">
      <div v-if="!parte" class="em-placeholder"><p>Selecione ou crie uma seção</p></div>
      <template v-else>
        <!-- Folha com a largura do A4 e as margens do modelo, para ver o documento como vai sair. -->
        <div v-show="!modoFonte" class="em-mesa">
          <div ref="editorRef" class="em-wysiwyg" :class="{ faixa: parte.tipo !== 'secao' }" :style="estiloFolha" contenteditable="true"
            :aria-label="parte.tipo === 'secao' ? `Conteúdo da seção ${parte.secao.Nome}` : parte.tipo === 'cabecalho' ? 'Cabeçalho' : 'Rodapé'" @input="onEditorInput"></div>
        </div>
        <textarea v-show="modoFonte" v-model="htmlAtual" class="em-code" aria-label="Código fonte"></textarea>
      </template>
    </div>
  </div>
  <div v-if="modalSecao" class="em-overlay" @click.self="modalSecao=false"><div class="em-modal"><h3>Nova Seção</h3><input v-model="novaSecaoNome" placeholder="Nome" @keyup.enter="criarSecao"/><button :disabled="!novaSecaoNome.trim()" @click="criarSecao">Criar</button></div></div>
  <div v-if="previaAberta" class="em-overlay" @click.self="previaAberta=false">
    <div class="em-previa" role="dialog" aria-label="Pré-visualização do modelo">
      <div class="em-previa-barra">
        <label>Proposta
          <select v-model="propostaPrevia" aria-label="Proposta da pré-visualização" @change="renderizarPrevia">
            <option v-for="p in propostas" :key="p.Id" :value="p.Id">{{ codigo(p) }} · {{ p.Titulo || 'Sem título' }}</option>
          </select>
        </label>
        <div style="flex:1"></div>
        <button class="em-btn-sec" :disabled="!propostaPrevia || baixandoPdf" title="PDF com este modelo e a proposta escolhida (não grava nada)" @click="baixarPdfTeste">
          <i class="mdi mdi-file-pdf-box" aria-hidden="true"></i> {{ baixandoPdf ? 'Gerando...' : 'Baixar PDF de teste' }}
        </button>
        <button class="em-btn-sec" @click="previaAberta=false">Fechar</button>
      </div>
      <p v-if="!propostas.length" class="em-dica">Crie uma proposta para pré-visualizar o modelo.</p>
      <details v-if="previaAvisos.length" class="em-avisos" open>
        <summary>{{ previaAvisos.length === 1 ? '1 aviso' : `${previaAvisos.length} avisos` }}</summary>
        <ul><li v-for="a in previaAvisos" :key="a">{{ a }}</li></ul>
      </details>
      <p v-if="previaCarregando" class="em-dica">Montando...</p>
      <iframe v-else-if="previaHtml" class="em-previa-frame" sandbox="" :srcdoc="previaHtml" title="Pré-visualização do modelo"></iframe>
    </div>
  </div>
</div>
</template>

<style scoped>
.em-root{display:flex;flex-direction:column;height:100vh;overflow:hidden;background:var(--bg-primary)}
.em-header{display:flex;align-items:center;gap:10px;padding:8px 16px;border-bottom:1px solid var(--border);flex-shrink:0;background:var(--bg-secondary)}
.em-titulo{font-size:14px;font-weight:600;color:var(--text-primary)}
.em-back{width:30px;height:30px;border-radius:6px;border:1px solid var(--border);background:var(--bg-surface);color:var(--text-secondary);cursor:pointer;display:flex;align-items:center;justify-content:center}.em-back:hover{background:var(--bg-elevated)}
.em-btn-save{display:flex;align-items:center;gap:4px;padding:6px 14px;border:none;border-radius:6px;background:var(--accent);color:#000;font-size:12px;font-weight:600;cursor:pointer}.em-btn-save:disabled{opacity:.4}
.em-msg{font-size:11px;color:var(--accent)}
.em-toolbar{display:flex;align-items:center;gap:1px;padding:4px 12px;border-bottom:1px solid var(--border);flex-shrink:0}
.em-toolbar button{width:28px;height:26px;border:none;background:transparent;color:var(--text-secondary);cursor:pointer;border-radius:4px;display:flex;align-items:center;justify-content:center;font-size:14px}.em-toolbar button:hover{background:var(--bg-elevated);color:var(--text-primary)}.em-toolbar button.ativo{background:var(--accent);color:#000}
.em-toolbar button.em-tb-texto{width:auto;gap:4px;padding:0 8px;white-space:nowrap;font-size:12px}
.em-sep{width:1px;height:18px;background:var(--border);margin:0 4px}
.em-tabs{display:flex;gap:0;border-bottom:1px solid var(--border);padding:0 12px;flex-shrink:0;overflow-x:auto}
.em-tab{display:flex;align-items:center;gap:4px;padding:7px 12px;border:none;background:transparent;color:var(--text-muted);font-size:12px;cursor:pointer;border-bottom:2px solid transparent;white-space:nowrap}.em-tab:hover{color:var(--text-primary)}.em-tab.ativo{color:var(--accent);border-bottom-color:var(--accent);font-weight:600}
.em-tab-new{color:var(--accent)}
.em-tab-x{font-size:10px;opacity:0}.em-tab:hover .em-tab-x{opacity:1}
.em-body{display:flex;flex:1;overflow:hidden}
.em-sidebar{width:180px;border-right:1px solid var(--border);display:flex;flex-direction:column;overflow:hidden;background:var(--bg-secondary)}
.em-sidebar-tabs{display:flex;border-bottom:1px solid var(--border)}
.em-sidebar-tabs button{flex:1;padding:7px;border:none;background:transparent;color:var(--text-muted);font-size:12px;cursor:pointer;border-bottom:2px solid transparent}.em-sidebar-tabs button.ativo{color:var(--accent);border-bottom-color:var(--accent);font-weight:600}
.em-entities{flex:1;overflow-y:auto}
.em-ent{border-bottom:1px solid var(--border)}
.em-ent-head{display:flex;align-items:center;justify-content:space-between;width:100%;padding:7px 10px;border:none;background:transparent;cursor:pointer;font-size:12px;font-weight:500;color:var(--text-primary)}.em-ent-head:hover{background:var(--bg-elevated)}.em-ent-head .mdi{font-size:13px;color:var(--text-muted)}
.em-campos{padding:2px 6px 6px}
.em-campo{display:block;width:100%;text-align:left;padding:3px 8px;border:none;background:transparent;color:var(--text-secondary);font-size:12px;cursor:pointer;border-radius:3px}.em-campo:hover{background:var(--bg-elevated);color:var(--accent)}
.em-blocos-info{padding:20px;text-align:center;color:var(--text-muted);font-size:10px}
.em-main{flex:1;display:flex;flex-direction:column;overflow:hidden}
.em-placeholder{flex:1;display:flex;align-items:center;justify-content:center;color:var(--text-muted);font-size:13px}
.em-mesa{flex:1;overflow:auto;background:#d9dde3;padding:24px}
.em-wysiwyg{box-sizing:border-box;max-width:210mm;min-height:297mm;margin:0 auto;background:#fff;color:#222;font-family:Arial,Helvetica,sans-serif;font-size:14px;line-height:1.45;outline:none;box-shadow:0 2px 10px rgba(0,0,0,.18)}
.em-wysiwyg.faixa{min-height:60mm}
.em-wysiwyg:focus{outline:none}
.em-wysiwyg :deep(field){display:inline-block;background:#e8f5e9;color:#2e7d32;padding:2px 8px;border-radius:4px;font-size:12px;font-weight:500;border:1px solid #a5d6a7;cursor:default;user-select:none;margin:0 2px;vertical-align:baseline}
.em-wysiwyg :deep(table){border-collapse:collapse;width:100%}
.em-wysiwyg :deep(td),.em-wysiwyg :deep(th){border:1px solid #ccc;padding:5px 8px}
.em-wysiwyg :deep(img){max-width:100%;height:auto}
.em-code{flex:1;resize:none;background:#1e1e1e;border:none;padding:16px;color:#d4d4d4;font-family:'JetBrains Mono',monospace;font-size:11px;line-height:1.6;outline:none;overflow:auto}
.em-overlay{position:fixed;inset:0;background:rgba(0,0,0,.7);z-index:1000;display:flex;align-items:center;justify-content:center}
.em-modal{background:var(--bg-primary);border:1px solid var(--border);border-radius:10px;padding:20px;width:320px;display:flex;flex-direction:column;gap:12px}
.em-modal h3{font-size:14px;font-weight:600;color:var(--text-primary);margin:0}
.em-modal input{background:var(--bg-surface);border:1px solid var(--border);border-radius:6px;padding:8px 10px;color:var(--text-primary);font-size:13px;outline:none}.em-modal input:focus{border-color:var(--accent)}
.em-modal button{padding:8px;border:none;border-radius:6px;background:var(--accent);color:#000;font-weight:600;font-size:12px;cursor:pointer}.em-modal button:disabled{opacity:.4}
.em-config{display:flex;flex-direction:column;gap:22px}
.em-config h4{margin:0 0 4px;font-size:13px;font-weight:600;color:var(--text-primary);flex-basis:100%}
.em-config .em-dica{margin:0}
.em-secoes-cfg ol{margin:6px 0 0;padding-left:20px;display:flex;flex-direction:column;gap:6px}
.em-secoes-cfg li{display:flex;gap:4px;align-items:center}
.em-secoes-cfg input{flex:1;min-width:0;padding:6px 8px;background:var(--bg-primary);border:1px solid var(--border);border-radius:6px;color:var(--text-primary);font-size:13px}
.em-secoes-cfg button{width:28px;height:28px;border:1px solid var(--border);border-radius:6px;background:var(--bg-elevated);color:var(--text-primary);cursor:pointer}.em-secoes-cfg button:disabled{opacity:.35;cursor:default}
.em-alterado{display:inline-flex;align-items:center;font-size:12px;color:#f59e0b}
.em-btn-sec{display:flex;align-items:center;gap:4px;padding:6px 12px;border:1px solid var(--border);border-radius:6px;background:var(--bg-surface);color:var(--text-primary);font-size:12px;cursor:pointer}.em-btn-sec:hover{border-color:var(--accent)}.em-btn-sec.ativo{border-color:var(--accent);color:var(--accent)}.em-btn-sec:disabled{opacity:.4}
.em-uso{display:flex;flex-direction:column;gap:12px;font-size:13px;color:var(--text-secondary)}
.em-linha{display:flex;flex-direction:column;gap:4px}
.em-linha select{padding:6px 8px;background:var(--bg-surface);border:1px solid var(--border);border-radius:6px;color:var(--text-primary);font-size:13px}
.em-uso fieldset{border:1px solid var(--border);border-radius:8px;padding:6px 10px;display:flex;flex-direction:column;gap:4px;max-height:200px;overflow:auto}
.em-uso legend{font-weight:600;color:var(--text-primary);padding:0 4px}
.em-uso small{font-weight:400;color:var(--text-muted)}
.em-pagina{display:flex;align-items:center;gap:10px 14px;flex-wrap:wrap;font-size:13px;color:var(--text-secondary)}
.em-pagina label{display:flex;align-items:center;gap:6px}
.em-pagina input[type=number]{width:60px;padding:4px 6px;background:var(--bg-surface);border:1px solid var(--border);border-radius:5px;color:var(--text-primary)}
.em-filtros{display:flex;flex-direction:column;gap:6px;padding:8px}
.em-filtros input,.em-filtros select{width:100%;box-sizing:border-box;padding:5px 7px;background:var(--bg-surface);border:1px solid var(--border);border-radius:5px;color:var(--text-primary);font-size:12px}
.em-dica{margin:4px 8px;font-size:11px;color:var(--text-muted);line-height:1.4}
.em-dica code{font-size:10px}
.em-blocos{display:flex;flex-direction:column;gap:4px;padding:8px;overflow-y:auto}
.em-bloco{display:flex;align-items:center;gap:6px;width:100%;text-align:left;padding:7px 8px;border:1px solid var(--border);border-radius:6px;background:var(--bg-surface);color:var(--text-primary);font-size:12px;cursor:pointer}.em-bloco:hover{border-color:var(--accent);color:var(--accent)}
.em-wysiwyg :deep([data-each]){outline:1px dashed #43a047;outline-offset:2px}
.em-wysiwyg :deep([data-if]){outline:1px dashed #fb8c00;outline-offset:2px}
.em-previa{background:var(--bg-primary);border:1px solid var(--border);border-radius:10px;padding:14px;width:min(1000px,94vw);height:90vh;display:flex;flex-direction:column;gap:10px}
.em-previa-barra{display:flex;align-items:center;gap:10px;font-size:12px;color:var(--text-secondary)}
.em-previa-barra label{display:flex;align-items:center;gap:8px}
.em-previa-barra select{padding:6px 8px;background:var(--bg-surface);border:1px solid var(--border);border-radius:6px;color:var(--text-primary);max-width:520px}
.em-previa-frame{flex:1;width:100%;border:1px solid var(--border);border-radius:8px;background:#fff}
.em-avisos{font-size:12px;color:#f59e0b}.em-avisos ul{margin:4px 0 0;padding-left:18px;color:var(--text-secondary)}
.em-sidebar{width:220px}
</style>
