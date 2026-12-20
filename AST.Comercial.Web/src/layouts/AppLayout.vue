<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { RouterView, useRoute } from 'vue-router'
import AppSidebar from '@/components/AppSidebar.vue'
import AppHeader from '@/components/AppHeader.vue'
import AstPainel from '@/components/ast/AstPainel.vue'
import { apiRequest } from '@/services/api'
import { usePermissoes } from '@/composables/usePermissoes'

const permissoes = usePermissoes()
const moduloAstAtivo = computed(() => permissoes.moduloAtivo('ast'))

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

// Aviso de vencimento da senha (política da empresa). Fechado, volta só no próximo login.
const CHAVE_AVISO = 'ast.aviso-senha.fechado'
const diasSenha = ref<number | null>(null)
const avisoFechado = ref(sessionStorage.getItem(CHAVE_AVISO) === '1')
onMounted(async () => {
  try {
    const s = await apiRequest<{ senhaExpiraEmDias: number | null }>('GET', '/api/autenticacao/sessao')
    diasSenha.value = s?.senhaExpiraEmDias ?? null
  } catch { /* sem aviso */ }
})
function fecharAviso() {
  avisoFechado.value = true
  sessionStorage.setItem(CHAVE_AVISO, '1')
}
</script>

<template>
  <div class="ly">
    <AppHeader @toggle-sidebar="alternar" />
    <div class="ly-corpo">
      <AppSidebar :collapsed="recolhida" :mobile-aberta="gavetaAberta" @toggle="alternar" @navegou="gavetaAberta = false" />
      <div v-if="gavetaAberta" class="ly-veu" aria-hidden="true" @click="gavetaAberta = false"></div>
      <main class="ly-conteudo">
        <div v-if="permissoes.suporte.value" class="ly-aviso-suporte" role="status">
          <i class="mdi mdi-lifebuoy" aria-hidden="true"></i>
          <span>Acesso do suporte em modo {{ permissoes.suporte.value.modo === 'SomenteLeitura' ? 'somente leitura' : 'leitura e escrita' }}. Tudo o que você faz fica registrado.</span>
        </div>
        <div v-if="diasSenha !== null && !avisoFechado" class="ly-aviso-senha">
          <i class="mdi mdi-lock-clock" aria-hidden="true"></i>
          <span>Sua senha vence em {{ diasSenha }} {{ diasSenha === 1 ? 'dia' : 'dias' }}.</span>
          <router-link :to="{ name: 'minha-conta' }">Trocar senha</router-link>
          <button type="button" aria-label="Fechar aviso" @click="fecharAviso"><i class="mdi mdi-close" aria-hidden="true"></i></button>
        </div>
        <RouterView />
      </main>
    </div>
    <AstPainel v-if="moduloAstAtivo" />
  </div>
</template>

<style scoped>
.ly { min-height: 100vh; min-height: 100dvh; background: var(--bg-primary); }
.ly-corpo { display: flex; align-items: flex-start; }
.ly-conteudo { flex: 1; min-width: 0; padding: 16px 20px 28px; }
.ly-aviso-senha { display: flex; align-items: center; gap: 10px; margin-bottom: 12px; padding: 8px 12px; border-radius: 8px; font-size: 13px;
  background: rgba(245, 158, 11, .1); border: 1px solid rgba(245, 158, 11, .35); color: var(--text-secondary); }
.ly-aviso-suporte { display: flex; align-items: center; gap: 10px; margin-bottom: 12px; padding: 8px 12px; border-radius: 8px; font-size: 13px;
  background: var(--info-soft); border: 1px solid var(--info); color: var(--text-secondary); }
.ly-aviso-suporte .mdi { color: var(--info); font-size: 16px; }
.ly-aviso-senha .mdi-lock-clock { color: #f59e0b; font-size: 16px; }
.ly-aviso-senha a { color: var(--accent); font-weight: 600; }
.ly-aviso-senha button { margin-left: auto; background: none; border: 0; color: var(--text-muted); cursor: pointer; font-size: 16px; }
.ly-veu { position: fixed; inset: var(--header-h) 0 0 0; z-index: 55; background: rgba(15, 23, 42, .35); }
@media (max-width: 900px) {
  .ly-conteudo { padding: 12px 12px 24px; }
}
</style>
