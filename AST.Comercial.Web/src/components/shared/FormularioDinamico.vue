<script setup lang="ts">
import { ref, onMounted, computed } from 'vue'
import { ApiError, apiRequest, odataGet, odataRequest, odataDelete } from '@/services/api'
import CampoDoFormulario from './CampoDoFormulario.vue'
import { carregarDefinicoes, enviarArquivosPendentes, enviarAssinaturaPendente, lerValores, salvarValores, type CampoDef, type ValorSimples } from '@/composables/useValoresCampo'
import { ehAssinatura, ehAssinaturaPendente, ehConsentimento } from '@/composables/camposRaros'

interface SecaoForm { Id: number; Nome: string; Ordem: number; Colunas: number; Colapsavel: boolean; IniciaColapsada: boolean }
interface CampoForm {
  Id: number; NomeCampoFixo: string | null; CampoId: number | null; Rotulo: string | null; Placeholder: string | null; Dica: string | null
  Ordem: number; Obrigatorio: boolean; Visivel: boolean; SomenteLeitura: boolean; SecaoFormularioId: number | null; LarguraColunas?: number | null
}

const props = defineProps<{ entidade: string; endpoint: string; id?: number | null; titulo: string }>()
const emit = defineEmits<{ fechar: []; salvo: [] }>()

const secoes = ref<SecaoForm[]>([])
const campos = ref<CampoForm[]>([])
const defs = ref<Record<number, CampoDef>>({})
const valores = ref<Record<string, any>>({})
const carregando = ref(false)
const salvando = ref(false)
const erro = ref('')
const secoesColapsadas = ref<Set<number>>(new Set())
// Depois do primeiro salvamento o registro passa a existir: novas tentativas atualizam em vez de criar outro.
const registroId = ref<number | null>(props.id ?? null)
const modoEdicao = computed(() => !!registroId.value)

/** Chave do valor no formulário: "c:<id>" para campo personalizado, o nome da propriedade para campo do sistema. */
function chave(c: CampoForm): string { return c.CampoId ? `c:${c.CampoId}` : (c.NomeCampoFixo ?? '') }
/** Largura em colunas do campo no formulário (1 a 4), limitada às colunas da grade. */
function larguraDe(c: CampoForm, colunas: number) {
  return c.LarguraColunas && c.LarguraColunas > 1 ? { '--fd-span': Math.min(c.LarguraColunas, colunas) } : undefined
}
function defDe(c: CampoForm): CampoDef | undefined { return c.CampoId ? defs.value[c.CampoId] : undefined }

// Estado de cada campo para o usuário (servidor): obrigatório fixo ou por fórmula e permissão por campo.
interface EstadoCampo { oculto: boolean; obrigatorio: boolean; bloqueado: boolean }
const estados = ref<Record<string, EstadoCampo>>({})
function estadoDe(c: CampoForm): EstadoCampo | undefined {
  const k = c.CampoId ? defs.value[c.CampoId]?.Chave : c.NomeCampoFixo ? `_${c.NomeCampoFixo}` : undefined
  return k ? estados.value[k] : undefined
}
/** O campo como o formulário deve mostrar: bloqueado e obrigatório já combinados com o estado do servidor. */
function efetivo(c: CampoForm): CampoForm {
  const e = estadoDe(c)
  if (!e) return { ...c, Obrigatorio: c.Obrigatorio || !!defDe(c)?.Obrigatorio }
  return { ...c, SomenteLeitura: c.SomenteLeitura || e.bloqueado, Obrigatorio: e.obrigatorio || (c.Obrigatorio && !e.bloqueado) }
}
async function carregarEstados() {
  const url = registroId.value ? `/api/formulas/estado/${props.entidade}/${registroId.value}` : `/api/formulas/estado/${props.entidade}`
  estados.value = await apiRequest<Record<string, EstadoCampo>>('GET', url).catch(() => ({}))
}

function camposDaSecao(secaoId: number | null) {
  return campos.value
    // campo personalizado inativo/removido some do formulário
    .filter(c => c.SecaoFormularioId === secaoId && c.Visivel && (!c.CampoId || defs.value[c.CampoId]) && !estadoDe(c)?.oculto)
    .sort((a, b) => a.Ordem - b.Ordem)
}

