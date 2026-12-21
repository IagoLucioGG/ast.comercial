<script setup lang="ts">
// Campos do formulário configurado que a tela não trata com controle próprio ("fixos"): campos do sistema de valor
// simples (data, número, sim/não, texto) e campos personalizados. Usado pelos cadastros com campos especiais
// (negócio, contato, produto, atividade, proposta): a tela mantém os seus e este componente acrescenta o resto,
// na ordem e com os rótulos do formulário, respeitando o estado do servidor (oculto, bloqueado, obrigatório).
//
// Uso: chame validar() antes de gravar, junte nativos() ao corpo do POST/PATCH e, com o id, chame salvar(id).
import { computed, ref, watch } from 'vue'
import { apiRequest, montarQuery, odataRequest } from '@/services/api'
import CampoDoFormulario from './CampoDoFormulario.vue'
import { carregarDefinicoes, enviarArquivosPendentes, enviarAssinaturaPendente, lerValores, mesmoValor, salvarValores, type CampoDef, campoValeParaGrupo, type ValorSimples } from '@/composables/useValoresCampo'
import { extrairLista, lerCampo } from '@/composables/useFunilFormato'
import { ehAssinatura, ehAssinaturaPendente, ehConsentimento } from '@/composables/camposRaros'
import { carregarIdiomaConta, rotuloNoIdioma, useIdiomaConta } from '@/composables/useIdiomaConta'

const props = withDefaults(defineProps<{
  /** EntidadeAlvo (Negocio, PessoaContato, Produto, Atividade, Proposta...). */
  entidade: string
  /** Formulário a usar. Vazio = o padrão da entidade, se usarPadrao. */
  formularioId?: number | null
  usarPadrao?: boolean
  /** Propriedades que a tela já mostra com controle próprio. */
  fixos: string[]
  /** Edição: id do registro (carrega valores e o estado do registro). */
  registroId?: number | null
  /** Edição: valores atuais dos campos do sistema. */
  registro?: Record<string, unknown> | null
  /** Colunas da grade. */
  colunas?: number
  somenteLeitura?: boolean
  /** Produto: grupo do produto (também o que está sendo editado). Campos que valem só para outros grupos ficam de fora. */
  grupoProdutoId?: number | null
}>(), { formularioId: null, usarPadrao: true, registroId: null, registro: null, colunas: 1, somenteLeitura: false })

const emit = defineEmits<{
  /** Propriedades fixas que o formulário marca como obrigatórias (ex.: Valor no formulário rápido do negócio). */
  obrigatoriosFixos: [props: string[]]
}>()

interface CampoExtra {
  chave: string
  propriedade: string | null
  campoId: number | null
  rotulo: string
  obrigatorio: boolean
  bloqueado: boolean
  dica: string | null
  /** Colunas da grade que o campo ocupa (do formulário). */
  largura: number | null
  def: CampoDef
}
interface EstadoCampo { oculto: boolean; obrigatorio: boolean; bloqueado: boolean }

const TECNICOS = new Set(['Id', 'EmpresaId', 'CriadoEm', 'AtualizadoEm', 'Ativo', 'ChaveExterna'])
const TIPO_NATIVO: Record<string, string> = { datetime: 'Data', number: 'Decimal', boolean: 'Booleano' }

const campos = ref<CampoExtra[]>([])
const valores = ref<Record<string, unknown>>({})
const iniciais = ref<Record<string, unknown>>({})
const tentou = ref(false)
/** Campos do formulário que valem para o registro (em produto, só os do grupo escolhido). */
const visiveis = computed(() => campos.value.filter((c) => props.entidade !== 'Produto' || !c.campoId || campoValeParaGrupo(c.def, props.grupoProdutoId ?? null)))
let seq = 0

