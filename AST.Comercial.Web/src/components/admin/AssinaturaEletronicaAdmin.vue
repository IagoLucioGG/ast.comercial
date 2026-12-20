<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useToast } from '@/composables/useToast'
import {
  obterConfiguracaoAssinatura, salvarConfiguracaoAssinatura, testarConexaoAssinatura, PROVEDORES_ASSINATURA, type ConfiguracaoAssinatura,
} from '@/composables/useAssinaturaApi'

/** Configurações > Integrações > Assinatura eletrônica: provedor, ambiente, credenciais (nunca voltam do servidor) e webhook. */
const toast = useToast()
const cfg = ref<ConfiguracaoAssinatura | null>(null)
const erro = ref('')
const habilitado = ref(false)
const provedor = ref('Clicksign')
const producao = ref(false)
const cofre = ref('')
const token = ref('')
const chaveSecreta = ref('')
const segredoWebhook = ref('')
const salvando = ref(false)
const testando = ref(false)
const resultadoTeste = ref<{ ok: boolean; texto: string } | null>(null)

const ehD4Sign = computed(() => provedor.value === 'D4Sign')
/** Trocar de provedor descarta as credenciais do anterior: a tela mostra tudo como "não configurado". */
const mesmoProvedor = computed(() => cfg.value?.provedor === provedor.value)
const tokenOk = computed(() => mesmoProvedor.value && !!cfg.value?.tokenConfigurado)
const chaveOk = computed(() => mesmoProvedor.value && !!cfg.value?.chaveSecretaConfigurada)
const segredoOk = computed(() => mesmoProvedor.value && !!cfg.value?.segredoWebhookConfigurado)
const urlWebhook = computed(() => {
  const u = cfg.value?.urlWebhook ?? ''
  const caminho = `/api/publico/assinatura/${provedor.value.toLowerCase()}`
  return u.startsWith('http') ? u.replace(/\/api\/publico\/assinatura\/.*$/, caminho) : `${window.location.origin}${caminho}`
})

function preencher(c: ConfiguracaoAssinatura) {
  cfg.value = c
  habilitado.value = c.habilitado
  provedor.value = c.provedor
  producao.value = c.producao
  cofre.value = c.cofre ?? ''
  token.value = ''
  chaveSecreta.value = ''
  segredoWebhook.value = ''
}

onMounted(async () => {
  try { preencher(await obterConfiguracaoAssinatura()) }
  catch (e) { erro.value = e instanceof Error ? e.message : 'Não foi possível carregar a configuração.' }
})

async function salvar(remover = false) {
  salvando.value = true
  resultadoTeste.value = null
  try {
    preencher(await salvarConfiguracaoAssinatura({
      habilitado: remover ? false : habilitado.value, provedor: provedor.value, producao: producao.value,
      cofre: ehD4Sign.value ? cofre.value || null : null,
      token: token.value || null, chaveSecreta: chaveSecreta.value || null, segredoWebhook: segredoWebhook.value || null,
      removerCredenciais: remover,
    }))
    toast.success(remover ? 'Credenciais removidas.' : 'Assinatura eletrônica salva.')
  } catch (e) { toast.error(e instanceof Error ? e.message : 'Não foi possível salvar.') }
  finally { salvando.value = false }
}

async function testar() {
  testando.value = true
  resultadoTeste.value = null
  try {
    const r = await testarConexaoAssinatura()
    resultadoTeste.value = { ok: true, texto: r.mensagem }
  } catch (e) { resultadoTeste.value = { ok: false, texto: e instanceof Error ? e.message : 'Falha no teste.' } }
  finally { testando.value = false }
}

async function copiarUrl() {
  try { await navigator.clipboard.writeText(urlWebhook.value); toast.success('Endereço copiado.') }
  catch { toast.warning('Não foi possível copiar. Selecione o endereço e copie.') }
}
</script>

