<script setup lang="ts">
import { ref, computed, onMounted } from 'vue'
import { odataQuery, odataRequest, apiRequest, montarQuery } from '@/services/api'
import { useToast } from '@/composables/useToast'
import { usePermissoes } from '@/composables/usePermissoes'
import { IDIOMAS, PAISES, aplicarMascaraTelefone, definirRegiaoConta, mascaraTelefone } from '@/composables/formatosRegionais'
import { msgErro } from './comum/adminApi'
import './comum/admin-comum.css'

interface Empresa {
  Id: number; Nome: string; RazaoSocial: string | null; Cnpj: string | null; Email: string | null
  Telefone: string | null; Endereco: string | null; Cidade: string | null; Estado: string | null
  Cep: string | null; LogoUrl: string | null
  VendasIntegradasErp: boolean; NomeErp: string | null
  FusoHorario: string
  Idioma: string; PaisPadrao: string
}
type CampoEmpresa = Exclude<keyof Empresa, 'Id' | 'VendasIntegradasErp' | 'FusoHorario' | 'Idioma' | 'PaisPadrao'>

interface FusoOpcao { id: string; nome: string; grupo: string; horaAtual: string; deslocamento: string }
const FUSO_PADRAO = 'America/Sao_Paulo'

const CAMPOS: { chave: CampoEmpresa; rotulo: string; max: number; obrig?: boolean; largo?: boolean; tipo?: string }[] = [
  { chave: 'Nome', rotulo: 'Nome', max: 200, obrig: true },
  { chave: 'RazaoSocial', rotulo: 'Razão social', max: 200 },
  { chave: 'Cnpj', rotulo: 'CNPJ', max: 20 },
  { chave: 'Email', rotulo: 'E-mail', max: 150, tipo: 'email' },
  { chave: 'Telefone', rotulo: 'Telefone', max: 30, tipo: 'tel' },
  { chave: 'Cep', rotulo: 'CEP', max: 15 },
  { chave: 'Endereco', rotulo: 'Endereço', max: 300, largo: true },
  { chave: 'Cidade', rotulo: 'Cidade', max: 100 },
  { chave: 'Estado', rotulo: 'Estado', max: 50 },
  { chave: 'LogoUrl', rotulo: 'URL da logo nos documentos (PDF)', max: 500, largo: true },
  { chave: 'NomeErp', rotulo: 'Nome do ERP', max: 60 },
]
// "Nome do ERP" aparece na seção de integração de vendas, não na grade de dados cadastrais.
const CAMPOS_CADASTRAIS = CAMPOS.filter((c) => c.chave !== 'NomeErp')

const toast = useToast()
const original = ref<Empresa | null>(null)
const form = ref<Record<string, string>>({})
const vendasIntegradas = ref(false)
const fuso = ref(FUSO_PADRAO)
const fusos = ref<FusoOpcao[]>([])
const idioma = ref('pt-BR')
const pais = ref('BR')
const exemploFormatos = computed(() => {
  // Mostra como ficam número, moeda e data com a escolha atual (sem mudar o resto da tela antes de salvar).
  const locale = idioma.value === 'es' ? 'es-ES' : idioma.value
  const moeda = `R$ ${(1234567.89).toLocaleString(locale, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`
  return `${moeda} · ${new Date(2026, 0, 31).toLocaleDateString(locale)}`
})
const exemploTelefone = computed(() => mascaraTelefone(pais.value).replace(/9/g, '0'))
function digitarTelefone(e: Event) {
  const el = e.target as HTMLInputElement
  const apagando = (e as InputEvent).inputType?.startsWith('delete') ?? false
  form.value.Telefone = aplicarMascaraTelefone(el.value, pais.value, apagando)
}
// O fuso salvo pode não estar na lista curta (ex.: id do Windows ou outro fuso): continua selecionável.
const fusosBrasil = computed(() => fusos.value.filter((f) => f.grupo === 'Brasil'))
const fusosMundo = computed(() => fusos.value.filter((f) => f.grupo !== 'Brasil'))
const fusoForaDaLista = computed(() => !!fuso.value && !fusos.value.some((f) => f.id === fuso.value))
const rotuloFuso = (f: FusoOpcao) => `(${f.deslocamento}) ${f.nome}, agora ${f.horaAtual}`
const permissoes = usePermissoes()
const carregando = ref(false)
const erro = ref('')
const salvando = ref(false)
const erros = ref<Record<string, string>>({})

function paraForm(e: Empresa) {
  const f: Record<string, string> = {}
  for (const c of CAMPOS) f[c.chave] = (e[c.chave] ?? '') as string
  form.value = f
  vendasIntegradas.value = !!e.VendasIntegradasErp
  fuso.value = e.FusoHorario || FUSO_PADRAO
  idioma.value = e.Idioma || 'pt-BR'
  pais.value = e.PaisPadrao || 'BR'
}

