<script setup lang="ts">
// Editor de fórmulas JavaScript dos campos. A fórmula roda no servidor (Jint) com as mesmas variáveis
// que aparecem aqui; o teste usa um registro real e o mesmo motor (api/formulas/testar).
import { computed, nextTick, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import * as monaco from 'monaco-editor'
import editorWorker from 'monaco-editor/esm/vs/editor/editor.worker?worker'
import tsWorker from 'monaco-editor/esm/vs/language/typescript/ts.worker?worker'
import { apiRequest, odataRequest } from '@/services/api'

self.MonacoEnvironment = {
  getWorker(_: string, label: string) {
    if (label === 'typescript' || label === 'javascript') return new tsWorker()
    return new editorWorker()
  },
}

const props = defineProps<{
  modelValue: string
  entidade: string
  titulo?: string
  tipoRetorno?: 'valor' | 'booleano'
  /** Tipo do campo calculado (Moeda, Numero, Data...): o teste converte o resultado para ele. */
  tipoCampo?: string
  /** Campo sendo editado: não aparece na lista (uma fórmula não usa o próprio resultado). */
  campoId?: number | null
}>()
const emit = defineEmits<{ salvar: [valor: string]; fechar: [] }>()

// ---------------------------------------------------------------- esquema → lista de campos
interface No { Tipo?: string; tipo?: string; Descricao?: string; descricao?: string; CampoId?: number; campoId?: number; Propriedades?: Record<string, No>; propriedades?: Record<string, No> }
interface Item { rotulo: string; codigo: string; tipo: string }
interface Grupo { chave: string; titulo: string; itens: Item[]; recolhivel: boolean }

const esquema = ref<Record<string, No>>({})
const carregandoEsquema = ref(true)
const filhos = (n?: No) => n?.Propriedades ?? n?.propriedades ?? {}
const tipoDe = (n?: No) => n?.Tipo ?? n?.tipo ?? ''
const descricaoDe = (n?: No) => n?.Descricao ?? n?.descricao
const ehObjeto = (n?: No) => Object.keys(filhos(n)).length > 0
const separarPalavras = (s: string) => s.replace(/^\$/, '').replace(/([a-z0-9])([A-Z])/g, '$1 $2').replace(/^./, (c) => c.toUpperCase())
const identificador = /^[A-Za-z_$][\w$]*$/
const acesso = (raiz: string, nome: string) => (identificador.test(nome) ? `${raiz}.${nome}` : `${raiz}["${nome}"]`)

const NOMES_TIPO: Record<string, string> = {
  string: 'Texto', number: 'Número', boolean: 'Sim/Não', datetime: 'Data',
  Texto: 'Texto', TextoLongo: 'Texto longo', Numero: 'Número', Decimal: 'Número', Moeda: 'Moeda', Percentagem: '%',
  Data: 'Data', DataHora: 'Data e hora', Booleano: 'Sim/Não', Lista: 'Lista', MultiLista: 'Lista', Email: 'E-mail',
  Telefone: 'Telefone', Cpf: 'CPF', Cnpj: 'CNPJ', Cep: 'CEP', Endereco: 'Endereço', Html: 'Texto longo', Imagem: 'Imagem',
}
const NOMES_NAVEGACAO: Record<string, string> = {
  Cliente: 'Cliente', PessoaContato: 'Contato', Funil: 'Funil', Etapa: 'Etapa', Status: 'Status do negócio',
  MotivoPerda: 'Motivo da perda', Responsavel: 'Responsável', Negocio: 'Negócio', Proposta: 'Proposta', Produto: 'Produto',
  StatusCliente: 'Status do cliente', Origem: 'Origem', RamoAtividade: 'Ramo de atividade', PorteEmpresa: 'Porte da empresa',
  FamiliaProduto: 'Família do produto', GrupoProduto: 'Grupo do produto', Moeda: 'Moeda', Usuario: 'Usuário',
}
const nomeTipo = (t: string) => (t.startsWith('enum:') ? 'Lista' : NOMES_TIPO[t] ?? t)

function itensDe(no: No | undefined, raiz: string): Item[] {
  return Object.entries(filhos(no))
    .filter(([, f]) => !ehObjeto(f))
    .map(([nome, f]) => ({ rotulo: descricaoDe(f) ?? separarPalavras(nome), codigo: acesso(raiz, nome), tipo: nomeTipo(tipoDe(f)) }))
    .sort((a, b) => a.rotulo.localeCompare(b.rotulo, 'pt-BR'))
}

const grupos = computed<Grupo[]>(() => {
  const e = esquema.value
  const registro = e['$registro']
  const lista: Grupo[] = [{ chave: '$registro', titulo: 'Campos deste registro', itens: itensDe(registro, '$registro'), recolhivel: false }]

  const personalizados = Object.entries(filhos(e['$campos']))
    .filter(([, f]) => (f.CampoId ?? f.campoId) !== props.campoId)
    .map(([apelido, f]) => ({ rotulo: descricaoDe(f) ?? apelido, codigo: acesso('$campos', apelido), tipo: nomeTipo(tipoDe(f)) }))
    .sort((a, b) => a.rotulo.localeCompare(b.rotulo, 'pt-BR'))
  if (personalizados.length) lista.push({ chave: '$campos', titulo: 'Campos personalizados', itens: personalizados, recolhivel: false })

  // Relacionados: atalhos ($cliente, $etapa...) com o rótulo da navegação no registro (ex.: "Cliente").
  const navs = filhos(registro)
  for (const [raiz, no] of Object.entries(e)) {
    if (['$registro', '$campos', '$usuario', '$empresa'].includes(raiz) || !ehObjeto(no)) continue
    const nomeNav = raiz.slice(1, 2).toUpperCase() + raiz.slice(2)
    const titulo = descricaoDe(navs[nomeNav]) ?? NOMES_NAVEGACAO[nomeNav] ?? separarPalavras(nomeNav)
    lista.push({ chave: raiz, titulo, itens: itensDe(no, raiz), recolhivel: true })
  }
  if (ehObjeto(e['$usuario'])) lista.push({ chave: '$usuario', titulo: 'Usuário que está salvando', itens: itensDe(e['$usuario'], '$usuario'), recolhivel: true })
  if (ehObjeto(e['$empresa'])) lista.push({ chave: '$empresa', titulo: 'Sua empresa', itens: itensDe(e['$empresa'], '$empresa'), recolhivel: true })
  return lista
})

const porCodigo = computed(() => {
  const m = new Map<string, Item>()
  for (const g of grupos.value) for (const i of g.itens) m.set(i.codigo, i)
  // Também via $registro.Navegacao.Campo (equivale ao atalho)
  for (const [nav, no] of Object.entries(filhos(esquema.value['$registro']))) {
    if (!ehObjeto(no)) continue
    for (const i of itensDe(no, `$registro.${nav}`)) m.set(i.codigo, { ...i, rotulo: `${descricaoDe(no) ?? separarPalavras(nav)} › ${i.rotulo}` })
  }
  return m
})

const busca = ref('')
const abertos = ref<Record<string, boolean>>({ $registro: true, $campos: true })
const normalizar = (s: string) => s.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase()
const gruposVisiveis = computed(() => {
  const q = normalizar(busca.value.trim())
  if (!q) return grupos.value
  return grupos.value
    .map((g) => ({ ...g, itens: g.itens.filter((i) => normalizar(`${i.rotulo} ${i.codigo} ${g.titulo}`).includes(q)) }))
    .filter((g) => g.itens.length)
})
const grupoAberto = (g: Grupo) => !!busca.value.trim() || !g.recolhivel || !!abertos.value[g.chave]

async function carregarEsquema() {
  carregandoEsquema.value = true
  try {
    esquema.value = (await odataRequest<Record<string, No>>('GET', `Campos@Esquema(${props.entidade})`)) ?? {}
  } catch {
    esquema.value = {}
  } finally {
    carregandoEsquema.value = false
  }
}

// ---------------------------------------------------------------- funções e modelos
const funcoes = [
  { nome: 'vazio(valor)', inserir: 'vazio()', dica: 'Verdadeiro quando o valor está vazio.' },
  { nome: 'hoje()', inserir: 'hoje()', dica: 'A data de hoje (sem hora).' },
  { nome: 'diasEntre(início, fim)', inserir: 'diasEntre(hoje(), )', dica: 'Quantos dias há entre duas datas.' },
  { nome: 'adicionarDias(data, dias)', inserir: 'adicionarDias(hoje(), 30)', dica: 'Soma dias a uma data.' },
  { nome: 'arredondar(número, casas)', inserir: 'arredondar(, 2)', dica: 'Arredonda para o número de casas decimais.' },
  { nome: 'primeiroPreenchido(a, b, ...)', inserir: 'primeiroPreenchido(, )', dica: 'O primeiro valor que não estiver vazio.' },
  { nome: 'condição ? se sim : se não', inserir: ' ?  : ', dica: 'Escolhe um resultado conforme a condição (se/senão).' },
  { nome: 'Math.max(a, b) / Math.min(a, b)', inserir: 'Math.max(, )', dica: 'O maior / o menor entre os valores.' },
  { nome: "texto + ' ' + texto", inserir: " + ' ' + ", dica: 'Junta textos.' },
]

interface Modelo { titulo: string; codigo: string; tipo: 'valor' | 'booleano' }
const MODELOS: Modelo[] = [
  { titulo: 'Percentual do valor', codigo: '$registro.Valor * 0.05', tipo: 'valor' },
  { titulo: 'Comissão por faixa', codigo: '$registro.Valor > 10000\n  ? $registro.Valor * 0.05\n  : $registro.Valor * 0.03', tipo: 'valor' },
  { titulo: 'Dias até o fechamento', codigo: 'diasEntre(hoje(), $registro.PrevisaoFechamento)', tipo: 'valor' },
  { titulo: 'Título + cliente', codigo: "$registro.Titulo + ' - ' + $cliente.Nome", tipo: 'valor' },
  { titulo: 'Nome em maiúsculas', codigo: "($registro.Nome || '').toUpperCase()", tipo: 'valor' },
  { titulo: 'E-mail ou telefone', codigo: 'primeiroPreenchido($registro.Email, $registro.Telefone)', tipo: 'valor' },
  { titulo: 'Data + 30 dias', codigo: 'adicionarDias($registro.PrevisaoFechamento, 30)', tipo: 'valor' },
  { titulo: 'Valor acima de 10 mil', codigo: '$registro.Valor > 10000', tipo: 'booleano' },
  { titulo: 'Previsão não preenchida', codigo: 'vazio($registro.PrevisaoFechamento)', tipo: 'booleano' },
  { titulo: 'Em uma etapa específica', codigo: "$etapa.Nome === 'Negociação'", tipo: 'booleano' },
  { titulo: 'Cliente de SP', codigo: "$cliente.Estado === 'SP'", tipo: 'booleano' },
  { titulo: 'Cadastro de SP', codigo: "$registro.Estado === 'SP'", tipo: 'booleano' },
  { titulo: 'Usuário é vendedor', codigo: "$usuario.Perfil === 'Vendedor'", tipo: 'booleano' },
]
const REGEX_VARIAVEL = /\$[A-Za-z]\w*(?:\.[A-Za-z_]\w*|\["[^"]+"\])+/g
const variaveisDe = (codigo: string) => [...new Set(codigo.match(REGEX_VARIAVEL) ?? [])]
// Só os modelos cujas variáveis existem nesta entidade.
const modelos = computed(() => MODELOS.filter((m) => m.tipo === (props.tipoRetorno ?? 'valor') && variaveisDe(m.codigo).every((v) => porCodigo.value.has(v))))

// ---------------------------------------------------------------- editor
const editorEl = ref<HTMLDivElement | null>(null)
let editor: monaco.editor.IStandaloneCodeEditor | null = null
const descartaveis: monaco.IDisposable[] = []
const codigo = ref(props.modelValue || '')

const usadas = computed(() => variaveisDe(codigo.value).map((v) => ({ codigo: v, item: porCodigo.value.get(v) })))

const TIPOS_DECLARADOS = `
/** Vazio: null, undefined, texto vazio ou NaN. */ declare function vazio(valor: any): boolean;
/** A data de hoje, sem hora. */ declare function hoje(): Date;
/** Dias entre duas datas (fim - início). */ declare function diasEntre(inicio: any, fim: any): number | null;
/** Soma dias a uma data. */ declare function adicionarDias(data: any, dias: number): Date | null;
/** Arredonda para a quantidade de casas. */ declare function arredondar(numero: any, casas?: number): number | null;
/** Primeiro valor preenchido. */ declare function primeiroPreenchido(...valores: any[]): any;
declare const $registro: any; declare const $campos: any; declare const $usuario: any; declare const $empresa: any;
`

function inserir(texto: string) {
  if (!editor) { codigo.value += texto; return }
  const sel = editor.getSelection()
  if (!sel) return
  editor.executeEdits('inserir', [{ range: sel, text: texto, forceMoveMarkers: true }])
  editor.focus()
}

function aplicarModelo(m: Modelo) {
  if (!editor) { codigo.value = m.codigo; return }
  const modelo = editor.getModel()
  if (!modelo) return
  editor.executeEdits('modelo', [{ range: modelo.getFullModelRange(), text: m.codigo }]) // mantém o desfazer (Ctrl+Z)
  editor.focus()
}

function iniciarEditor() {
  if (!editorEl.value) return
  // Sem validação semântica: $registro e afins são definidos pelo servidor; erros de sintaxe continuam marcados.
  monaco.typescript.javascriptDefaults.setDiagnosticsOptions({ noSemanticValidation: true, noSyntaxValidation: false })
  monaco.typescript.javascriptDefaults.setCompilerOptions({ noLib: false, allowNonTsExtensions: true, target: monaco.typescript.ScriptTarget.ES2020 })
  descartaveis.push(monaco.typescript.javascriptDefaults.addExtraLib(TIPOS_DECLARADOS, 'ast-formula.d.ts'))

  // Sugestões de campos: digitando "$" ou "$registro." aparece a lista com o nome amigável.
  descartaveis.push(monaco.languages.registerCompletionItemProvider('javascript', {
    triggerCharacters: ['$', '.'],
    provideCompletionItems(model, position) {
      const linha = model.getValueInRange({ startLineNumber: position.lineNumber, startColumn: 1, endLineNumber: position.lineNumber, endColumn: position.column })
      const token = linha.match(/\$[\w.]*$/)?.[0]
      if (!token) return { suggestions: [] }
      const range = new monaco.Range(position.lineNumber, position.column - token.length, position.lineNumber, position.column)
      const suggestions = [...porCodigo.value.values()].map((i) => ({
        label: { label: i.codigo, description: i.rotulo },
        kind: monaco.languages.CompletionItemKind.Field,
        insertText: i.codigo,
        filterText: i.codigo,
        detail: `${i.rotulo} · ${i.tipo}`,
        range,
      }))
      return { suggestions }
    },
  }))

  editor = monaco.editor.create(editorEl.value, {
    value: codigo.value,
    language: 'javascript',
    theme: 'vs',
    minimap: { enabled: false },
    fontSize: 14,
    lineNumbers: 'off',
    glyphMargin: false,
    folding: false,
    lineDecorationsWidth: 8,
    scrollBeyondLastLine: false,
    wordWrap: 'on',
    automaticLayout: true,
    tabSize: 2,
    padding: { top: 10, bottom: 10 },
    renderLineHighlight: 'none',
    suggest: { showWords: false },
    fixedOverflowWidgets: true,
  })
  editor.onDidChangeModelContent(() => { codigo.value = editor!.getValue() })
  editor.focus()
}

// ---------------------------------------------------------------- teste com registro real
interface RegistroResumo { id: number; titulo: string }
interface Teste { sucesso: boolean; texto?: string; erro?: string; aviso?: string; sintaxe?: boolean; registro?: RegistroResumo | null }
const registros = ref<RegistroResumo[]>([])
const registroId = ref<number | null>(null)
const teste = ref<Teste | null>(null)
const testando = ref(false)
const erroAplicar = ref('')
let temporizador: ReturnType<typeof setTimeout> | null = null
let versao = 0

const nomeEntidade: Record<string, string> = { Negocio: 'negócio', Cliente: 'cliente', PessoaContato: 'contato', Produto: 'produto', Proposta: 'proposta', Atividade: 'atividade' }
const rotuloEntidade = computed(() => nomeEntidade[props.entidade] ?? 'registro')

async function carregarRegistros() {
  try {
    registros.value = await apiRequest<RegistroResumo[]>('GET', `/api/formulas/registros?entidade=${encodeURIComponent(props.entidade)}`)
    registroId.value = registros.value[0]?.id ?? null
  } catch {
    registros.value = []
  }
}

async function testar(): Promise<Teste | null> {
  const atual = ++versao
  if (!codigo.value.trim()) { teste.value = null; return null }
  testando.value = true
  try {
    const r = await apiRequest<Teste>('POST', '/api/formulas/testar', {
      entidade: props.entidade, formula: codigo.value, registroId: registroId.value,
      tipoCampo: props.tipoRetorno === 'booleano' ? null : props.tipoCampo ?? null, booleano: props.tipoRetorno === 'booleano',
    })
    if (atual === versao) teste.value = r
    return r
  } catch (e) {
    const r: Teste = { sucesso: false, erro: e instanceof Error ? e.message : 'Não foi possível testar a fórmula.' }
    if (atual === versao) teste.value = r
    return r
  } finally {
    if (atual === versao) testando.value = false
  }
}

watch([codigo, registroId], () => {
  erroAplicar.value = ''
  if (temporizador) clearTimeout(temporizador)
  temporizador = setTimeout(() => void testar(), 600)
})

// ---------------------------------------------------------------- aplicar / fechar
const alterado = computed(() => codigo.value.trim() !== (props.modelValue || '').trim())

async function aplicar() {
  erroAplicar.value = ''
  const texto = codigo.value.trim()
  if (!texto) { emit('salvar', ''); return }
  const r = await testar()
  if (r?.sintaxe) { erroAplicar.value = 'Corrija o erro de sintaxe antes de aplicar.'; return }
  if (props.tipoRetorno === 'booleano' && r?.aviso) { erroAplicar.value = r.aviso; return }
  emit('salvar', texto)
}

function fechar() {
  if (alterado.value && !window.confirm('Descartar as alterações desta fórmula?')) return
  emit('fechar')
}

function teclado(e: KeyboardEvent) {
  if (e.key === 'Escape' && !document.querySelector('.monaco-editor .suggest-widget.visible')) { e.preventDefault(); fechar() }
}

onMounted(() => {
  void carregarEsquema()
  void carregarRegistros().then(() => { if (codigo.value.trim()) void testar() })
  void nextTick(iniciarEditor)
  window.addEventListener('keydown', teclado)
})
onBeforeUnmount(() => {
  window.removeEventListener('keydown', teclado)
  if (temporizador) clearTimeout(temporizador)
  for (const d of descartaveis) d.dispose()
  editor?.dispose()
})

const resultadoEsperado = computed(() => props.tipoRetorno === 'booleano'
  ? 'verdadeiro ou falso'
  : props.tipoCampo ? (NOMES_TIPO[props.tipoCampo] ?? props.tipoCampo) : 'valor calculado')
</script>

<template>
  <div class="ef-fundo" @mousedown.self="fechar">
    <section class="ef" role="dialog" aria-modal="true" :aria-label="titulo || 'Fórmula'">
      <header class="ef-cab">
        <h2>{{ titulo || 'Fórmula' }}</h2>
        <span class="ef-retorno">Resultado: {{ resultadoEsperado }}</span>
        <button type="button" class="ef-x" aria-label="Fechar" @click="fechar"><i class="mdi mdi-close" aria-hidden="true"></i></button>
      </header>

      <div class="ef-corpo">
        <aside class="ef-lado" aria-label="Campos e funções">
          <div class="ef-busca">
            <i class="mdi mdi-magnify" aria-hidden="true"></i>
            <input v-model="busca" type="search" placeholder="Buscar campo" aria-label="Buscar campo" />
          </div>
          <div class="ef-lista">
            <p v-if="carregandoEsquema" class="ef-msg">Carregando campos…</p>
            <template v-else>
              <section v-for="g in gruposVisiveis" :key="g.chave" class="ef-grupo">
                <button v-if="g.recolhivel && !busca.trim()" type="button" class="ef-grupo-tit ef-grupo-btn" :aria-expanded="grupoAberto(g)"
                        @click="abertos[g.chave] = !abertos[g.chave]">
                  <i class="mdi" :class="grupoAberto(g) ? 'mdi-chevron-down' : 'mdi-chevron-right'" aria-hidden="true"></i>{{ g.titulo }}
                </button>
                <h3 v-else class="ef-grupo-tit">{{ g.titulo }}</h3>
                <ul v-if="grupoAberto(g)">
                  <li v-for="i in g.itens" :key="i.codigo">
                    <button type="button" class="ef-item" :title="`Inserir ${i.codigo}`" @click="inserir(i.codigo)">
                      <span class="ef-item-nome">{{ i.rotulo }}</span>
                      <span class="ef-item-tipo">{{ i.tipo }}</span>
                    </button>
                  </li>
                </ul>
              </section>
              <p v-if="!gruposVisiveis.length" class="ef-msg">Nenhum campo encontrado.</p>
            </template>

            <section class="ef-grupo">
              <h3 class="ef-grupo-tit">Funções</h3>
              <ul>
                <li v-for="f in funcoes" :key="f.nome">
                  <button type="button" class="ef-item ef-funcao" :title="f.dica" @click="inserir(f.inserir)">
                    <code>{{ f.nome }}</code>
                    <small>{{ f.dica }}</small>
                  </button>
                </li>
              </ul>
            </section>
          </div>
        </aside>

        <div class="ef-principal">
          <div v-if="modelos.length" class="ef-bloco">
            <h3 class="ef-rotulo">Começar de um modelo</h3>
            <div class="ef-modelos">
              <button v-for="m in modelos" :key="m.titulo" type="button" class="ef-modelo" :title="m.codigo" @click="aplicarModelo(m)">{{ m.titulo }}</button>
            </div>
          </div>

          <div class="ef-bloco">
            <h3 class="ef-rotulo">Fórmula</h3>
            <div ref="editorEl" class="ef-editor"></div>
            <p class="ef-ajuda">
              Digite <kbd>$</kbd> para ver os campos ou clique num campo à esquerda. É JavaScript: use <code>? :</code> para se/senão,
              <code>&amp;&amp;</code> para "e", <code>||</code> para "ou" e <code>===</code> para comparar.
            </p>
          </div>

          <div v-if="usadas.length" class="ef-bloco">
            <h3 class="ef-rotulo">Campos usados</h3>
            <ul class="ef-usadas">
              <li v-for="u in usadas" :key="u.codigo" :class="{ invalida: !u.item }" :title="u.codigo">
                <template v-if="u.item">{{ u.item.rotulo }} <small>{{ u.item.tipo }}</small></template>
                <template v-else><i class="mdi mdi-alert-circle-outline" aria-hidden="true"></i> {{ u.codigo }} <small>não existe</small></template>
              </li>
            </ul>
          </div>

          <div class="ef-bloco ef-teste">
            <div class="ef-teste-cab">
              <h3 class="ef-rotulo">Testar com {{ rotuloEntidade === 'atividade' || rotuloEntidade === 'proposta' ? 'uma' : 'um' }} {{ rotuloEntidade }} de verdade</h3>
              <select v-if="registros.length" v-model="registroId" class="ef-select" aria-label="Registro para testar">
                <option v-for="r in registros" :key="r.id" :value="r.id">{{ r.titulo }}</option>
              </select>
              <button type="button" class="ef-btn" :disabled="testando || !codigo.trim()" @click="testar">
                <i class="mdi" :class="testando ? 'mdi-loading mdi-spin' : 'mdi-play'" aria-hidden="true"></i> Testar
              </button>
            </div>
            <div v-if="!codigo.trim()" class="ef-resultado neutro">Escreva a fórmula ou escolha um modelo. O resultado aparece aqui.</div>
            <div v-else-if="teste && teste.sucesso" class="ef-resultado ok" role="status">
              <span>Resultado<template v-if="teste.registro"> para <strong>{{ teste.registro.titulo }}</strong></template>:</span>
              <strong class="ef-valor">{{ teste.texto }}</strong>
            </div>
            <div v-else-if="teste" class="ef-resultado erro" role="alert"><i class="mdi mdi-alert-circle-outline" aria-hidden="true"></i> {{ teste.erro }}</div>
            <div v-if="teste?.aviso" class="ef-resultado aviso" role="status"><i class="mdi mdi-alert-outline" aria-hidden="true"></i> {{ teste.aviso }}</div>
            <p v-if="!registros.length" class="ef-ajuda">Ainda não há registros desta entidade: o teste roda com os campos vazios.</p>
          </div>
        </div>
      </div>

      <footer class="ef-rodape">
        <span v-if="erroAplicar" class="ef-erro-aplicar" role="alert">{{ erroAplicar }}</span>
        <span v-else-if="tipoRetorno !== 'booleano'" class="ef-nota">Calculada pelo servidor ao salvar o registro. O campo fica somente leitura.</span>
        <span v-else class="ef-nota">Avaliada com os dados do registro no momento em que ele é aberto ou salvo.</span>
        <button type="button" class="ef-btn" @click="fechar">Cancelar</button>
        <button type="button" class="ef-btn pri" :disabled="testando" @click="aplicar">{{ codigo.trim() ? 'Aplicar' : 'Remover fórmula' }}</button>
      </footer>
    </section>
  </div>
</template>

<style scoped>
.ef-fundo { position: fixed; inset: 0; z-index: 2000; background: rgba(15, 23, 42, .45); display: flex; align-items: center; justify-content: center; padding: 16px; }
.ef { width: min(1120px, 100%); height: min(760px, 100%); display: flex; flex-direction: column; background: var(--bg-surface); border: 1px solid var(--border); border-radius: 14px; box-shadow: 0 24px 64px rgba(15, 23, 42, .25); overflow: hidden; }
.ef-cab { display: flex; align-items: center; gap: 12px; padding: 14px 20px; border-bottom: 1px solid var(--border); }
.ef-cab h2 { margin: 0; font-size: 17px; font-weight: 600; color: var(--text-primary); }
.ef-retorno { padding: 3px 10px; border-radius: 999px; background: var(--accent-soft); color: var(--accent); font-size: 12px; font-weight: 500; }
.ef-x { margin-left: auto; width: 32px; height: 32px; border: 0; border-radius: 8px; background: transparent; color: var(--text-muted); font-size: 18px; cursor: pointer; }
.ef-x:hover { background: var(--bg-secondary); color: var(--text-primary); }

.ef-corpo { flex: 1; min-height: 0; display: grid; grid-template-columns: 290px 1fr; }
.ef-lado { display: flex; flex-direction: column; min-height: 0; background: var(--bg-primary); border-right: 1px solid var(--border); }
.ef-busca { position: relative; padding: 12px; border-bottom: 1px solid var(--border); }
.ef-busca .mdi { position: absolute; left: 22px; top: 50%; transform: translateY(-50%); color: var(--text-muted); }
.ef-busca input { width: 100%; padding: 7px 10px 7px 30px; border: 1px solid var(--border); border-radius: 8px; background: var(--bg-surface); color: var(--text-primary); font: inherit; font-size: 13px; outline: none; }
.ef-busca input:focus { border-color: var(--accent); }
.ef-lista { flex: 1; overflow-y: auto; padding: 6px 0 12px; }
.ef-grupo ul { list-style: none; margin: 0; padding: 0; }
.ef-grupo-tit { margin: 10px 0 2px; padding: 0 14px; font-size: 11px; font-weight: 700; text-transform: uppercase; letter-spacing: .4px; color: var(--text-muted); }
.ef-grupo-btn { width: 100%; display: flex; align-items: center; gap: 4px; border: 0; background: none; cursor: pointer; text-align: left; padding: 4px 10px; }
.ef-grupo-btn:hover { color: var(--accent); }
.ef-item { width: 100%; display: flex; align-items: baseline; gap: 8px; padding: 5px 14px 5px 22px; border: 0; background: none; text-align: left; cursor: pointer; color: var(--text-primary); font: inherit; font-size: 13px; }
.ef-item:hover { background: var(--accent-soft); color: var(--accent); }
.ef-item-nome { flex: 1; min-width: 0; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.ef-item-tipo { flex-shrink: 0; font-size: 11px; color: var(--text-muted); }
.ef-funcao { flex-direction: column; gap: 1px; }
.ef-funcao code { font-size: 12px; color: var(--accent); }
.ef-funcao small { font-size: 11px; color: var(--text-muted); }
.ef-msg { padding: 10px 14px; font-size: 12px; color: var(--text-muted); }

.ef-principal { min-width: 0; overflow-y: auto; padding: 16px 20px; display: flex; flex-direction: column; gap: 16px; }
.ef-rotulo { margin: 0 0 6px; font-size: 11px; font-weight: 700; text-transform: uppercase; letter-spacing: .4px; color: var(--text-muted); }
.ef-modelos { display: flex; flex-wrap: wrap; gap: 6px; }
.ef-modelo { padding: 5px 12px; border: 1px solid var(--border-forte); border-radius: 999px; background: var(--bg-surface); color: var(--text-primary); font: inherit; font-size: 12px; cursor: pointer; }
.ef-modelo:hover { border-color: var(--accent); color: var(--accent); background: var(--accent-soft); }
.ef-editor { height: 170px; border: 2px solid var(--accent); border-radius: 10px; overflow: hidden; background: #fff; }
.ef-ajuda { margin: 6px 0 0; font-size: 12px; color: var(--text-muted); line-height: 1.5; }
.ef-ajuda code, .ef-ajuda kbd { padding: 0 4px; border-radius: 4px; background: var(--bg-secondary); color: var(--text-secondary); font-size: 11px; }
.ef-usadas { list-style: none; margin: 0; padding: 0; display: flex; flex-wrap: wrap; gap: 6px; }
.ef-usadas li { padding: 3px 10px; border-radius: 999px; background: var(--accent-soft); color: var(--accent); font-size: 12px; }
.ef-usadas li small { color: var(--text-muted); margin-left: 4px; }
.ef-usadas li.invalida { background: rgba(220, 38, 38, .1); color: var(--danger, #dc2626); }
.ef-teste-cab { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; margin-bottom: 8px; }
.ef-teste-cab .ef-rotulo { margin: 0; flex: 1 0 auto; }
.ef-select { max-width: 360px; padding: 6px 8px; border: 1px solid var(--border); border-radius: 8px; background: var(--bg-surface); color: var(--text-primary); font: inherit; font-size: 13px; }
.ef-resultado { display: flex; align-items: center; gap: 10px; padding: 12px 14px; border-radius: 10px; font-size: 13px; line-height: 1.4; }
.ef-resultado + .ef-resultado { margin-top: 6px; }
.ef-resultado.ok { background: #ecfdf3; border: 1px solid #a6e9c0; color: #14532d; justify-content: space-between; }
.ef-resultado.erro { background: #fef2f2; border: 1px solid #fecaca; color: #991b1b; }
.ef-resultado.aviso { background: #fffbeb; border: 1px solid #fde68a; color: #92400e; }
.ef-resultado.neutro { background: var(--bg-secondary); color: var(--text-muted); }
.ef-valor { font-size: 16px; color: var(--text-primary); }

.ef-rodape { display: flex; align-items: center; gap: 8px; padding: 12px 20px; border-top: 1px solid var(--border); }
.ef-nota { margin-right: auto; font-size: 12px; color: var(--text-muted); }
.ef-erro-aplicar { margin-right: auto; font-size: 12px; color: var(--danger, #dc2626); }
.ef-btn { display: inline-flex; align-items: center; gap: 6px; padding: 7px 14px; border: 1px solid var(--border); border-radius: 8px; background: var(--bg-surface); color: var(--text-primary); font: inherit; font-size: 13px; cursor: pointer; }
.ef-btn:hover:not(:disabled) { border-color: var(--border-forte); }
.ef-btn:disabled { opacity: .5; cursor: not-allowed; }
.ef-btn.pri { background: var(--accent); border-color: var(--accent); color: #fff; font-weight: 600; }
@media (max-width: 860px) { .ef-corpo { grid-template-columns: 1fr; } .ef-lado { max-height: 220px; } }
</style>