const vazio = (v: unknown) => v === undefined || v === null || v === '' || (Array.isArray(v) && !v.length)
// Consentimento só conta como preenchido se estiver aceito; assinatura, se existir ou estiver desenhada.
function semValor(c: CampoExtra, v: unknown): boolean {
  if (c.def.Tipo === 'Consentimento') return !(v === true || (ehConsentimento(v) && v.aceito))
  if (c.def.Tipo === 'Assinatura') return !(ehAssinatura(v) || ehAssinaturaPendente(v))
  return vazio(v)
}
const { idioma } = useIdiomaConta()
// Só os campos do grupo do produto (visiveis). Anexo no cadastro novo conta como preenchido quando há arquivo
// escolhido (ele sobe logo depois de criar o registro).
const faltando = computed(() => new Set(visiveis.value.filter((c) => c.obrigatorio && !c.bloqueado && semValor(c, valores.value[c.chave])).map((c) => c.chave)))

async function idDoFormulario(): Promise<number | null> {
  if (props.formularioId) return props.formularioId
  if (!props.usarPadrao) return null
  const r = await odataRequest<unknown>('GET', `Formularios${montarQuery({ $filter: `EntidadeAlvo eq '${props.entidade}' and Padrao eq true`, $select: 'Id', $top: 1 })}`)
  const id = Number(lerCampo(extrairLista(r)[0], 'Id'))
  return id > 0 ? id : null
}

function paraEntrada(tipo: string, v: unknown): unknown {
  if (v === undefined || v === null) return null
  if (tipo === 'Data' && typeof v === 'string') return v.slice(0, 10)
  return v
}

async function carregar() {
  const meu = ++seq
  tentou.value = false
  try {
    const formId = await idDoFormulario()
    if (!formId) { if (meu === seq) { campos.value = []; emit('obrigatoriosFixos', []) } return }
    const urlEstado = props.registroId ? `/api/formulas/estado/${props.entidade}/${props.registroId}` : `/api/formulas/estado/${props.entidade}`
    const [rc, esquema, est, vals] = await Promise.all([
      odataRequest<unknown>('GET', `CamposFormulario${montarQuery({ $filter: `FormularioId eq ${formId}`, $orderby: 'Ordem asc', $top: 100 })}`),
      odataRequest<any>('GET', `Campos@Esquema(${props.entidade})`).catch(() => null),
      apiRequest<Record<string, EstadoCampo>>('GET', urlEstado).catch(() => ({} as Record<string, EstadoCampo>)),
      props.registroId ? lerValores(props.entidade, props.registroId).catch(() => ({} as Record<string, ValorSimples>)) : Promise.resolve({} as Record<string, ValorSimples>),
    ])
    if (meu !== seq) return
    const tipos: Record<string, any> = esquema?.['$registro']?.propriedades ?? {}
    const doForm = extrairLista(rc).filter((c) => lerCampo(c, 'Visivel') !== false)
    const defs = await carregarDefinicoes(doForm.map((c) => Number(lerCampo(c, 'CampoId'))).filter((id) => id > 0))
    await carregarIdiomaConta()
    if (meu !== seq) return

    const fixos = new Set(props.fixos)
    const obrigFixos: string[] = []
    const lista: CampoExtra[] = []
    const v: Record<string, unknown> = {}
    for (const c of doForm) {
      const prop = lerCampo<string | null>(c, 'NomeCampoFixo') ?? null
      const campoId = Number(lerCampo(c, 'CampoId')) || null
      const rotuloForm = lerCampo<string | null>(c, 'Rotulo') ?? null
      const obrigForm = lerCampo(c, 'Obrigatorio') === true
      const bloqForm = lerCampo(c, 'SomenteLeitura') === true
      const dicaForm = lerCampo<string | null>(c, 'Dica') || null
      const largura = Number(lerCampo(c, 'LarguraColunas')) || null
      if (prop && fixos.has(prop)) { if (obrigForm) obrigFixos.push(prop); continue }
      if (campoId) {
        const def = defs[campoId]
        const e = def ? est[def.Chave] : undefined
        // Produto: campo oculto só porque vale para outro grupo entra na lista; `visiveis` o mostra se o grupo escolhido no formulário for o dele.
        const foraDoGrupoGravado = props.entidade === 'Produto' && !!def && !campoValeParaGrupo(def, Number(props.registro?.GrupoProdutoId) || null)
        if (!def || (e?.oculto && !foraDoGrupoGravado) || (def.Tipo === 'Referencia' && !def.EntidadeReferencia)) continue
        // Data relativa é calculada pelo servidor: só aparece (travada) num registro que já existe.
        const bloqueado = bloqForm || !!e?.bloqueado || def.Tipo === 'DataRelativa'
        if (bloqueado && !props.registroId) continue // no cadastro novo não há o que mostrar num campo travado
        const chave = `c:${campoId}`
        const traduzido = rotuloNoIdioma(def, idioma.value)
        lista.push({ chave, propriedade: null, campoId, rotulo: (traduzido !== def.Nome ? traduzido : '') || rotuloForm || def.Nome, obrigatorio: obrigForm || !!e?.obrigatorio || (foraDoGrupoGravado && def.Obrigatorio), bloqueado, dica: dicaForm, largura, def })
        v[chave] = paraEntrada(def.Tipo, (vals as Record<string, unknown>)[String(campoId)])
        continue
      }
      // Campo do sistema: só valores simples. Referências (…Id) têm controle próprio nas telas.
      if (!prop || prop.endsWith('Id') || TECNICOS.has(prop) || !(prop in tipos)) continue
      const e = est[`${props.entidade}_${prop}`]
      if (e?.oculto) continue
      const bloqueado = bloqForm || !!e?.bloqueado
      if (bloqueado && !props.registroId) continue
      const tipo = TIPO_NATIVO[String(tipos[prop]?.tipo ?? '')] ?? 'Texto'
      const rotulo = rotuloForm || prop
      lista.push({ chave: prop, propriedade: prop, campoId: null, rotulo, obrigatorio: obrigForm || !!e?.obrigatorio, bloqueado, dica: dicaForm, largura,
        def: { Id: 0, Nome: rotulo, Chave: `${props.entidade}_${prop}`, Tipo: tipo, Nativo: true, Obrigatorio: false } })
      v[prop] = paraEntrada(tipo, props.registro?.[prop])
    }
    campos.value = lista
    valores.value = v
    iniciais.value = { ...v }
    emit('obrigatoriosFixos', obrigFixos)
  } catch {
    if (meu === seq) { campos.value = []; emit('obrigatoriosFixos', []) }
  }
}

