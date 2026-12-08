<script setup lang="ts">
import { onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { RouterView, useRoute } from 'vue-router'
import AppSidebar from '@/components/AppSidebar.vue'
import AppHeader from '@/components/AppHeader.vue'
import AstPainel from '@/components/ast/AstPainel.vue'

// Uma barra superior fixa, uma sidebar única e um único scroll: o da página.
const route = useRoute()
const recolhida = ref(localStorage.getItem('ast.sidebar.recolhida') === '1')
const gavetaAberta = ref(false)
const celular = ref(false)

function medir() { celular.value = window.matchMedia('(max-width: 900px)').matches }
onMounted(() => { medir(); window.addEventListener('resize', medir) })
onBeforeUnmount(() => window.removeEventListener('resize', medir))

function alternar() {
  if (celular.value) { gavetaAberta.value = !gavetaAberta.value; return }
  recolhida.value = !recolhida.value
  localStorage.setItem('ast.sidebar.recolhida', recolhida.value ? '1' : '0')
}

watch(() => route.fullPath, () => { gavetaAberta.value = false })
</script>

<template>
  <div class="ly">
    <AppHeader @toggle-sidebar="alternar" />
    <div class="ly-corpo">
      <AppSidebar :collapsed="recolhida" :mobile-aberta="gavetaAberta" @toggle="alternar" @navegou="gavetaAberta = false" />
      <div v-if="gavetaAberta" class="ly-veu" aria-hidden="true" @click="gavetaAberta = false"></div>
      <main class="ly-conteudo">
        <RouterView />
      </main>
    </div>
    <AstPainel />
  </div>
</template>

<style scoped>
.ly { min-height: 100vh; min-height: 100dvh; background: var(--bg-primary); }
.ly-corpo { display: flex; align-items: flex-start; }
.ly-conteudo { flex: 1; min-width: 0; padding: 16px 20px 28px; }
.ly-veu { position: fixed; inset: var(--header-h) 0 0 0; z-index: 55; background: rgba(15, 23, 42, .35); }
@media (max-width: 900px) {
  .ly-conteudo { padding: 12px 12px 24px; }
}
</style>