function toggleSecao(id: number) {
  if (secoesColapsadas.value.has(id)) secoesColapsadas.value.delete(id)
  else secoesColapsadas.value.add(id)
  secoesColapsadas.value = new Set(secoesColapsadas.value)
}

async function carregarFormulario() {
  carregando.value = true
  try {
    const resForm = await odataGet<any>('Formularios', { filter: `EntidadeAlvo eq '${props.entidade}' and Padrao eq true`, top: 1 })
    if (!resForm.value.length) { carregando.value = false; return }
    const formId = resForm.value[0].Id
    const [resSecoes, resCampos] = await Promise.all([
      odataGet<SecaoForm>('SecoesFormulario', { filter: `FormularioId eq ${formId}`, orderby: 'Ordem asc', top: 100 }),
      odataGet<CampoForm>('CamposFormulario', { filter: `FormularioId eq ${formId}`, orderby: 'Ordem asc', top: 100 })
    ])
    secoes.value = resSecoes.value
    campos.value = resCampos.value
    secoesColapsadas.value = new Set(resSecoes.value.filter(s => s.IniciaColapsada).map(s => s.Id))
    defs.value = await carregarDefinicoes(resCampos.value.map(c => c.CampoId).filter((i): i is number => !!i))
  } finally { carregando.value = false }
}

async function carregarDados() {
  if (!registroId.value) return
  try {
    const data = await odataRequest<Record<string, any>>('GET', `${props.endpoint}(${registroId.value})`)
    for (const c of campos.value) {
      const key = c.NomeCampoFixo
      if (key && data[key] !== undefined) valores.value[key] = data[key]
    }
    if (campos.value.some(c => c.CampoId)) {
      const personalizados = await lerValores(props.entidade, registroId.value)
      for (const c of campos.value) {
        if (!c.CampoId || personalizados[c.CampoId] === undefined) continue
        const v = personalizados[c.CampoId]
        // <input type="datetime-local"> não aceita fuso/segundos
        valores.value[chave(c)] = defs.value[c.CampoId]?.Tipo === 'DataHora' && typeof v === 'string' ? v.slice(0, 16) : v
      }
    }
  } catch {}
}

const vazio = (v: unknown) => v === undefined || v === '' || v === null || (Array.isArray(v) && v.length === 0)
/** Obrigatório: consentimento só vale aceito; assinatura, existente ou desenhada. */
function semValor(def: CampoDef | undefined, v: unknown): boolean {
  if (def?.Tipo === 'Consentimento') return !(v === true || (ehConsentimento(v) && v.aceito))
  if (def?.Tipo === 'Assinatura') return !(ehAssinatura(v) || ehAssinaturaPendente(v))
  return vazio(v)
}

