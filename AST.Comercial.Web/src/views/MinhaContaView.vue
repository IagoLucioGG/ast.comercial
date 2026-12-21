<script setup lang="ts">
// Senha e verificação em duas etapas do usuário logado.
// Com `restrito` (senha vencida ou MFA exigido pela empresa) é a única tela liberada: o servidor recusa o resto.
import { computed, onMounted, ref } from 'vue'
import { useRouter } from 'vue-router'
import { apiRequest, odataAction, renovarSessao, definirRestricao, ApiError } from '@/services/api'
import { useAuthStore } from '@/stores/auth'
import { useToast } from '@/composables/useToast'
import { descreverPolitica, formatarChave, type PoliticaSenha } from '@/composables/seguranca'
import AgendaAssinatura from '@/components/conta/AgendaAssinatura.vue'

const props = defineProps<{ restrito?: boolean }>()

interface Sessao {
  restricao: string | null
  mfaAtivo: boolean
  mfaObrigatorio: boolean
  senhaExpiraEmDias: number | null
  senhaVenceEm: string | null
  politica: PoliticaSenha
}
interface StatusMfa { ativo: boolean; obrigatorioNaEmpresa: boolean; codigosRecuperacaoRestantes: number }

const router = useRouter()
const auth = useAuthStore()
const toast = useToast()
const sessao = ref<Sessao | null>(null)
const mfa = ref<StatusMfa | null>(null)
const carregando = ref(true)
const erroCarga = ref('')

const restricao = computed(() => (props.restrito ? sessao.value?.restricao ?? localStorage.getItem('restricao') : null))
const mostrarSenha = computed(() => !props.restrito || restricao.value === 'senha_expirada')
const mostrarMfa = computed(() => !props.restrito || restricao.value === 'mfa_obrigatorio')
const exigencias = computed(() => (sessao.value ? descreverPolitica(sessao.value.politica) : []))

function msg(e: unknown, padrao = 'Não foi possível concluir.') {
  return e instanceof ApiError || e instanceof Error ? e.message || padrao : padrao
}

async function carregar() {
  carregando.value = true
  erroCarga.value = ''
  try {
    // Com a senha vencida o servidor só libera a troca de senha: o status do MFA fica para depois.
    const pularMfa = props.restrito && localStorage.getItem('restricao') === 'senha_expirada'
    const [s, m] = await Promise.all([
      apiRequest<Sessao>('GET', '/api/autenticacao/sessao'),
      pularMfa ? Promise.resolve(null) : apiRequest<StatusMfa>('GET', '/api/mfa/status').catch(() => null),
    ])
    sessao.value = s
    mfa.value = m
    // A pendência pode já ter sido resolvida (ex.: outro dispositivo): renova e segue.
    if (props.restrito && !s.restricao) await liberar()
  } catch (e) {
    erroCarga.value = msg(e, 'Não foi possível carregar sua conta.')
  } finally {
    carregando.value = false
  }
}
onMounted(carregar)

/** Pendência resolvida: pede um token novo (sem a restrição) e entra no sistema. */
async function liberar() {
  const ok = await renovarSessao()
  if (!ok) {
    toast.info('Entre novamente para continuar.')
    auth.logout()
    return
  }
  if (localStorage.getItem('restricao')) {
    await carregar()
    return
  }
  definirRestricao(null)
  router.replace({ name: 'home' })
}

// ---------------------------------------------------------------- senha
const senhaAtual = ref('')
const novaSenha = ref('')
const confirmacao = ref('')
const erroSenha = ref('')
const trocando = ref(false)

