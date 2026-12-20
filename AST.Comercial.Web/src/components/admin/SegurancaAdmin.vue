<script setup lang="ts">
// Política de senha e verificação em duas etapas da empresa (campos da própria Empresa, PATCH em odata/Empresas).
import { ref, computed, onMounted } from 'vue'
import { odataQuery, odataRequest, montarQuery } from '@/services/api'
import { useToast } from '@/composables/useToast'
import { msgErro } from './comum/adminApi'
import './comum/admin-comum.css'

interface Politica {
  SenhaTamanhoMinimo: number
  SenhaExigeMaiuscula: boolean
  SenhaExigeMinuscula: boolean
  SenhaExigeNumero: boolean
  SenhaExigeSimbolo: boolean
  SenhaExpiracaoDias: number
  SenhaAvisoDias: number
  SenhaHistoricoQtd: number
  MfaObrigatorio: boolean
}
type Chave = keyof Politica
const CHAVES: Chave[] = [
  'SenhaTamanhoMinimo', 'SenhaExigeMaiuscula', 'SenhaExigeMinuscula', 'SenhaExigeNumero', 'SenhaExigeSimbolo',
  'SenhaExpiracaoDias', 'SenhaAvisoDias', 'SenhaHistoricoQtd', 'MfaObrigatorio',
]
const EXIGENCIAS: { chave: Chave; rotulo: string }[] = [
  { chave: 'SenhaExigeMaiuscula', rotulo: 'Letra maiúscula' },
  { chave: 'SenhaExigeMinuscula', rotulo: 'Letra minúscula' },
  { chave: 'SenhaExigeNumero', rotulo: 'Número' },
  { chave: 'SenhaExigeSimbolo', rotulo: 'Símbolo (! @ # $ ...)' },
]

const toast = useToast()
const empresaId = ref<number | null>(null)
const original = ref<Politica | null>(null)
const form = ref<Politica | null>(null)
const carregando = ref(false)
const erro = ref('')
const salvando = ref(false)
const erros = ref<Record<string, string>>({})

async function carregar() {
  carregando.value = true
  erro.value = ''
  try {
    const r = await odataQuery<Politica & { Id: number }>(`Empresas${montarQuery({ $top: 1, $select: ['Id', ...CHAVES].join(',') })}`)
    const e = r.value[0]
    if (e) {
      empresaId.value = e.Id
      const p = Object.fromEntries(CHAVES.map((c) => [c, e[c]])) as unknown as Politica
      original.value = p
      form.value = { ...p }
    }
  } catch (e) {
    erro.value = msgErro(e, 'Não foi possível carregar a política de segurança.')
    toast.error(erro.value)
  } finally {
    carregando.value = false
  }
}
onMounted(carregar)

const alterados = computed(() => {
  const r: Partial<Politica> = {}
  if (!form.value || !original.value) return r
  for (const c of CHAVES) if (form.value[c] !== original.value[c]) (r as Record<string, unknown>)[c] = form.value[c]
  return r
})
const sujo = computed(() => Object.keys(alterados.value).length > 0)
const expira = computed(() => (form.value?.SenhaExpiracaoDias ?? 0) > 0)

function inteiro(v: unknown): number { const n = Number(v); return Number.isFinite(n) ? Math.trunc(n) : NaN }

function validar(): boolean {
  const f = form.value!
  const e: Record<string, string> = {}
  f.SenhaTamanhoMinimo = inteiro(f.SenhaTamanhoMinimo)
  f.SenhaExpiracaoDias = inteiro(f.SenhaExpiracaoDias)
  f.SenhaAvisoDias = inteiro(f.SenhaAvisoDias)
  f.SenhaHistoricoQtd = inteiro(f.SenhaHistoricoQtd)
  if (!(f.SenhaTamanhoMinimo >= 6 && f.SenhaTamanhoMinimo <= 100)) e.SenhaTamanhoMinimo = 'Entre 6 e 100.'
  if (!(f.SenhaExpiracaoDias >= 0 && f.SenhaExpiracaoDias <= 3650)) e.SenhaExpiracaoDias = 'Entre 0 e 3650 dias.'
  if (!(f.SenhaAvisoDias >= 0 && f.SenhaAvisoDias <= 365)) e.SenhaAvisoDias = 'Entre 0 e 365 dias.'
  else if (f.SenhaExpiracaoDias > 0 && f.SenhaAvisoDias >= f.SenhaExpiracaoDias) e.SenhaAvisoDias = 'Precisa ser menor que a validade.'
  if (!(f.SenhaHistoricoQtd >= 0 && f.SenhaHistoricoQtd <= 24)) e.SenhaHistoricoQtd = 'Entre 0 e 24.'
  erros.value = e
  return Object.keys(e).length === 0
}

async function salvar() {
  if (!form.value || !empresaId.value || !sujo.value || salvando.value || !validar()) return
  salvando.value = true
  try {
    await odataRequest('PATCH', `Empresas(${empresaId.value})`, alterados.value)
    original.value = { ...form.value }
    toast.success('Política de segurança salva.')
  } catch (e) {
    toast.error(msgErro(e))
  } finally {
    salvando.value = false
  }
}