async function salvar() {
  erro.value = ''
  const faltando = campos.value.find((c) => {
    const e = efetivo(c)
    return c.Visivel && !estadoDe(c)?.oculto && e.Obrigatorio && !e.SomenteLeitura && (!c.CampoId || defs.value[c.CampoId]) && semValor(defDe(c), valores.value[chave(c)])
  })
  if (faltando) { erro.value = `Preencha o campo \"${faltando.Rotulo || defDe(faltando)?.Nome || faltando.NomeCampoFixo}\".`; return }
  salvando.value = true
  try {
    const eraEdicao = !!registroId.value
    const payload: Record<string, any> = {}
    const personalizados: Record<string, ValorSimples> = {}
    for (const c of campos.value) {
      const v = valores.value[chave(c)]
      if (c.CampoId) {
        // campo personalizado: ao editar envia também os vazios (para limpar o valor)
        // Anexo e assinatura: enviados e removidos pelo próprio campo. Data relativa: calculada. Consentimento: só o aceite marcado agora (boolean).
        const tipo = defs.value[c.CampoId]?.Tipo
        if (tipo && !['Anexo', 'Assinatura', 'DataRelativa'].includes(tipo) && !(tipo === 'Consentimento' && typeof v !== 'boolean') && !estadoDe(c)?.oculto && (modoEdicao.value || !vazio(v))) personalizados[String(c.CampoId)] = vazio(v) ? null : v
      } else if (c.NomeCampoFixo && !vazio(v)) {
        payload[c.NomeCampoFixo] = v
      }
    }

    const enviar = async (cabecalhos?: Record<string, string>) => {
      if (registroId.value) {
        await odataRequest('PATCH', `${props.endpoint}(${registroId.value})`, payload, cabecalhos)
      } else {
        const criado = await odataRequest<{ Id: number }>('POST', props.endpoint, payload, cabecalhos)
        registroId.value = criado.Id
      }
    }
    try {
      await enviar()
    } catch (e) {
      // 409 = aviso que o usuário pode confirmar (ex.: já existe um cliente com este nome)
      if (e instanceof ApiError && e.status === 409 && window.confirm(`${e.message}\n\nSalvar mesmo assim?`)) await enviar({ 'X-Confirmar-Duplicidade': '1' })
      else throw e
    }

    // Cadastro novo: os arquivos escolhidos sobem logo depois de criar, antes dos valores (o servidor confere o anexo obrigatório ao gravar).
    const falhasEnvio: string[] = []
    if (!eraEdicao) {
      for (const c of campos.value) {
        const def = c.CampoId ? defs.value[c.CampoId] : undefined
        if (!def || def.Tipo !== 'Anexo' || estadoDe(c)?.oculto) continue
        const r = await enviarArquivosPendentes(props.entidade, registroId.value!, def, valores.value[chave(c)], c.Rotulo || def.Nome)
        valores.value[chave(c)] = r.valor
        if (r.erro) falhasEnvio.push(r.erro)
        // Reenvia a lista que subiu: o servidor confere aí o anexo obrigatório (inclusive com campo vazio).
        personalizados[String(c.CampoId)] = r.valor.map((a) => a.id) as unknown as ValorSimples
      }
    }
    // Cadastro novo: a assinatura desenhada sobe agora que o registro existe.
    if (!eraEdicao) {
      for (const c of campos.value) {
        const def = c.CampoId ? defs.value[c.CampoId] : undefined
        if (!def || def.Tipo !== 'Assinatura' || estadoDe(c)?.oculto) continue
        const falha = await enviarAssinaturaPendente(props.entidade, registroId.value!, def, valores.value[chave(c)], c.Rotulo || def.Nome)
        if (falha) falhasEnvio.push(falha)
      }
    }
    if (Object.keys(personalizados).length) {
      try { await salvarValores(props.entidade, registroId.value!, personalizados) }
      catch (e: any) {
        if (!falhasEnvio.length) { erro.value = `O cadastro foi salvo, mas há campos personalizados com problema: ${e.message ?? 'erro ao salvar'}`; return }
      }
    }
    if (falhasEnvio.length) { erro.value = `O cadastro foi salvo, mas ${falhasEnvio.join('; ')}. Abra o registro para anexar.`; return }
    emit('salvo'); emit('fechar')
  } catch (e: any) { erro.value = e.message ?? 'Erro ao salvar' } finally { salvando.value = false }
}

async function excluir() {
  if (!registroId.value || !confirm('Deseja realmente excluir?')) return
  try { await odataDelete(props.endpoint, registroId.value); emit('salvo'); emit('fechar') } catch (e: any) { erro.value = e.message ?? 'Erro' }
}

// ---- Consulta de CNPJ (só ao criar cliente): ao sair do campo Documento com um CNPJ válido, preenche os campos vazios.
interface DadosCnpj {
  RazaoSocial?: string | null; NomeFantasia?: string | null; Email?: string | null; Telefone?: string | null
  Cep?: string | null; Endereco?: string | null; Cidade?: string | null; Estado?: string | null; Situacao?: string | null
}
const buscandoCnpj = ref(false)
const avisoCnpj = ref('')
const erroCnpj = ref('')
let ultimoCnpj = ''

function cnpjValido(d: string): boolean {
  if (d.length !== 14 || /^(\d)\1+$/.test(d)) return false
  const dv = (n: number) => {
    let soma = 0, peso = n - 7
    for (let i = 0; i < n; i++) { soma += Number(d[i]) * peso; peso = peso === 2 ? 9 : peso - 1 }
    const r = soma % 11
    return r < 2 ? 0 : 11 - r
  }
  return dv(12) === Number(d[12]) && dv(13) === Number(d[13])
}