async function trocarSenha() {
  erroSenha.value = ''
  if (!senhaAtual.value || !novaSenha.value) { erroSenha.value = 'Preencha a senha atual e a nova.'; return }
  if (novaSenha.value !== confirmacao.value) { erroSenha.value = 'A confirmação não confere com a nova senha.'; return }
  const id = auth.usuario?.usuarioId
  if (!id) return
  trocando.value = true
  try {
    await odataAction('Usuarios', id, 'AlterarSenha', { SenhaAtual: senhaAtual.value, NovaSenha: novaSenha.value })
    senhaAtual.value = novaSenha.value = confirmacao.value = ''
    toast.success('Senha alterada.')
    if (props.restrito) await liberar()
    else await carregar()
  } catch (e) {
    erroSenha.value = msg(e)
  } finally {
    trocando.value = false
  }
}

// ---------------------------------------------------------------- MFA
const configuracao = ref<{ chave: string; uriOtpAuth: string; qrCode?: string } | null>(null)
const codigoAtivacao = ref('')
const erroMfa = ref('')
const ocupado = ref(false)
const codigosNovos = ref<string[]>([])

async function iniciarMfa() {
  erroMfa.value = ''
  ocupado.value = true
  try {
    configuracao.value = await apiRequest('POST', '/api/mfa/configurar')
    codigoAtivacao.value = ''
  } catch (e) {
    erroMfa.value = msg(e)
  } finally {
    ocupado.value = false
  }
}

async function confirmarMfa() {
  erroMfa.value = ''
  if (!codigoAtivacao.value.trim()) { erroMfa.value = 'Digite o código de 6 dígitos do aplicativo.'; return }
  ocupado.value = true
  try {
    const r = await apiRequest<{ codigosRecuperacao: string[] }>('POST', '/api/mfa/ativar', { codigo: codigoAtivacao.value.trim() })
    codigosNovos.value = r.codigosRecuperacao
    configuracao.value = null
    toast.success('Verificação em duas etapas ativada.')
  } catch (e) {
    erroMfa.value = msg(e)
  } finally {
    ocupado.value = false
  }
}

/** Depois de guardar os códigos: na tela restrita, libera o sistema; senão, recarrega o status. */
async function concluirCodigos() {
  codigosNovos.value = []
  if (props.restrito) await liberar()
  else await carregar()
}

// Desativar / novos códigos: pedem a senha (ou, para desativar, um código).
const acao = ref<'desativar' | 'codigos' | null>(null)
const senhaConfirma = ref('')
const codigoConfirma = ref('')

function abrirAcao(a: 'desativar' | 'codigos') {
  acao.value = a
  senhaConfirma.value = ''
  codigoConfirma.value = ''
  erroMfa.value = ''
}

async function executarAcao() {
  erroMfa.value = ''
  if (!senhaConfirma.value && !(acao.value === 'desativar' && codigoConfirma.value.trim())) {
    erroMfa.value = acao.value === 'desativar' ? 'Informe a senha ou um código.' : 'Informe a senha.'
    return
  }
  ocupado.value = true
  try {
    if (acao.value === 'desativar') {
      await apiRequest('POST', '/api/mfa/desativar', { senha: senhaConfirma.value || null, codigo: codigoConfirma.value.trim() || null })
      toast.success('Verificação em duas etapas desativada.')
      acao.value = null
      await carregar()
    } else {
      const r = await apiRequest<{ codigosRecuperacao: string[] }>('POST', '/api/mfa/codigos-recuperacao', { senha: senhaConfirma.value })
      codigosNovos.value = r.codigosRecuperacao
      acao.value = null
    }
  } catch (e) {
    erroMfa.value = msg(e)
  } finally {
    ocupado.value = false
  }
}

async function copiar(texto: string, aviso: string) {
  try { await navigator.clipboard.writeText(texto); toast.info(aviso) } catch { toast.warning('Não foi possível copiar.') }
}

function baixarCodigos() {
  const conteudo = `Códigos de recuperação do AST Comercial (${auth.nome})\nCada código vale uma vez.\n\n${codigosNovos.value.join('\n')}\n`
  const url = URL.createObjectURL(new Blob([conteudo], { type: 'text/plain;charset=utf-8' }))
  const a = document.createElement('a')
  a.href = url
  a.download = 'codigos-recuperacao-ast.txt'
  a.click()
  URL.revokeObjectURL(url)
}

