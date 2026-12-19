<script setup lang="ts">
import { computed, ref } from 'vue'

/**
 * Lista de e-mails em etiquetas: Enter, vírgula, ponto e vírgula, espaço, colar ou sair do campo transformam o texto em
 * etiqueta; cada endereço é validado na hora. Sugere os contatos informados (nome e e-mail).
 */
const props = defineProps<{ rotulo: string; sugestoes?: { nome: string; email: string }[]; placeholder?: string; maximo?: number }>()
const emails = defineModel<string[]>({ required: true })

const texto = ref('')
const focado = ref(false)
const entrada = ref<HTMLInputElement | null>(null)
const ID = `ce-${Math.random().toString(36).slice(2, 8)}`

const valido = (e: string) => /^[^\s@<>(),;:"']+@[^\s@<>(),;:"']+\.[^\s@<>(),;:"']+$/.test(e)

function adicionar(bruto: string) {
  const novos = bruto.split(/[,;\s]+/).map((x) => x.trim().toLowerCase()).filter(Boolean)
  const lista = [...emails.value]
  for (const n of novos) if (!lista.includes(n)) lista.push(n)
  emails.value = props.maximo ? lista.slice(0, props.maximo) : lista
  texto.value = ''
}
function remover(i: number) {
  emails.value = emails.value.filter((_, j) => j !== i)
  entrada.value?.focus()
}
function teclado(e: KeyboardEvent) {
  if (['Enter', ',', ';', ' ', 'Tab'].includes(e.key) && texto.value.trim()) {
    if (e.key !== 'Tab') e.preventDefault()
    adicionar(texto.value)
  } else if (e.key === 'Backspace' && !texto.value && emails.value.length) {
    emails.value = emails.value.slice(0, -1)
  }
}
function colar(e: ClipboardEvent) {
  const t = e.clipboardData?.getData('text') ?? ''
  if (/[,;\s]/.test(t.trim())) { e.preventDefault(); adicionar(texto.value + t) }
}
function sair() {
  // Atraso curto: o clique numa sugestão acontece depois do blur.
  setTimeout(() => { focado.value = false; if (texto.value.trim()) adicionar(texto.value) }, 150)
}

const opcoes = computed(() => {
  const termo = texto.value.trim().toLowerCase()
  return (props.sugestoes ?? [])
    .filter((s) => s.email && !emails.value.includes(s.email.toLowerCase()))
    .filter((s) => !termo || s.email.toLowerCase().includes(termo) || s.nome.toLowerCase().includes(termo))
    .slice(0, 6)
})
const invalidos = computed(() => emails.value.filter((e) => !valido(e)))
defineExpose({ invalidos, confirmarTexto: () => { if (texto.value.trim()) adicionar(texto.value) } })
</script>

<template>
  <div class="ce">
    <label :for="ID" class="ce-rotulo">{{ rotulo }}</label>
    <div class="ce-caixa" :class="{ foco: focado }" @click="entrada?.focus()">
      <ul class="ce-lista" :aria-label="`E-mails em ${rotulo.replace(/\s*\*$/, '')}`">
        <li v-for="(e, i) in emails" :key="e" class="ce-etiqueta" :class="{ invalido: !valido(e) }" :title="valido(e) ? e : 'E-mail inválido'">
          <span>{{ e }}</span>
          <button type="button" :aria-label="`Remover ${e}`" @click.stop="remover(i)"><i class="mdi mdi-close" aria-hidden="true"></i></button>
        </li>
      </ul>
      <input
        :id="ID" ref="entrada" v-model="texto" type="text" autocomplete="off" :placeholder="emails.length ? '' : placeholder"
        @keydown="teclado" @paste="colar" @focus="focado = true" @blur="sair"
      />
    </div>
    <ul v-if="focado && opcoes.length" class="ce-sugestoes" role="listbox" :aria-label="`Sugestões para ${rotulo}`">
      <li v-for="s in opcoes" :key="s.email" role="option" aria-selected="false" @mousedown.prevent="adicionar(s.email)">
        <strong>{{ s.nome }}</strong> <span>{{ s.email }}</span>
      </li>
    </ul>
    <p v-if="invalidos.length" class="ce-erro" role="alert">E-mail inválido: {{ invalidos.join(', ') }}</p>
  </div>
</template>

<style scoped>
.ce { position: relative; display: flex; flex-direction: column; gap: 5px; }
.ce-rotulo { font-size: 12px; color: var(--text-secondary); }
.ce-caixa { display: flex; flex-wrap: wrap; gap: 4px; align-items: center; min-height: 36px; padding: 4px 6px; background: var(--bg-primary); border: 1px solid var(--border); border-radius: 6px; cursor: text; }
.ce-caixa.foco { border-color: var(--accent); }
.ce-lista { display: contents; list-style: none; margin: 0; padding: 0; }
.ce-etiqueta { display: inline-flex; align-items: center; gap: 4px; padding: 2px 4px 2px 8px; border-radius: 999px; background: var(--bg-elevated); border: 1px solid var(--border); font-size: 12px; color: var(--text-primary); max-width: 100%; }
.ce-etiqueta span { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.ce-etiqueta.invalido { border-color: var(--danger); color: var(--danger); }
.ce-etiqueta button { background: none; border: 0; padding: 0 2px; color: inherit; cursor: pointer; font-size: 13px; line-height: 1; }
.ce-caixa input { flex: 1 1 140px; min-width: 120px; border: 0; background: transparent; color: var(--text-primary); font-size: 13px; font-family: inherit; outline: none; padding: 4px; }
.ce-sugestoes { position: absolute; top: 100%; left: 0; right: 0; z-index: 20; margin: 2px 0 0; padding: 4px; list-style: none; background: var(--bg-surface); border: 1px solid var(--border); border-radius: 6px; box-shadow: 0 8px 20px rgba(0, 0, 0, .25); }
.ce-sugestoes li { padding: 6px 8px; border-radius: 4px; cursor: pointer; font-size: 13px; }
.ce-sugestoes li:hover { background: var(--bg-elevated); }
.ce-sugestoes span { color: var(--text-muted); }
.ce-erro { margin: 0; font-size: 12px; color: var(--danger); }
</style>