function aoSairDoCampo(e: FocusEvent) {
  if (props.entidade !== 'Cliente' || modoEdicao.value) return
  if (!(e.target as HTMLElement | null)?.closest?.('[data-campo="Documento"]')) return
  void buscarCnpj()
}

async function buscarCnpj() {
  const digitos = String(valores.value['Documento'] ?? '').replace(/\D/g, '')
  if (!cnpjValido(digitos) || digitos === ultimoCnpj) return
  ultimoCnpj = digitos
  avisoCnpj.value = ''; erroCnpj.value = ''
  buscandoCnpj.value = true
  try {
    const d = await apiRequest<DadosCnpj>('GET', `/api/cnpj/${digitos}`)
    if (ultimoCnpj !== digitos) return // o usuário trocou o CNPJ durante a busca
    const pode = (nome: string) => campos.value.some(c => !c.CampoId && c.NomeCampoFixo === nome && c.Visivel && !efetivo(c).SomenteLeitura)
    const preencher = (nome: string, valor?: string | null) => {
      if (valor && pode(nome) && vazio(valores.value[nome])) valores.value[nome] = valor
    }
    preencher('RazaoSocial', d.RazaoSocial)
    preencher('Nome', d.NomeFantasia || d.RazaoSocial)
    preencher('Email', d.Email)
    preencher('Telefone', d.Telefone)
    preencher('Cep', d.Cep)
    preencher('Endereco', d.Endereco)
    preencher('Cidade', d.Cidade)
    preencher('Estado', d.Estado)
    avisoCnpj.value = `Dados preenchidos pela Receita${d.Situacao ? ` (situação: ${d.Situacao})` : ''}. Confira antes de criar.`
  } catch (e: any) {
    if (ultimoCnpj !== digitos) return
    erroCnpj.value = e?.message ?? 'Não foi possível consultar o CNPJ. Preencha os dados manualmente.'
  } finally { if (ultimoCnpj === digitos) buscandoCnpj.value = false }
}

onMounted(async () => { await carregarFormulario(); await Promise.all([carregarDados(), carregarEstados()]) })
</script>

<template>
<div class="fd-overlay" @click.self="emit('fechar')">
  <div class="fd-modal" role="dialog" aria-modal="true" :aria-label="`${modoEdicao ? 'Editar' : 'Novo'} ${titulo.toLowerCase()}`">
    <div class="fd-head">
      <h3>{{ modoEdicao ? 'Editar' : 'Novo' }} {{ titulo.toLowerCase() }}</h3>
      <button class="fd-close" type="button" aria-label="Fechar" @click="emit('fechar')"><i class="mdi mdi-close" aria-hidden="true"></i></button>
    </div>
    <div class="fd-body" @focusout="aoSairDoCampo">
      <p v-if="buscandoCnpj" class="fd-nota" role="status">Buscando dados do CNPJ…</p>
      <p v-else-if="avisoCnpj" class="fd-nota" role="status">{{ avisoCnpj }}</p>
      <p v-else-if="erroCnpj" class="fd-nota fd-nota-erro" role="status">{{ erroCnpj }}</p>
      <div v-if="carregando" class="fd-loading">Carregando formulário...</div>
      <template v-else>
        <!-- Campos sem seção -->
        <div v-if="camposDaSecao(null).length" class="fd-grid">
          <CampoDoFormulario v-for="c in camposDaSecao(null)" :key="c.Id" :style="larguraDe(c, 2)" :data-campo="c.NomeCampoFixo" v-model="valores[chave(c)]" :campo="efetivo(c)" :def="defDe(c)" :entidade="entidade" :registro-id="registroId" />
        </div>
        <!-- Seções -->
        <div v-for="s in secoes" :key="s.Id" class="fd-secao">
          <button class="fd-secao-head" @click="s.Colapsavel && toggleSecao(s.Id)">
            <i v-if="s.Colapsavel" class="mdi" :class="secoesColapsadas.has(s.Id) ? 'mdi-chevron-right' : 'mdi-chevron-down'"></i>
            <span>{{ s.Nome }}</span>
          </button>
          <div v-if="!secoesColapsadas.has(s.Id)" class="fd-grid" :style="{ '--fd-colunas': s.Colunas || 2 }">
            <CampoDoFormulario v-for="c in camposDaSecao(s.Id)" :key="c.Id" :style="larguraDe(c, s.Colunas || 2)" :data-campo="c.NomeCampoFixo" v-model="valores[chave(c)]" :campo="efetivo(c)" :def="defDe(c)" :entidade="entidade" :registro-id="registroId" />
          </div>
        </div>
      </template>
      <p v-if="erro" class="fd-erro" role="alert">{{ erro }}</p>
    </div>
    <div class="fd-foot">
      <button v-if="modoEdicao" class="fd-btn-del" @click="excluir"><i class="mdi mdi-delete-outline"></i> Excluir</button>
      <div style="flex:1"></div>
      <button class="fd-btn-cancel" @click="emit('fechar')">Cancelar</button>
      <button class="fd-btn-save" :disabled="salvando" @click="salvar"><i class="mdi mdi-check" aria-hidden="true"></i> {{ salvando ? 'Salvando...' : modoEdicao ? 'Salvar' : 'Criar' }}</button>
    </div>
  </div>