const venceEm = computed(() => sessao.value?.senhaVenceEm ? new Date(sessao.value.senhaVenceEm).toLocaleDateString('pt-BR') : null)
</script>

<template>
  <div class="mc" :class="{ 'mc-restrito': restrito }">
    <header class="mc-topo">
      <h1><i class="mdi mdi-account-lock-outline" aria-hidden="true"></i> {{ restrito ? 'Antes de continuar' : 'Minha conta' }}</h1>
      <p v-if="restrito && restricao === 'senha_expirada'" class="mc-alerta" role="alert">Sua senha venceu. Crie uma senha nova para continuar.</p>
      <p v-else-if="restrito && restricao === 'mfa_obrigatorio'" class="mc-alerta" role="alert">Sua empresa exige a verificação em duas etapas. Configure o aplicativo autenticador para continuar.</p>
      <p v-else class="mc-sub">{{ auth.nome }}</p>
    </header>

    <div v-if="carregando && !sessao" class="mc-vazio">Carregando...</div>
    <div v-else-if="erroCarga" class="mc-erro">{{ erroCarga }} <button class="mc-btn" @click="carregar">Tentar novamente</button></div>
    <template v-else-if="sessao">
      <!-- Senha -->
      <section v-if="mostrarSenha" class="mc-card" aria-labelledby="mc-senha-titulo">
        <h2 id="mc-senha-titulo">Senha</h2>
        <p v-if="venceEm && !restrito" class="mc-nota">Sua senha vale até {{ venceEm }}.</p>
        <form class="mc-form" @submit.prevent="trocarSenha">
          <label for="mc-atual">Senha atual</label>
          <input id="mc-atual" v-model="senhaAtual" type="password" autocomplete="current-password" maxlength="100" />
          <label for="mc-nova">Nova senha</label>
          <input id="mc-nova" v-model="novaSenha" type="password" autocomplete="new-password" maxlength="100" />
          <label for="mc-conf">Confirmar nova senha</label>
          <input id="mc-conf" v-model="confirmacao" type="password" autocomplete="new-password" maxlength="100" />
          <ul class="mc-regras" aria-label="Regras da senha">
            <li v-for="r in exigencias" :key="r">{{ r }}</li>
          </ul>
          <p v-if="erroSenha" class="mc-invalido" role="alert">{{ erroSenha }}</p>
          <div class="mc-acoes"><button class="mc-btn primario" type="submit" :disabled="trocando">{{ trocando ? 'Salvando...' : 'Trocar senha' }}</button></div>
        </form>
      </section>

      <!-- Verificação em duas etapas -->
      <section v-if="mostrarMfa" class="mc-card" aria-labelledby="mc-mfa-titulo">
        <h2 id="mc-mfa-titulo">Verificação em duas etapas</h2>

        <!-- Códigos de recuperação recém-gerados: mostrados uma vez só -->
        <div v-if="codigosNovos.length" class="mc-codigos">
          <p class="mc-nota"><strong>Guarde estes códigos de recuperação.</strong> Cada um vale uma vez e serve para entrar sem o celular. Eles não serão mostrados de novo.</p>
          <ul aria-label="Códigos de recuperação">
            <li v-for="c in codigosNovos" :key="c"><code>{{ c }}</code></li>
          </ul>
          <div class="mc-acoes">
            <button class="mc-btn" type="button" @click="copiar(codigosNovos.join('\n'), 'Códigos copiados.')"><i class="mdi mdi-content-copy"></i> Copiar</button>
            <button class="mc-btn" type="button" @click="baixarCodigos"><i class="mdi mdi-download"></i> Baixar</button>
            <button class="mc-btn primario" type="button" @click="concluirCodigos">{{ restrito ? 'Guardei, continuar' : 'Guardei os códigos' }}</button>
          </div>
        </div>

        <template v-else-if="mfa?.ativo">
          <p class="mc-estado ativo"><i class="mdi mdi-shield-check" aria-hidden="true"></i> Ativa. O login pede o código do aplicativo autenticador.</p>
          <p class="mc-nota">Códigos de recuperação disponíveis: {{ mfa.codigosRecuperacaoRestantes }}.</p>
          <div v-if="!acao" class="mc-acoes">
            <button class="mc-btn" type="button" @click="abrirAcao('codigos')">Gerar novos códigos</button>
            <button v-if="!mfa.obrigatorioNaEmpresa" class="mc-btn perigo" type="button" @click="abrirAcao('desativar')">Desativar</button>
          </div>
          <p v-if="mfa.obrigatorioNaEmpresa" class="mc-nota">Sua empresa exige a verificação em duas etapas.</p>
          <form v-if="acao" class="mc-form" @submit.prevent="executarAcao">
            <label for="mc-conf-senha">Senha</label>
            <input id="mc-conf-senha" v-model="senhaConfirma" type="password" autocomplete="current-password" maxlength="100" />
            <template v-if="acao === 'desativar'">
              <label for="mc-conf-codigo">ou código de verificação</label>
              <input id="mc-conf-codigo" v-model="codigoConfirma" type="text" inputmode="numeric" autocomplete="one-time-code" maxlength="20" />
            </template>
            <p v-if="erroMfa" class="mc-invalido" role="alert">{{ erroMfa }}</p>
            <div class="mc-acoes">
              <button class="mc-btn" type="button" @click="acao = null">Cancelar</button>
              <button class="mc-btn" :class="acao === 'desativar' ? 'perigo' : 'primario'" type="submit" :disabled="ocupado">
                {{ acao === 'desativar' ? 'Desativar' : 'Gerar códigos' }}
              </button>
            </div>
          </form>
        </template>

        <template v-else>
          <p class="mc-estado"><i class="mdi mdi-shield-off-outline" aria-hidden="true"></i> Desativada.</p>
          <p class="mc-nota">Use um aplicativo autenticador (Google Authenticator, Microsoft Authenticator, Authy etc.). Depois da senha, o login vai pedir o código de 6 dígitos.</p>
          <div v-if="!configuracao" class="mc-acoes">
            <button class="mc-btn primario" type="button" :disabled="ocupado" @click="iniciarMfa">Ativar</button>
          </div>
          <form v-else class="mc-form" @submit.prevent="confirmarMfa">
            <p class="mc-passo">1. No aplicativo, leia o QR code ou digite a chave:</p>
            <div class="mc-chave">
              <code aria-label="Chave do autenticador">{{ formatarChave(configuracao.chave) }}</code>
              <button class="mc-btn" type="button" @click="copiar(configuracao.chave, 'Chave copiada.')"><i class="mdi mdi-content-copy"></i> Copiar</button>
            </div>
            <img v-if="configuracao.qrCode" class="mc-qr" :src="configuracao.qrCode" width="180" height="180" alt="QR code para o aplicativo autenticador" />
            <p class="mc-nota">No celular, você também pode <a :href="configuracao.uriOtpAuth">abrir direto no aplicativo</a>.</p>
            <label for="mc-codigo">2. Digite o código que o aplicativo mostra</label>
            <input id="mc-codigo" v-model="codigoAtivacao" type="text" inputmode="numeric" autocomplete="one-time-code" maxlength="7" placeholder="000000" />
            <p v-if="erroMfa" class="mc-invalido" role="alert">{{ erroMfa }}</p>
            <div class="mc-acoes">
              <button v-if="!restrito" class="mc-btn" type="button" @click="configuracao = null">Cancelar</button>
              <button class="mc-btn primario" type="submit" :disabled="ocupado">{{ ocupado ? 'Confirmando...' : 'Confirmar' }}</button>
            </div>
          </form>
          <p v-if="erroMfa && !configuracao" class="mc-invalido" role="alert">{{ erroMfa }}</p>
        </template>
      </section>
    </template>

    <AgendaAssinatura v-if="!restrito" />
    <div v-if="restrito" class="mc-acoes mc-sair">
      <button class="mc-btn" type="button" @click="auth.logout()"><i class="mdi mdi-logout"></i> Sair</button>
    </div>
  </div>
