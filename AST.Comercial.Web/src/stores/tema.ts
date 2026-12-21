import { ref, watch } from 'vue'
import { defineStore } from 'pinia'

/** Tema claro é o padrão (paleta do protótipo validado); o escuro é opcional. */
export const useTemaStore = defineStore('tema', () => {
  const dark = ref(localStorage.getItem('tema') === 'dark')

  watch(dark, (v) => {
    document.documentElement.setAttribute('data-theme', v ? 'dark' : 'light')
    localStorage.setItem('tema', v ? 'dark' : 'light')
  }, { immediate: true })

  function alternar() {
    dark.value = !dark.value
  }

  return { dark, alternar }
})