</div>
</template>

<style scoped>
.fd-overlay{position:fixed;inset:0;background:rgba(0,0,0,.7);z-index:1000;display:flex;align-items:flex-start;justify-content:center;padding:40px 20px;overflow-y:auto}
.fd-modal{background:var(--bg-primary);border:1px solid var(--border);border-radius:14px;width:680px;max-width:95vw;display:flex;flex-direction:column;box-shadow:0 24px 64px rgba(0,0,0,.5)}
.fd-head{display:flex;align-items:center;justify-content:space-between;padding:18px 24px;border-bottom:1px solid var(--border)}
.fd-head h3{font-size:16px;font-weight:600;color:var(--text-primary);margin:0}
.fd-close{background:none;border:none;color:var(--text-muted);cursor:pointer;font-size:20px}.fd-close:hover{color:var(--text-primary)}
.fd-body{padding:24px;max-height:65vh;overflow-y:auto}
.fd-loading{text-align:center;padding:40px;color:var(--text-muted)}
.fd-grid{display:grid;grid-template-columns:repeat(var(--fd-colunas,2),minmax(0,1fr));gap:16px;margin-bottom:8px}
.fd-grid>*{grid-column:span var(--fd-span,1)}
@media (max-width:640px){.fd-grid{grid-template-columns:minmax(0,1fr)}.fd-grid>*{grid-column:auto}}
.fd-secao{margin-top:16px;border:1px solid var(--border);border-radius:10px;overflow:hidden}
.fd-secao-head{display:flex;align-items:center;gap:8px;width:100%;padding:12px 16px;border:none;background:var(--bg-secondary);color:var(--text-primary);font-size:13px;font-weight:600;cursor:pointer;text-align:left}
.fd-secao-head:hover{background:var(--bg-elevated)}
.fd-secao-head .mdi{font-size:16px;color:var(--text-muted)}
.fd-secao .fd-grid{padding:16px}
.fd-nota{font-size:12px;color:var(--text-muted);margin:0 0 12px;padding:6px 10px;background:var(--bg-secondary);border-radius:6px}
.fd-nota-erro{color:#ef4444}
.fd-erro{color:#ef4444;font-size:13px;margin-top:12px;padding:8px 12px;background:rgba(239,68,68,.08);border-radius:6px}
.fd-foot{display:flex;align-items:center;gap:10px;padding:14px 24px;border-top:1px solid var(--border)}
.fd-btn-del{display:flex;align-items:center;gap:4px;padding:8px 14px;border:1px solid rgba(239,68,68,.3);border-radius:8px;background:transparent;color:#ef4444;font-size:13px;cursor:pointer}.fd-btn-del:hover{background:rgba(239,68,68,.1)}
.fd-btn-cancel{padding:8px 16px;border:1px solid var(--border);border-radius:8px;background:transparent;color:var(--text-secondary);font-size:13px;cursor:pointer}.fd-btn-cancel:hover{background:var(--bg-elevated)}
.fd-btn-save{display:flex;align-items:center;gap:6px;padding:8px 20px;border:none;border-radius:8px;background:var(--accent);color:#000;font-size:13px;font-weight:600;cursor:pointer}.fd-btn-save:hover{background:var(--accent-hover)}.fd-btn-save:disabled{opacity:.4;cursor:not-allowed}
</style>