function descartar() {
  if (original.value) form.value = { ...original.value }
  erros.value = {}
}
</script>

<template>
  <div class="adm-tela">
    <div v-if="carregando" class="adm-vazio">Carregando...</div>
    <div v-else-if="erro" class="adm-erro">{{ erro }}<br /><button class="adm-btn" @click="carregar">Tentar novamente</button></div>
    <form v-else-if="form" class="seg-form" @submit.prevent="salvar">
      <fieldset class="seg-bloco">
        <legend>Política de senha</legend>
        <p class="seg-nota">Vale ao criar usuário, trocar e redefinir senha. Senhas atuais continuam valendo até a próxima troca.</p>
        <div class="adm-form adm-form-grade">
          <div class="adm-campo">
            <label for="seg-min">Tamanho mínimo</label>
            <input id="seg-min" v-model.number="form.SenhaTamanhoMinimo" class="adm-input" type="number" min="6" max="100" />
            <span v-if="erros.SenhaTamanhoMinimo" class="adm-invalido" role="alert">{{ erros.SenhaTamanhoMinimo }}</span>
          </div>
          <div class="adm-campo">
            <label for="seg-hist">Não repetir as últimas</label>
            <input id="seg-hist" v-model.number="form.SenhaHistoricoQtd" class="adm-input" type="number" min="0" max="24" />
            <span class="adm-ajuda">Senhas (0 = pode repetir).</span>
            <span v-if="erros.SenhaHistoricoQtd" class="adm-invalido" role="alert">{{ erros.SenhaHistoricoQtd }}</span>
          </div>
          <div class="adm-campo largo">
            <span class="seg-rotulo">Exigir na senha</span>
            <div class="seg-checks">
              <label v-for="x in EXIGENCIAS" :key="x.chave" class="seg-check">
                <input v-model="(form as Record<string, unknown>)[x.chave]" type="checkbox" /> {{ x.rotulo }}
              </label>
            </div>
          </div>
          <div class="adm-campo">
            <label for="seg-exp">Validade da senha (dias)</label>
            <input id="seg-exp" v-model.number="form.SenhaExpiracaoDias" class="adm-input" type="number" min="0" max="3650" />
            <span class="adm-ajuda">0 = não expira. Vencida, o usuário entra mas precisa trocar antes de continuar.</span>
            <span v-if="erros.SenhaExpiracaoDias" class="adm-invalido" role="alert">{{ erros.SenhaExpiracaoDias }}</span>
          </div>
          <div class="adm-campo">
            <label for="seg-aviso">Avisar antes (dias)</label>
            <input id="seg-aviso" v-model.number="form.SenhaAvisoDias" class="adm-input" type="number" min="0" max="365" :disabled="!expira" />
            <span class="adm-ajuda">Mostra "Sua senha vence em N dias".</span>
            <span v-if="erros.SenhaAvisoDias" class="adm-invalido" role="alert">{{ erros.SenhaAvisoDias }}</span>
          </div>
        </div>
      </fieldset>

      <fieldset class="seg-bloco">
        <legend>Verificação em duas etapas</legend>
        <label class="seg-check seg-check-grande">
          <input v-model="form.MfaObrigatorio" type="checkbox" />
          <span>
            <strong>Exigir de todos os usuários</strong>
            <small>Quem ainda não usa aplicativo autenticador configura no próximo login. Para redefinir o de alguém, use a Tabela de usuários.</small>
          </span>
        </label>
      </fieldset>

      <div class="seg-acoes">
        <button type="button" class="adm-btn" :disabled="!sujo || salvando" @click="descartar">Descartar alterações</button>
        <button type="submit" class="adm-btn primario" :disabled="!sujo || salvando">{{ salvando ? 'Salvando...' : 'Salvar' }}</button>
      </div>
    </form>
  </div>
</template>

<style scoped>
.seg-form { max-width: 720px; display: flex; flex-direction: column; gap: 18px; }
.seg-bloco { border: 1px solid var(--border); border-radius: 10px; padding: 14px 16px; display: flex; flex-direction: column; gap: 12px; }
.seg-bloco legend { padding: 0 6px; font-size: 12px; color: var(--text-muted); }
.seg-nota { font-size: 12px; color: var(--text-muted); margin: 0; }
.seg-rotulo { font-size: 11px; font-weight: 600; color: var(--text-muted); text-transform: uppercase; letter-spacing: .5px; }
.seg-checks { display: flex; flex-wrap: wrap; gap: 8px 18px; }
.seg-check { display: inline-flex; align-items: center; gap: 8px; font-size: 13px; color: var(--text-secondary); cursor: pointer; }
.seg-check input { accent-color: var(--accent); }
.seg-check-grande { align-items: flex-start; }
.seg-check-grande input { margin-top: 3px; }
.seg-check-grande strong { display: block; font-size: 13px; color: var(--text-primary); }
.seg-check-grande small { display: block; font-size: 12px; color: var(--text-muted); margin-top: 2px; }
.seg-acoes { display: flex; justify-content: flex-end; gap: 8px; }
</style>