watch(() => [props.entidade, props.formularioId, props.usarPadrao, props.registroId, props.fixos.join()], carregar, { immediate: true })

/** Confere os obrigatórios; mostra o aviso em cada campo que falta. */
function validar(): boolean {
  tentou.value = true
  return faltando.value.size === 0
}

/** Primeiro campo obrigatório vazio (para mensagens). */
function primeiroFaltando(): string | null {
  const c = visiveis.value.find((x) => faltando.value.has(x.chave))
  return c ? c.rotulo : null
}

function valorNativo(c: CampoExtra, v: unknown): unknown {
  if (vazio(v)) return null
  if (c.def.Tipo === 'Data') return `${v}T00:00:00Z`
  if (c.def.Tipo === 'Decimal') return Number(String(v).replace(',', '.'))
  return typeof v === 'string' ? v.trim() : v
}

/** Campos do sistema para o corpo do POST (só preenchidos) ou do PATCH (só os alterados; vazio = null). */
function nativos(): Record<string, unknown> {
  const corpo: Record<string, unknown> = {}
  for (const c of visiveis.value) {
    if (!c.propriedade || c.bloqueado) continue
    const v = valores.value[c.chave]
    if (props.registroId) { if (!mesmoValor(v as ValorSimples, iniciais.value[c.chave] as ValorSimples)) corpo[c.propriedade] = valorNativo(c, v) }
    else if (!vazio(v)) corpo[c.propriedade] = valorNativo(c, v)
  }
  return corpo
}