async function carregarFusos() {
  try { fusos.value = await apiRequest<FusoOpcao[]>('GET', '/api/fusos-horario') } catch { fusos.value = [] }
}

async function carregar() {
  carregando.value = true
  erro.value = ''
  try {
    const r = await odataQuery<Empresa>(`Empresas${montarQuery({ $top: 1 })}`)
    original.value = r.value[0] ?? null
    if (original.value) paraForm(original.value)
  } catch (e) {
    erro.value = msgErro(e, 'Não foi possível carregar os dados da empresa.')
    toast.error(erro.value)
  } finally {
    carregando.value = false
  }
}
onMounted(() => { void carregar(); void carregarFusos() })

// Só envia o que mudou.
const alterados = computed(() => {
  const o = original.value
  if (!o) return {} as Record<string, string | boolean | null>
  const r: Record<string, string | boolean | null> = {}
  for (const c of CAMPOS) {
    const novo = (form.value[c.chave] ?? '').trim()
    const antigo = (o[c.chave] ?? '') as string
    if (novo !== antigo) r[c.chave] = novo === '' ? null : novo
  }
  if (vendasIntegradas.value !== !!o.VendasIntegradasErp) r.VendasIntegradasErp = vendasIntegradas.value
  if (fuso.value !== (o.FusoHorario || FUSO_PADRAO)) r.FusoHorario = fuso.value
  if (idioma.value !== (o.Idioma || 'pt-BR')) r.Idioma = idioma.value
  if (pais.value !== (o.PaisPadrao || 'BR')) r.PaisPadrao = pais.value
  return r
})
const sujo = computed(() => Object.keys(alterados.value).length > 0)

function validar(): boolean {
  const e: Record<string, string> = {}
  for (const c of CAMPOS) {
    const v = (form.value[c.chave] ?? '').trim()
    if (c.obrig && !v) e[c.chave] = `${c.rotulo} é obrigatório.`
    if (v.length > c.max) e[c.chave] = `${c.rotulo} deve ter no máximo ${c.max} caracteres.`
  }
  const email = (form.value.Email ?? '').trim()
  if (email && !email.includes('@')) e.Email = 'E-mail inválido.'
  const logo = (form.value.LogoUrl ?? '').trim()
  if (logo && !/^(https?:\/\/|\/)/.test(logo)) e.LogoUrl = 'Use uma URL começando com http://, https:// ou /.'
  erros.value = e
  return Object.keys(e).length === 0
}

async function salvar() {
  if (!original.value || !sujo.value || salvando.value || !validar()) return
  salvando.value = true
  try {
    const atualizado = await odataRequest<Empresa>('PATCH', `Empresas(${original.value.Id})`, alterados.value)
    original.value = { ...original.value, ...atualizado }
    paraForm(original.value)
    definirRegiaoConta(original.value.Idioma, original.value.PaisPadrao) // os formatos da tela já valem
    await permissoes.carregar(true) // o menu (Pedidos) acompanha a mudança na hora
    toast.success('Dados da empresa salvos.')
  } catch (e) {
    toast.error(msgErro(e))
  } finally {
    salvando.value = false
  }
}

function descartar() {
  if (original.value) paraForm(original.value)
  erros.value = {}
}

const logoOk = computed(() => /^(https?:\/\/|\/)/.test((form.value.LogoUrl ?? '').trim()))
</script>

