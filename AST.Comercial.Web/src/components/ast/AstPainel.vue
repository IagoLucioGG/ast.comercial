<script setup lang="ts">
import { nextTick, ref, watch } from 'vue'
import { useRouter } from 'vue-router'
import UiSlideOver from '@/components/ui/UiSlideOver.vue'
import { SUGESTOES_AST, rotaReferencia, useAst, type ReferenciaAst } from '@/composables/useAst'
import { usePermissoes } from '@/composables/usePermissoes'

const router = useRouter()
const ast = useAst()
const { administrador } = usePermissoes()
const texto = ref('')
const lista = ref<HTMLElement | null>(null)

watch(() => ast.painelAberto.value, (aberto) => { if (aberto) ast.carregarStatus() }, { immediate: true })
watch(() => [ast.conversa.value.length, ast.pensando.value], async () => {
  await nextTick()
  lista.value?.scrollTo({ top: lista.value.scrollHeight, behavior: 'smooth' })
})

function enviar(t = texto.value) {
  if (!t.trim()) return
  // Sem o Ast ligado, só o aviso aparece: não envia nem cria bolha de erro.
  if (ast.status.value && !ast.disponivel.value) return
  ast.perguntar(t)
  texto.value = ''
}

function abrir(r: ReferenciaAst) {
  ast.painelAberto.value = false
  router.push(rotaReferencia(r))
}

function configurar() {
  ast.painelAberto.value = false
  router.push({ name: 'admin-painel', params: { painel: 'ast' } })
}

/** Formatação mínima e segura: escapa HTML e aplica **negrito** e listas com "- ". */
function formatar(t: string): string {
  const esc = t.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;')
  const linhas = esc.split(/\r?\n/)
  let html = ''
  let emLista = false
  for (const l of linhas) {
    const item = l.match(/^\s*(?:[-*•]|\d+[.)])\s+(.*)$/)
    if (item) {
      if (!emLista) { html += '<ul>'; emLista = true }
      html += `<li>${item[1]}</li>`
      continue
    }
    if (emLista) { html += '</ul>'; emLista = false }
    html += l.trim() ? `<p>${l}</p>` : ''
  }
  if (emLista) html += '</ul>'
  return html.replace(/\*\*(.+?)\*\*/g, '<strong>$1</strong>')
}
</script>

<template>
  <UiSlideOver v-model="ast.painelAberto.value" largura="440px" titulo="Ast">
    <template #cabecalho>
      <div class="ap-cab">
        <span class="ap-logo"><i class="mdi mdi-creation" aria-hidden="true"></i></span>
        <div>
          <h3>Ast</h3>
          <p>Copiloto do AST Comercial · responde com os dados que você pode ver</p>
        </div>
      </div>
    </template>

    <div class="ap">
      <div v-if="ast.status.value && !ast.disponivel.value" class="ap-aviso">
        <i class="mdi mdi-robot-off-outline" aria-hidden="true"></i>
        <div>
          <strong>O Ast ainda não está ligado nesta empresa.</strong>
          <p v-if="administrador">Configure o provedor, o modelo e a chave da API para começar.</p>
          <p v-else>Peça a um administrador para configurar em Administração → Ast (IA).</p>
          <button v-if="administrador" type="button" class="ap-btn" @click="configurar">Configurar o Ast</button>
        </div>
      </div>

      <div ref="lista" class="ap-lista" aria-live="polite">
        <div v-if="!ast.conversa.value.length" class="ap-vazio">
          <p>Pergunte sobre seus negócios, propostas e atividades. Exemplos:</p>
          <button v-for="s in SUGESTOES_AST" :key="s" type="button" class="ap-sug" @click="enviar(s)">{{ s }}</button>
        </div>

        <div v-for="(m, i) in ast.conversa.value" :key="i" class="ap-msg" :class="[m.papel, { erro: m.erro }]">
          <div v-if="m.papel === 'user'" class="ap-bolha">{{ m.texto }}</div>
          <div v-else class="ap-bolha">
            <div class="ap-txt" v-html="formatar(m.texto)"></div>
            <div v-if="m.referencias?.length" class="ap-refs">
              <button v-for="r in m.referencias.slice(0, 8)" :key="r.tipo + r.id" type="button" class="ap-ref" @click="abrir(r)">
                <i class="mdi" :class="r.tipo === 'proposta' ? 'mdi-file-document-outline' : 'mdi-handshake-outline'" aria-hidden="true"></i>
                {{ r.titulo }}
              </button>
            </div>
          </div>
        </div>
        <div v-if="ast.pensando.value" class="ap-msg assistant">
          <div class="ap-bolha ap-pensando"><i class="mdi mdi-loading mdi-spin" aria-hidden="true"></i> Consultando o sistema…</div>
        </div>
      </div>
    </div>

    <template #rodape>
      <form class="ap-form" @submit.prevent="enviar()">
        <input v-model="texto" type="text" maxlength="2000" placeholder="Pergunte ao Ast…" aria-label="Pergunta para o Ast" :disabled="ast.pensando.value" />
        <button type="submit" class="ap-enviar" :disabled="ast.pensando.value || !texto.trim()" aria-label="Enviar"><i class="mdi mdi-send" aria-hidden="true"></i></button>
        <button v-if="ast.conversa.value.length" type="button" class="ap-limpar" title="Nova conversa" aria-label="Nova conversa" @click="ast.limparConversa()"><i class="mdi mdi-broom" aria-hidden="true"></i></button>
      </form>
    </template>
  </UiSlideOver>