/** Grava os campos personalizados do registro (depois de criado ou junto com a edição). */
async function salvar(registroId: number): Promise<void> {
  const corpo: Record<string, ValorSimples> = {}
  for (const c of visiveis.value) {
    // Anexo e assinatura: enviados e removidos pelo próprio campo; data relativa: calculada pelo servidor.
    if (!c.campoId || c.bloqueado || c.def.Tipo === 'Anexo' || c.def.Tipo === 'Assinatura' || c.def.Tipo === 'DataRelativa') continue
    const v = valores.value[c.chave] as ValorSimples
    if (props.registroId) { if (!mesmoValor(v, iniciais.value[c.chave] as ValorSimples)) corpo[String(c.campoId)] = vazio(v) ? null : v }
    else if (!vazio(v)) corpo[String(c.campoId)] = v
  }
  // Cadastro novo: os arquivos escolhidos sobem primeiro, para o servidor achar o anexo obrigatório ao gravar os valores.
  const falhas: string[] = []
  if (!props.registroId) {
    for (const c of campos.value) {
      if (!c.campoId || c.bloqueado || c.def.Tipo !== 'Anexo') continue
      const r = await enviarArquivosPendentes(props.entidade, registroId, c.def, valores.value[c.chave], c.rotulo)
      valores.value[c.chave] = r.valor
      if (r.erro) falhas.push(r.erro)
      // Reenvia a lista que subiu: o servidor confere aí o anexo obrigatório (inclusive com campo vazio).
      corpo[String(c.campoId)] = r.valor.map((a) => a.id) as unknown as ValorSimples
    }
  }
  // Cadastro novo: a assinatura desenhada sobe agora que o registro existe.
  if (!props.registroId) {
    for (const c of campos.value) {
      if (!c.campoId || c.bloqueado || c.def.Tipo !== 'Assinatura') continue
      const erro = await enviarAssinaturaPendente(props.entidade, registroId, c.def, valores.value[c.chave], c.rotulo)
      if (erro) falhas.push(erro)
    }
  }
  if (Object.keys(corpo).length) {
    // Com falha no envio, o que importa para a pessoa é o arquivo; o erro dos valores (ex.: anexo obrigatório) viria em duplicidade.
    try { await salvarValores(props.entidade, registroId, corpo) } catch (e) { if (!falhas.length) throw e }
  }
  iniciais.value = { ...valores.value }
  if (falhas.length) throw new Error(`${falhas.join('; ')}. Abra o registro para anexar.`)
}

const temCampos = computed(() => visiveis.value.length > 0)
defineExpose({ validar, primeiroFaltando, nativos, salvar, recarregar: carregar, temCampos })
</script>

<template>
  <div v-if="visiveis.length" class="cef" :style="{ '--cef-colunas': colunas }">
    <div v-for="c in visiveis" :key="c.chave" class="cef-campo" :style="c.largura ? { '--cef-span': Math.min(Math.max(c.largura, 1), colunas) } : undefined">
      <CampoDoFormulario
        :campo="{ Id: c.def.Id, NomeCampoFixo: c.propriedade, CampoId: c.campoId, Rotulo: c.rotulo, Placeholder: null, Dica: c.dica, Obrigatorio: c.obrigatorio && !c.bloqueado, SomenteLeitura: c.bloqueado || somenteLeitura }"
        :def="c.def" :model-value="valores[c.chave] ?? null" :entidade="entidade" :registro-id="registroId" @update:model-value="valores[c.chave] = $event" />
      <small v-if="tentou && faltando.has(c.chave)" class="cef-erro" role="alert">Preencha {{ c.rotulo }}.</small>
    </div>
  </div>
</template>

<style scoped>
.cef { display: grid; grid-template-columns: repeat(var(--cef-colunas, 1), minmax(0, 1fr)); gap: 12px 14px; }
.cef-campo { display: flex; flex-direction: column; gap: 4px; min-width: 0; grid-column: span var(--cef-span, 1); }
/* No celular a grade tem sempre uma coluna. */
@media (max-width: 640px) {
  .cef { grid-template-columns: minmax(0, 1fr); }
  .cef-campo { grid-column: auto; }
}
.cef-erro { color: var(--danger); font-size: 11px; }
</style>