<template>
  <div class="adm-tela">
    <div v-if="carregando" class="adm-vazio">Carregando...</div>
    <div v-else-if="erro" class="adm-erro">{{ erro }}<br /><button class="adm-btn" @click="carregar">Tentar novamente</button></div>
    <div v-else-if="!original" class="adm-vazio">Nenhuma empresa configurada.</div>
    <form v-else class="empresa-form" @submit.prevent="salvar">
      <div v-if="logoOk" class="logo-previa">
        <img :src="(form.LogoUrl ?? '').trim()" alt="Logo da empresa" />
      </div>
      <div class="adm-form adm-form-grade">
        <div v-for="c in CAMPOS_CADASTRAIS" :key="c.chave" class="adm-campo" :class="{ largo: c.largo }">
          <label :for="`emp-${c.chave}`">{{ c.rotulo }} <span v-if="c.obrig" class="adm-obrig" aria-hidden="true">*</span></label>
          <input :id="`emp-${c.chave}`" v-model="form[c.chave]" class="adm-input" :type="c.tipo ?? 'text'" :maxlength="c.max"
            :placeholder="c.chave === 'Telefone' ? exemploTelefone : undefined" @input="c.chave === 'Telefone' ? digitarTelefone($event) : undefined" />
          <span v-if="erros[c.chave]" class="adm-invalido" role="alert">{{ erros[c.chave] }}</span>
        </div>
      </div>

      <fieldset class="empresa-integracao">
        <legend>Fuso horário</legend>
        <div class="adm-campo">
          <label for="emp-fuso">Fuso horário da conta</label>
          <select id="emp-fuso" v-model="fuso" class="adm-select">
            <option v-if="fusoForaDaLista" :value="fuso">{{ fuso }}</option>
            <optgroup v-if="fusosBrasil.length" label="Brasil">
              <option v-for="f in fusosBrasil" :key="f.id" :value="f.id">{{ rotuloFuso(f) }}</option>
            </optgroup>
            <optgroup v-if="fusosMundo.length" label="Outros fusos">
              <option v-for="f in fusosMundo" :key="f.id" :value="f.id">{{ rotuloFuso(f) }}</option>
            </optgroup>
            <option v-if="!fusos.length && !fusoForaDaLista" :value="fuso">{{ fuso }}</option>
          </select>
          <small class="empresa-ajuda">
            Vale para datas e horários de fórmulas, documentos, e-mails de propostas e do Ast, e para o horário das automações
            "Periodicamente". Ao trocar o fuso, essas automações passam a rodar no mesmo horário do novo relógio.
          </small>
        </div>
      </fieldset>

      <fieldset class="empresa-integracao">
        <legend>Idioma e região</legend>
        <div class="empresa-par">
          <div class="adm-campo">
            <label for="emp-idioma">Formato de números, moeda e datas</label>
            <select id="emp-idioma" v-model="idioma" class="adm-select">
              <option v-for="i in IDIOMAS" :key="i.valor" :value="i.valor">{{ i.rotulo }}</option>
            </select>
          </div>
          <div class="adm-campo">
            <label for="emp-pais">País da conta (telefones)</label>
            <select id="emp-pais" v-model="pais" class="adm-select">
              <option v-for="p in PAISES" :key="p.codigo" :value="p.codigo">{{ p.nome }} (+{{ p.ddi }})</option>
            </select>
          </div>
        </div>
        <small class="empresa-ajuda">
          Exemplo: {{ exemploFormatos }}. Vale para números, moeda e datas na tela e nos documentos. Os textos do sistema continuam em português.
          O país define a máscara do telefone e o código usado no envio por WhatsApp; clientes de outro país aparecem com o código do país.
        </small>
      </fieldset>
      <fieldset class="empresa-integracao">
        <legend>Integração de vendas</legend>
        <label class="empresa-check">
          <input v-model="vendasIntegradas" type="checkbox" />
          <span>
            <strong>As vendas ganhas seguem para um ERP</strong>
            <small>O pedido nasce no ERP. Com isto ligado, o módulo Pedidos fica desativado (menu, telas e API) para todos os usuários.</small>
          </span>
        </label>
        <div v-if="vendasIntegradas" class="adm-campo">
          <label for="emp-NomeErp">Nome do ERP <small>(opcional, só para exibição)</small></label>
          <input id="emp-NomeErp" v-model="form.NomeErp" class="adm-input" type="text" maxlength="60" placeholder="Ex.: Bimer" />
        </div>
      </fieldset>
      <div class="empresa-acoes">
        <button type="button" class="adm-btn" :disabled="!sujo || salvando" @click="descartar">Descartar alterações</button>
        <button type="submit" class="adm-btn primario" :disabled="!sujo || salvando">{{ salvando ? 'Salvando...' : 'Salvar' }}</button>
      </div>
    </form>
  </div>
</template>

<style scoped>
.empresa-form { max-width: 720px; display: flex; flex-direction: column; gap: 18px; }
.empresa-acoes { display: flex; justify-content: flex-end; gap: 8px; }
.empresa-par { display: grid; grid-template-columns: repeat(auto-fit, minmax(240px, 1fr)); gap: 12px; }
.empresa-integracao { border: 1px solid var(--border); border-radius: 10px; padding: 14px 16px; display: flex; flex-direction: column; gap: 12px; }
.empresa-integracao legend { padding: 0 6px; font-size: 12px; color: var(--text-muted); }
.empresa-check { display: flex; align-items: flex-start; gap: 10px; cursor: pointer; }
.empresa-ajuda { font-size: 12px; color: var(--text-muted); line-height: 1.4; }
.empresa-check input { margin-top: 3px; accent-color: var(--accent); }
.empresa-check strong { display: block; font-size: 13px; color: var(--text-primary); }
.empresa-check small { display: block; font-size: 12px; color: var(--text-muted); margin-top: 2px; }
.logo-previa { width: 96px; height: 96px; border: 1px solid var(--border); border-radius: 12px; background: var(--bg-surface); display: flex; align-items: center; justify-content: center; overflow: hidden; }
.logo-previa img { max-width: 100%; max-height: 100%; object-fit: contain; }
</style>
