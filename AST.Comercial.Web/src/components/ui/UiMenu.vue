<script setup lang="ts">
import { nextTick, onBeforeUnmount, ref } from 'vue'

/**
 * Botão que abre um menu de ações (role=menu). Os itens vêm no slot como <button role="menuitem">;
 * o slot recebe `escolher(fn)`, que fecha o menu e executa a ação. Setas, Home/End, Esc e Tab funcionam.
 */
withDefaults(defineProps<{ rotulo?: string; icone?: string; rotuloAcessivel?: string }>(), { rotulo: 'Mais', icone: 'mdi-dots-horizontal' })

const aberto = ref(false)
const raiz = ref<HTMLElement | null>(null)
const botao = ref<HTMLButtonElement | null>(null)
const menu = ref<HTMLElement | null>(null)

const itens = () => [...(menu.value?.querySelectorAll<HTMLButtonElement>('[role="menuitem"]:not(:disabled)') ?? [])]

async function abrir() {
  aberto.value = true
  document.addEventListener('mousedown', fora)
  await nextTick()
  itens()[0]?.focus()
}
function fechar(devolverFoco = true) {
  aberto.value = false
  document.removeEventListener('mousedown', fora)
  if (devolverFoco) botao.value?.focus()
}
function fora(e: MouseEvent) {
  if (!raiz.value?.contains(e.target as Node)) fechar(false)
}
function teclado(e: KeyboardEvent) {
  if (e.key === 'Escape') { e.preventDefault(); e.stopPropagation(); fechar(); return }
  if (e.key === 'Tab') { fechar(false); return }
  const lista = itens()
  if (!lista.length) return
  const i = lista.indexOf(document.activeElement as HTMLButtonElement)
  const prox = e.key === 'ArrowDown' ? (i + 1) % lista.length
    : e.key === 'ArrowUp' ? (i - 1 + lista.length) % lista.length
      : e.key === 'Home' ? 0 : e.key === 'End' ? lista.length - 1 : -1
  if (prox < 0) return
  e.preventDefault()
  lista[prox]?.focus()
}
function escolher(fn: () => unknown) { fechar(false); fn() }

onBeforeUnmount(() => document.removeEventListener('mousedown', fora))
</script>

<template>
  <div ref="raiz" class="ui-menu">
    <button
      ref="botao" type="button" class="ui-menu-botao" aria-haspopup="menu" :aria-expanded="aberto" :aria-label="rotuloAcessivel"
      @click="aberto ? fechar() : abrir()"
    ><i class="mdi" :class="icone" aria-hidden="true"></i> {{ rotulo }}</button>
    <div v-if="aberto" ref="menu" class="ui-menu-lista" role="menu" :aria-label="rotuloAcessivel ?? rotulo" @keydown="teclado">
      <slot :escolher="escolher" />
    </div>
  </div>
</template>

<style scoped>
.ui-menu { position: relative; display: inline-flex; }
.ui-menu-botao {
  display: inline-flex; align-items: center; gap: 6px; padding: 7px 14px; border-radius: 6px; border: 1px solid var(--border);
  background: var(--bg-elevated); color: var(--text-primary); font-size: 13px; cursor: pointer; font-family: inherit;
}
.ui-menu-botao:hover, .ui-menu-botao[aria-expanded='true'] { border-color: var(--accent); }
.ui-menu-botao:focus-visible { outline: 2px solid var(--accent); outline-offset: 2px; }
.ui-menu-lista {
  position: absolute; top: calc(100% + 4px); right: 0; z-index: 50; min-width: 220px; padding: 6px;
  background: var(--bg-surface); border: 1px solid var(--border); border-radius: 8px; box-shadow: 0 8px 24px rgba(0, 0, 0, .25);
  display: flex; flex-direction: column;
}
.ui-menu-lista :slotted([role='menuitem']) {
  display: flex; align-items: center; gap: 8px; width: 100%; padding: 8px 10px; border: 0; border-radius: 6px; background: none;
  color: var(--text-primary); font-size: 13px; text-align: left; cursor: pointer; font-family: inherit;
}
.ui-menu-lista :slotted([role='menuitem']:hover:not(:disabled)), .ui-menu-lista :slotted([role='menuitem']:focus-visible) { background: var(--bg-elevated); outline: none; }
.ui-menu-lista :slotted([role='menuitem']:disabled) { opacity: .5; cursor: not-allowed; }
.ui-menu-lista :slotted(hr) { border: 0; border-top: 1px solid var(--border); margin: 4px 0; width: 100%; }
.ui-menu-lista :slotted(.ui-menu-nota) { margin: 2px 10px 6px; font-size: 11px; color: var(--text-muted); }
</style>