<template>
  <section class="as" aria-labelledby="as-titulo">
    <h3 id="as-titulo">Assinatura eletrônica</h3>
    <p v-if="erro" class="as-erro" role="alert">{{ erro }}</p>
    <form v-else-if="cfg" class="as-form" @submit.prevent="salvar()">
      <p class="as-intro">
        Envie propostas para assinar pelo provedor e receba o PDF assinado de volta. Com todos assinados, a proposta fica aceita.
      </p>
      <label class="as-check"><input v-model="habilitado" type="checkbox" /> <strong>Assinatura eletrônica ligada nesta empresa</strong></label>

      <div class="as-linha">
        <label class="as-campo">
          <span>Provedor</span>
          <select v-model="provedor">
            <option v-for="p in PROVEDORES_ASSINATURA" :key="p" :value="p">{{ p }}</option>
          </select>
        </label>
        <label class="as-campo">
          <span>Ambiente</span>
          <select v-model="producao">
            <option :value="false">Teste (sandbox)</option>
            <option :value="true">Produção</option>
          </select>
        </label>
      </div>
      <p v-if="!mesmoProvedor" class="as-aviso">Ao salvar com outro provedor, as credenciais do anterior são descartadas.</p>

      <label class="as-campo">
        <span>{{ ehD4Sign ? 'tokenAPI' : 'Token de acesso' }} <small v-if="tokenOk" class="as-ok">configurado (deixe em branco para manter)</small></span>
        <input v-model="token" type="password" autocomplete="new-password" :placeholder="tokenOk ? '••••••••' : 'Cole o token'" />
      </label>
      <template v-if="ehD4Sign">
        <label class="as-campo">
          <span>cryptKey <small v-if="chaveOk" class="as-ok">configurada (deixe em branco para manter)</small></span>
          <input v-model="chaveSecreta" type="password" autocomplete="new-password" :placeholder="chaveOk ? '••••••••' : 'Cole a cryptKey'" />
        </label>
        <label class="as-campo">
          <span>Cofre (UUID) <small>opcional: sem ele, usa o primeiro cofre da conta</small></span>
          <input v-model="cofre" type="text" maxlength="100" />
        </label>
      </template>
      <label class="as-campo">
        <span>Segredo do webhook <small v-if="segredoOk" class="as-ok">configurado (deixe em branco para manter)</small></span>
        <input v-model="segredoWebhook" type="password" autocomplete="new-password" :placeholder="segredoOk ? '••••••••' : 'Segredo (HMAC) do webhook'" />
      </label>

      <div class="as-campo">
        <span>Endereço do webhook <small>cadastre no painel do provedor</small></span>
        <div class="as-url">
          <input :value="urlWebhook" type="text" readonly aria-label="Endereço do webhook" @focus="($event.target as HTMLInputElement).select()" />
          <button type="button" class="as-btn" @click="copiarUrl"><i class="mdi mdi-content-copy" aria-hidden="true"></i> Copiar</button>
        </div>
      </div>

      <div class="as-acoes">
        <button type="submit" class="as-btn as-pri" :disabled="salvando">{{ salvando ? 'Salvando…' : 'Salvar' }}</button>
        <button type="button" class="as-btn" :disabled="testando || !tokenOk || !mesmoProvedor" @click="testar">{{ testando ? 'Testando…' : 'Testar conexão' }}</button>
        <button v-if="tokenOk" type="button" class="as-btn as-perigo" :disabled="salvando" @click="salvar(true)">Remover credenciais</button>
      </div>
      <p v-if="resultadoTeste" class="as-teste" :class="{ falha: !resultadoTeste.ok }" role="status">{{ resultadoTeste.texto }}</p>
      <p class="as-nota">Token, chave e segredo ficam cifrados no servidor: não voltam para a tela nem entram no histórico de alterações.</p>
    </form>
    <p v-else class="as-intro">Carregando…</p>
  </section>
</template>

<style scoped>
.as { display: flex; flex-direction: column; gap: 12px; max-width: 640px; margin-top: 28px; padding-top: 20px; border-top: 1px solid var(--border); font-size: 13px; }
.as h3 { margin: 0; font-size: 15px; }
.as-form { display: flex; flex-direction: column; gap: 14px; }
.as-intro { margin: 0; color: var(--text-secondary); line-height: 1.5; }
.as-erro { color: var(--danger); margin: 0; }
.as-aviso { margin: 0; color: var(--text-muted); font-size: 12px; }
.as-check { display: flex; align-items: center; gap: 8px; cursor: pointer; }
.as-check input { width: 16px; height: 16px; accent-color: var(--accent); }
.as-linha { display: flex; gap: 12px; flex-wrap: wrap; }
.as-linha .as-campo { flex: 1 1 200px; }
.as-campo { display: flex; flex-direction: column; gap: 4px; color: var(--text-secondary); }
.as-campo small { color: var(--text-muted); }
.as-campo .as-ok { color: var(--success, #22c55e); }
.as-campo input, .as-campo select { height: 36px; padding: 0 10px; border: 1px solid var(--border); border-radius: 8px; background: var(--bg-surface); color: var(--text-primary); font-size: 13px; outline: none; font-family: inherit; }
.as-campo input:focus, .as-campo select:focus { border-color: var(--accent); }
.as-url { display: flex; gap: 8px; }
.as-url input { flex: 1; min-width: 0; }
.as-acoes { display: flex; gap: 8px; flex-wrap: wrap; }
.as-btn { display: inline-flex; align-items: center; gap: 6px; height: 34px; padding: 0 14px; border: 1px solid var(--border); border-radius: 8px; background: var(--bg-surface); color: var(--text-primary); font-size: 13px; font-weight: 600; cursor: pointer; font-family: inherit; }
.as-btn:disabled { opacity: .5; cursor: not-allowed; }
.as-pri { background: var(--accent); border-color: var(--accent); color: var(--accent-contrast); }
.as-perigo { color: var(--danger); }
.as-teste { margin: 0; padding: 10px 12px; border-radius: 8px; background: var(--bg-elevated); }
.as-teste.falha { color: var(--danger); }
.as-nota { margin: 0; font-size: 12px; color: var(--text-muted); }
</style>