</template>

<style scoped>
.mc { max-width: 620px; display: flex; flex-direction: column; gap: 16px; }
.mc-restrito { margin: 48px auto; padding: 0 16px; }
.mc-topo h1 { font-size: 20px; font-weight: 700; color: var(--text-primary); display: flex; align-items: center; gap: 8px; }
.mc-sub { color: var(--text-muted); font-size: 13px; margin-top: 4px; }
.mc-alerta { margin-top: 10px; padding: 10px 12px; border-radius: 8px; font-size: 13px; background: rgba(245, 158, 11, .1); border: 1px solid rgba(245, 158, 11, .35); color: var(--text-secondary); }
.mc-card { border: 1px solid var(--border); border-radius: 12px; background: var(--bg-surface); padding: 16px 18px; display: flex; flex-direction: column; gap: 10px; }
.mc-card h2 { font-size: 15px; font-weight: 600; color: var(--text-primary); }
.mc-form { display: flex; flex-direction: column; gap: 6px; }
.mc-form label { font-size: 11px; font-weight: 600; color: var(--text-muted); text-transform: uppercase; letter-spacing: .5px; margin-top: 6px; }
.mc-form input { background: var(--bg-secondary); border: 1px solid var(--border); color: var(--text-primary); border-radius: 8px; font-size: 14px; padding: 8px 10px; outline: none; }
.mc-form input:focus { border-color: var(--accent); }
.mc-regras { margin: 6px 0 0 18px; font-size: 12px; color: var(--text-muted); }
.mc-nota { font-size: 12px; color: var(--text-muted); line-height: 1.5; }
.mc-nota a { color: var(--accent); }
.mc-passo { font-size: 13px; color: var(--text-secondary); }
.mc-estado { font-size: 13px; color: var(--text-secondary); display: flex; align-items: center; gap: 6px; }
.mc-estado.ativo .mdi { color: #22c55e; }
.mc-qr { display: block; margin: 0 0 12px; background: #fff; padding: 8px; border-radius: 8px; }
.mc-chave { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; }
.mc-chave code, .mc-codigos code { font-family: monospace; font-size: 14px; background: var(--bg-secondary); border: 1px solid var(--border); border-radius: 6px; padding: 6px 10px; color: var(--text-primary); user-select: all; letter-spacing: 1px; }
.mc-codigos ul { list-style: none; display: grid; grid-template-columns: repeat(2, max-content); gap: 8px 16px; margin: 8px 0; }
.mc-acoes { display: flex; gap: 8px; justify-content: flex-end; flex-wrap: wrap; margin-top: 4px; }
.mc-sair { justify-content: center; }
.mc-invalido { font-size: 12px; color: var(--danger); }
.mc-vazio { color: var(--text-muted); font-size: 13px; }
.mc-erro { color: var(--danger); font-size: 13px; }
.mc-btn { display: inline-flex; align-items: center; gap: 6px; padding: 8px 14px; border-radius: 8px; font-size: 13px; font-weight: 600; cursor: pointer;
  border: 1px solid var(--border); background: var(--bg-surface); color: var(--text-secondary); font-family: inherit; }
.mc-btn:hover:not(:disabled) { background: var(--bg-elevated); color: var(--text-primary); }
.mc-btn:disabled { opacity: .5; cursor: not-allowed; }
.mc-btn.primario { background: var(--accent); border-color: var(--accent); color: #fff; }
.mc-btn.perigo { color: var(--danger); border-color: var(--danger); background: transparent; }
</style>
