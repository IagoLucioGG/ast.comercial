<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { apiRequest } from '@/services/api'
import { useToast } from '@/composables/useToast'
import { useAst } from '@/composables/useAst'

interface Config { habilitado: boolean; urlBase: string; modelo: string; maxTokensResposta: number; temChave: boolean; finalChave: string | null }

const PROVEDORES = [
  { nome: 'OpenAI', url: 'https://api.openai.com/v1', modelo: 'gpt-4o-mini' },
  { nome: 'Google Gemini', url: 'https://generativelanguage.googleapis.com/v1beta/openai', modelo: 'gemini-2.0-flash' },
  { nome: 'Groq', url: 'https://api.groq.com/openai/v1', modelo: 'llama-3.3-70b-versatile' },
  { nome: 'OpenRouter', url: 'https://openrouter.ai/api/v1', modelo: 'openai/gpt-4o-mini' },
  { nome: 'Ollama (local)', url: 'http://localhost:11434/v1', modelo: 'llama3.1' },
]

const toast = useToast()
const ast = useAst()
const cfg = ref<Config | null>(null)
const habilitado = ref(false)
const url = ref('')
const modelo = ref('')
const maxTokens = ref(800)
const chave = ref('')
const salvando = ref(false)
const testando = ref(false)
const resultadoTeste = ref('')
const erro = ref('')

function preencher(c: Config) {
  cfg.value = c
  habilitado.value = c.habilitado
  url.value = c.urlBase
  modelo.value = c.modelo
  maxTokens.value = c.maxTokensResposta
  chave.value = ''
}

onMounted(async () => {
  try { preencher(await apiRequest<Config>('GET', '/api/ast/configuracao')) }
  catch (e) { erro.value = e instanceof Error ? e.message : 'Não foi possível carregar a configuração.' }
})

function usarProvedor(p: typeof PROVEDORES[number]) { url.value = p.url; modelo.value = p.modelo }

async function salvar(remover = false) {
  salvando.value = true
  try {
    preencher(await apiRequest<Config>('PUT', '/api/ast/configuracao', {
      habilitado: remover ? false : habilitado.value, urlBase: url.value, modelo: modelo.value,
      maxTokensResposta: maxTokens.value, chaveApi: chave.value || null, removerChave: remover,
    }))
    await ast.carregarStatus(true)
    toast.success(remover ? 'Chave removida.' : 'Configuração do Ast salva.')
  } catch (e) { toast.error(e instanceof Error ? e.message : 'Não foi possível salvar.') }
  finally { salvando.value = false }
}

async function testar() {
  testando.value = true
  resultadoTeste.value = ''
  try {
    const r = await apiRequest<{ resposta: string }>('POST', '/api/ast/configuracao/testar')
    resultadoTeste.value = `Conexão OK. Resposta do modelo: "${r.resposta}"`
  } catch (e) { resultadoTeste.value = e instanceof Error ? e.message : 'Falha no teste.' }
  finally { testando.value = false }
}
</script>

<template>
  <div class="aa">
    <p v-if="erro" class="aa-erro">{{ erro }}</p>
    <template v-else-if="cfg">
      <p class="aa-intro">
        O Ast responde perguntas dos usuários com base nos dados do sistema, sempre dentro do que cada um pode ver.
        Ele só consulta: não altera nada. Funciona com qualquer provedor compatível com a API da OpenAI.
      </p>

      <label class="aa-check"><input v-model="habilitado" type="checkbox" /> <strong>Ast ligado nesta empresa</strong></label>

      <div class="aa-prov">
        <span>Provedor:</span>
        <button v-for="p in PROVEDORES" :key="p.nome" type="button" :class="{ on: url === p.url }" @click="usarProvedor(p)">{{ p.nome }}</button>
      </div>

      <label class="aa-campo"><span>URL da API</span><input v-model="url" type="url" placeholder="https://api.openai.com/v1" /></label>
      <label class="aa-campo"><span>Modelo</span><input v-model="modelo" type="text" placeholder="gpt-4o-mini" /></label>
      <label class="aa-campo">
        <span>Chave da API <small v-if="cfg.temChave">(salva: {{ cfg.finalChave ?? 'definida' }}; deixe em branco para manter)</small></span>
        <input v-model="chave" type="password" autocomplete="new-password" :placeholder="cfg.temChave ? '••••••••' : 'sk-...'" />
      </label>
      <label class="aa-campo aa-curto"><span>Limite de tokens por resposta</span><input v-model.number="maxTokens" type="number" min="100" max="8000" step="100" /></label>

      <div class="aa-acoes">
        <button type="button" class="aa-btn aa-pri" :disabled="salvando" @click="salvar()">{{ salvando ? 'Salvando…' : 'Salvar' }}</button>
        <button type="button" class="aa-btn" :disabled="testando || !cfg.temChave && !url.startsWith('http://localhost')" @click="testar">{{ testando ? 'Testando…' : 'Testar conexão' }}</button>
        <button v-if="cfg.temChave" type="button" class="aa-btn aa-perigo" :disabled="salvando" @click="salvar(true)">Remover chave</button>
      </div>
      <p v-if="resultadoTeste" class="aa-teste">{{ resultadoTeste }}</p>
      <p class="aa-nota">A chave fica só no servidor: não volta para a tela nem entra no histórico de alterações.</p>
    </template>
    <p v-else class="aa-intro">Carregando…</p>
  </div>
</template>

<style scoped>
.aa { display: flex; flex-direction: column; gap: 14px; max-width: 640px; font-size: 13px; }
.aa-intro { color: var(--text-secondary); line-height: 1.5; }
.aa-erro { color: var(--danger); }
.aa-check { display: flex; align-items: center; gap: 8px; cursor: pointer; }
.aa-check input { width: 16px; height: 16px; accent-color: var(--accent); }
.aa-prov { display: flex; flex-wrap: wrap; gap: 6px; align-items: center; color: var(--text-secondary); }
.aa-prov button { padding: 5px 11px; border: 1px solid var(--border); border-radius: 999px; background: var(--bg-surface); color: var(--text-primary); font-size: 12.5px; cursor: pointer; }
.aa-prov button.on { border-color: var(--accent); background: var(--accent-soft); color: var(--accent); font-weight: 600; }
.aa-campo { display: flex; flex-direction: column; gap: 4px; color: var(--text-secondary); }
.aa-campo small { color: var(--text-muted); }
.aa-campo input { height: 36px; padding: 0 10px; border: 1px solid var(--border); border-radius: 8px; background: var(--bg-surface); color: var(--text-primary); font-size: 13px; outline: none; }
.aa-campo input:focus { border-color: var(--accent); }
.aa-curto input { width: 140px; }
.aa-acoes { display: flex; gap: 8px; flex-wrap: wrap; }
.aa-btn { height: 34px; padding: 0 14px; border: 1px solid var(--border); border-radius: 8px; background: var(--bg-surface); color: var(--text-primary); font-size: 13px; font-weight: 600; cursor: pointer; }
.aa-btn:disabled { opacity: .5; cursor: not-allowed; }
.aa-pri { background: var(--accent); border-color: var(--accent); color: var(--accent-contrast); }
.aa-perigo { color: var(--danger); }
.aa-teste { padding: 10px 12px; border-radius: 8px; background: var(--bg-elevated); }
.aa-nota { font-size: 12px; color: var(--text-muted); }
</style>
