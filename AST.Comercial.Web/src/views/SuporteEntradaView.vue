<script setup lang="ts">
import { ref } from 'vue'
import { useRouter } from 'vue-router'
import { useAuthStore } from '@/stores/auth'

// Entrada do suporte da plataforma. Só funciona com a chave do servidor (Suporte:ChavePlataforma) e com uma
// liberação vigente da empresa (ou a política "Permitir"). A sessão é limitada ao prazo da liberação.
const router = useRouter()
const auth = useAuthStore()
const empresaId = ref('')
const chave = ref('')
const nome = ref('')
const email = ref('')
const carregando = ref(false)
const erro = ref('')

async function entrar() {
  erro.value = ''
  const id = Number(empresaId.value)
  if (!Number.isInteger(id) || id <= 0 || !chave.value || nome.value.trim().length < 2) {
    erro.value = 'Informe o código da empresa, a chave da plataforma e o seu nome.'
    return
  }
  carregando.value = true
  try {
    const res = await fetch('/api/suporte/entrar', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ empresaId: id, chave: chave.value, nome: nome.value.trim(), email: email.value.trim() }),
    })
    const corpo = await res.json().catch(() => ({}))
    if (!res.ok) {
      erro.value = typeof corpo?.erro === 'string' ? corpo.erro : 'Não foi possível entrar.'
      return
    }
    // Sem refresh token: a sessão vale até o fim do token; depois é só entrar de novo (se ainda houver liberação).
    localStorage.removeItem('refreshToken')
    auth.login({ usuarioId: corpo.usuarioId, empresaId: corpo.empresaId, nome: corpo.nome, perfil: corpo.perfil, token: corpo.token })
    chave.value = ''
    await router.push('/')
  } catch {
    erro.value = 'Não foi possível falar com o servidor.'
  } finally {
    carregando.value = false
  }
}
</script>

<template>
  <main class="su-entrada">
    <form class="su-cartao" @submit.prevent="entrar">
      <h1>Acesso do suporte</h1>
      <p class="su-texto">Entrada para o suporte da plataforma. A empresa precisa ter liberado o acesso.</p>
      <label for="su-empresa">Código da empresa</label>
      <input id="su-empresa" v-model="empresaId" type="number" min="1" inputmode="numeric" autocomplete="off" />
      <label for="su-chave">Chave da plataforma</label>
      <input id="su-chave" v-model="chave" type="password" autocomplete="off" />
      <label for="su-nome">Seu nome</label>
      <input id="su-nome" v-model="nome" type="text" maxlength="100" autocomplete="off" />
      <label for="su-email">Seu e-mail <small>(opcional)</small></label>
      <input id="su-email" v-model="email" type="email" maxlength="100" autocomplete="off" />
      <p v-if="erro" class="su-erro" role="alert">{{ erro }}</p>
      <button type="submit" :disabled="carregando">{{ carregando ? 'Entrando...' : 'Entrar' }}</button>
    </form>
  </main>
</template>

<style scoped>
.su-entrada { min-height: 100vh; display: flex; align-items: center; justify-content: center; background: var(--bg-primary); padding: 16px; }
.su-cartao { width: 100%; max-width: 380px; display: flex; flex-direction: column; gap: 8px; padding: 24px; border-radius: 12px; background: var(--bg-surface); border: 1px solid var(--border); }
.su-cartao h1 { margin: 0; font-size: 18px; color: var(--text-primary); }
.su-texto { margin: 0 0 8px; font-size: 13px; color: var(--text-muted); }
.su-cartao label { font-size: 12px; font-weight: 600; color: var(--text-secondary); }
.su-cartao input { padding: 8px 10px; border: 1px solid var(--border); border-radius: 8px; background: var(--bg-secondary); color: var(--text-primary); font: inherit; }
.su-cartao input:focus-visible { outline: 2px solid var(--accent); outline-offset: 1px; }
.su-erro { margin: 0; font-size: 13px; color: var(--danger); }
.su-cartao button { margin-top: 8px; padding: 10px; border: 0; border-radius: 8px; background: var(--accent); color: var(--accent-contrast); font-weight: 600; cursor: pointer; }
.su-cartao button:disabled { opacity: .6; cursor: not-allowed; }
</style>