</template>

<style scoped>
.ap-cab { display: flex; align-items: center; gap: 10px; }
.ap-cab h3 { font-size: 15px; font-weight: 700; }
.ap-cab p { font-size: 11.5px; color: var(--text-muted); }
.ap-logo { width: 32px; height: 32px; border-radius: 9px; background: var(--accent); color: var(--accent-contrast); display: inline-flex; align-items: center; justify-content: center; font-size: 18px; }
.ap { display: flex; flex-direction: column; gap: 12px; min-height: 100%; }
.ap-aviso { display: flex; gap: 10px; padding: 12px; border-radius: var(--raio); background: var(--warn-soft); color: var(--text-primary); font-size: 13px; }
.ap-aviso > i { font-size: 22px; color: var(--warn); }
.ap-aviso p { color: var(--text-secondary); margin: 2px 0 8px; }
.ap-lista { display: flex; flex-direction: column; gap: 10px; }
.ap-vazio { display: flex; flex-direction: column; gap: 8px; font-size: 13px; color: var(--text-secondary); }
.ap-sug { text-align: left; padding: 9px 12px; border: 1px solid var(--border); border-radius: var(--raio); background: var(--bg-surface); color: var(--text-primary); font-size: 13px; cursor: pointer; }
.ap-sug:hover { border-color: var(--accent); color: var(--accent); }
.ap-msg { display: flex; }
.ap-msg.user { justify-content: flex-end; }
.ap-bolha { max-width: 92%; padding: 9px 12px; border-radius: 12px; font-size: 13px; line-height: 1.5; }
.ap-msg.user .ap-bolha { background: var(--accent); color: var(--accent-contrast); border-bottom-right-radius: 4px; white-space: pre-wrap; }
.ap-msg.assistant .ap-bolha { background: var(--bg-elevated); color: var(--text-primary); border-bottom-left-radius: 4px; }
.ap-msg.erro .ap-bolha { background: var(--danger-soft); color: var(--danger); }
.ap-txt :deep(p) { margin: 0 0 6px; }
.ap-txt :deep(p:last-child) { margin-bottom: 0; }
.ap-txt :deep(ul) { margin: 4px 0 6px 18px; }
.ap-txt :deep(li) { margin: 2px 0; }
.ap-refs { display: flex; flex-wrap: wrap; gap: 6px; margin-top: 8px; }
.ap-ref { display: inline-flex; align-items: center; gap: 4px; max-width: 100%; padding: 3px 9px; border: 1px solid var(--border); border-radius: 999px; background: var(--bg-surface); color: var(--accent); font-size: 11.5px; font-weight: 600; cursor: pointer; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.ap-ref:hover { border-color: var(--accent); }
.ap-pensando { color: var(--text-muted); }
.ap-form { display: flex; gap: 6px; width: 100%; }
.ap-form input { flex: 1; min-width: 0; padding: 9px 12px; border: 1px solid var(--border); border-radius: var(--raio); background: var(--bg-surface); color: var(--text-primary); font-size: 13px; outline: none; }
.ap-form input:focus { border-color: var(--accent); }
.ap-enviar, .ap-limpar { width: 38px; flex-shrink: 0; border: 0; border-radius: var(--raio); cursor: pointer; font-size: 17px; display: inline-flex; align-items: center; justify-content: center; }
.ap-enviar { background: var(--accent); color: var(--accent-contrast); }
.ap-enviar:disabled { opacity: .5; cursor: not-allowed; }
.ap-limpar { background: var(--bg-elevated); color: var(--text-secondary); }
.ap-btn { padding: 6px 12px; border: 0; border-radius: var(--raio-sm); background: var(--accent); color: var(--accent-contrast); font-size: 12px; font-weight: 600; cursor: pointer; }
</style>
