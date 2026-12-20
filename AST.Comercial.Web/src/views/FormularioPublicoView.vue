<script setup lang="ts">
// Formulário externo (página pública, sem login). Usa os mesmos campos das telas internas (CampoDoFormulario),
// mas chama a API com fetch simples, sem o cabeçalho Authorization. O servidor valida tudo de novo.
import { computed, onMounted, ref, watch } from 'vue'
import { useRoute } from 'vue-router'
import { useMarcaPublica } from '@/composables/useMarca'
import CampoDoFormulario from '@/components/shared/CampoDoFormulario.vue'
import type { CampoDoFormularioDados } from '@/components/shared/CampoDoFormulario.vue'
import type { CampoDef } from '@/composables/useValoresCampo'
import { confereMascara, exemploMascara } from '@/composables/mascaraCampo'
import { montarValores, respostaVazia, urlRedirecionamentoSegura } from '@/components/admin/formulariosExternos/formularioExterno'

interface CampoPublico {
  chave: string
  rotulo: string
  obrigatorio: boolean
  tipo: string
  mascara?: string | null
  tamanhoMaximo?: number | null
  descricao?: string | null
  exibirComoInterruptor?: boolean
  opcoes: { id: number; rotulo: string }[]
}
interface FormularioPublico {
  titulo: string
  introducao?: string | null
  empresaNome?: string | null
  empresaLogoUrl?: string | null
  campos: CampoPublico[]
}
type Estado = 'carregando' | 'ok' | 'naoEncontrado' | 'erro' | 'enviado'

const route = useRoute()
const token = computed(() => String(route.params.token ?? ''))
// Marca da empresa (cores, logo, favicon), pelo token do próprio formulário.
const marcaPublica = useMarcaPublica('formulario', token)
const estado = ref<Estado>('carregando')
const dados = ref<FormularioPublico | null>(null)
const respostas = ref<Record<string, unknown>>({})
const website = ref('') // honeypot: pessoas não veem este campo
const enviando = ref(false)
const erros = ref<string[]>([])
const mensagemFinal = ref('')
const mensagemErro = ref('')

// Chamadas diretas (fetch) SEM o cabeçalho Authorization: página pública e anônima.
const url = (sufixo = '') => `/api/publico/formularios/${encodeURIComponent(token.value)}${sufixo}`

async function carregar() {
  estado.value = 'carregando'
  try {
    const res = await fetch(url(), { headers: { Accept: 'application/json' } })
    if (res.status === 404) { estado.value = 'naoEncontrado'; return }
    if (!res.ok) throw new Error(`Não foi possível carregar o formulário (${res.status}).`)
    dados.value = (await res.json()) as FormularioPublico
    document.title = dados.value.titulo
    respostas.value = {}
    estado.value = 'ok'
  } catch (e) {
    mensagemErro.value = e instanceof Error ? e.message : 'Não foi possível carregar o formulário.'
    estado.value = 'erro'
  }
}

/** Logo só por http/https (nada de javascript:, data: etc.). */
const logo = computed(() => {
  if (marcaPublica.logoUrl.value) return marcaPublica.logoUrl.value // logo enviada como arquivo (endereço do próprio sistema)
  const u = dados.value?.empresaLogoUrl
  if (!u) return null
  try { return ['http:', 'https:'].includes(new URL(u).protocol) ? u : null } catch { return null }
})

// Adapta o campo do servidor ao componente das telas internas.
function paraCampo(c: CampoPublico, i: number): { campo: CampoDoFormularioDados; def: CampoDef } {
  return {
    campo: { Id: i, NomeCampoFixo: c.chave, CampoId: null, Rotulo: c.rotulo, Placeholder: null, Dica: null, Obrigatorio: c.obrigatorio, SomenteLeitura: false },
    def: {
      Id: i, Nome: c.rotulo, Chave: c.chave, Nativo: false, Obrigatorio: c.obrigatorio,
      // Com máscara, o componente formata como texto.
      Tipo: c.mascara ? 'Texto' : c.tipo,
      TamanhoMaximo: c.tamanhoMaximo ?? null, Descricao: c.descricao ?? null, Mascara: c.mascara ?? null,
      ExibirComoInterruptor: c.exibirComoInterruptor ?? false,
      Opcoes: c.opcoes.map((o, ordem) => ({ Id: o.id, Rotulo: o.rotulo, Ordem: ordem })),
    },
  }
}
const campos = computed(() => (dados.value?.campos ?? []).map((c, i) => ({ chave: c.chave, ...paraCampo(c, i) })))

function validar(): string[] {
  const falhas: string[] = []
  for (const c of dados.value?.campos ?? []) {
    const v = respostas.value[c.chave]
    if (respostaVazia(v) || (c.tipo === 'Booleano' && c.obrigatorio && v !== true)) {
      if (c.obrigatorio) falhas.push(`Preencha o campo "${c.rotulo}".`)
      continue
    }
    if (c.mascara && typeof v === 'string' && !confereMascara(c.mascara, v.trim()))
      falhas.push(`O campo "${c.rotulo}" deve seguir o formato ${exemploMascara(c.mascara)}.`)
  }
  return falhas
}

async function mensagemDe(res: Response, padrao: string): Promise<string[]> {
  try {
    const j = (await res.json()) as { erro?: string; erros?: { mensagem: string }[] }
    if (j.erros?.length) return j.erros.map((e) => e.mensagem)
    return [j.erro ?? padrao]
  } catch { return [padrao] }
}

async function enviar() {
  if (enviando.value) return
  erros.value = validar()
  if (erros.value.length) return
  enviando.value = true
  try {
    const res = await fetch(url('/enviar'), {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', Accept: 'application/json' },
      body: JSON.stringify({ valores: montarValores(respostas.value), website: website.value }),
    })
    if (res.status === 404) { estado.value = 'naoEncontrado'; return }
    if (res.status === 429) { erros.value = ['Muitos envios em pouco tempo. Aguarde alguns minutos e tente de novo.']; return }
    if (!res.ok) { erros.value = await mensagemDe(res, `Não foi possível enviar (${res.status}).`); return }
    const r = (await res.json()) as { mensagem?: string | null; urlRedirecionamento?: string | null }
    const destino = urlRedirecionamentoSegura(r.urlRedirecionamento)
    mensagemFinal.value = r.mensagem || 'Recebemos suas informações. Obrigado!'
    estado.value = 'enviado'
    if (destino) {
      // Dentro de um iframe, leva a janela inteira; se o navegador não deixar, vai só o quadro.
      try { (window.top ?? window).location.href = destino } catch { window.location.href = destino }
    }
  } catch {
    erros.value = ['Sem conexão com o servidor. Tente novamente.']
  } finally {
    enviando.value = false
  }
}

onMounted(carregar)
watch(token, carregar)
</script>

<template>
  <div class="publica" :style="marcaPublica.estilo.value">
    <main class="pagina">
      <p v-if="estado === 'carregando'" class="estado" role="status">Carregando...</p>

      <div v-else-if="estado === 'naoEncontrado'" class="estado cartao" role="alert">
        <h1>Formulário não encontrado</h1>
        <p>O link pode estar incorreto ou o formulário foi desativado.</p>
      </div>

      <div v-else-if="estado === 'erro'" class="estado cartao" role="alert">
        <h1>Não foi possível carregar</h1>
        <p>{{ mensagemErro }}</p>
        <button type="button" class="btn" @click="carregar">Tentar novamente</button>
      </div>

      <div v-else-if="estado === 'enviado'" class="cartao final" role="status">
        <i class="mdi mdi-check-circle-outline" aria-hidden="true"></i>
        <h1>Enviado</h1>
        <p class="mensagem">{{ mensagemFinal }}</p>
      </div>

      <template v-else-if="dados">
        <header class="topo">
          <div v-if="logo || dados.empresaNome" class="marca">
            <img v-if="logo" class="logo" :src="logo" :alt="dados.empresaNome ? `Logo ${dados.empresaNome}` : 'Logo'" referrerpolicy="no-referrer" />
            <p v-if="dados.empresaNome" class="empresa">{{ dados.empresaNome }}</p>
          </div>
          <h1>{{ dados.titulo }}</h1>
          <p v-if="dados.introducao" class="intro">{{ dados.introducao }}</p>
        </header>

        <form class="cartao form" novalidate @submit.prevent="enviar">
          <div v-for="c in campos" :key="c.chave" class="linha">
            <CampoDoFormulario :campo="c.campo" :def="c.def" :model-value="respostas[c.chave]" @update:model-value="respostas[c.chave] = $event" />
          </div>

          <!-- Armadilha para robôs: fora da tela, fora da ordem de tabulação, sem rótulo para pessoas. -->
          <div class="armadilha" aria-hidden="true">
            <label>Não preencha este campo<input v-model="website" type="text" name="website" tabindex="-1" autocomplete="off" /></label>
          </div>

          <ul v-if="erros.length" class="erros" role="alert">
            <li v-for="(e, i) in erros" :key="i">{{ e }}</li>
          </ul>
          <button type="submit" class="btn enviar" :disabled="enviando">{{ enviando ? 'Enviando...' : 'Enviar' }}</button>
        </form>
      </template>
    </main>
  </div>
</template>

<style scoped>
/* Tema próprio e claro, independente do tema do aplicativo (inclusive para os campos compartilhados). */
.publica {
  --p-bg: #f3f4f6; --p-card: #ffffff; --p-borda: #e5e7eb; --p-texto: #111827; --p-suave: #6b7280; --p-acento: #0e7490;
  --bg-primary: #ffffff; --bg-secondary: #f9fafb; --bg-surface: #ffffff; --bg-elevated: #f3f4f6; --border: #cbd5e1;
  --text-primary: #111827; --text-secondary: #4b5563; --text-muted: #6b7280; --accent: #0e7490; --danger: #b91c1c;
  min-height: 100vh; background: var(--p-bg); color: var(--p-texto); color-scheme: light;
  font-family: system-ui, -apple-system, 'Segoe UI', Roboto, sans-serif; overflow-y: auto; position: fixed; inset: 0;
}
.pagina { max-width: 640px; margin: 0 auto; padding: 20px 14px 48px; display: flex; flex-direction: column; gap: 14px; }
.estado { text-align: center; color: var(--p-suave); margin-top: 60px; }
.cartao { background: var(--p-card); border: 1px solid var(--p-borda); border-radius: 12px; padding: 16px; }
.estado.cartao { margin-top: 60px; }
.topo { padding: 4px 2px; }
.marca { display: flex; align-items: center; gap: 10px; margin-bottom: 6px; }
.logo { max-height: 40px; max-width: 160px; object-fit: contain; }
.empresa { margin: 0; font-size: 13px; font-weight: 600; color: var(--p-acento); text-transform: uppercase; letter-spacing: .05em; }
h1 { margin: 4px 0; font-size: 24px; line-height: 1.25; overflow-wrap: anywhere; }
.intro { margin: 6px 0 0; color: var(--p-suave); font-size: 14px; white-space: pre-line; overflow-wrap: anywhere; }
.form { display: flex; flex-direction: column; gap: 14px; }
.form :deep(input:not([type='checkbox'])), .form :deep(select), .form :deep(textarea) { font-size: 16px; padding: 10px; }
.form :deep(label) { font-size: 13px; }
.armadilha { position: absolute; left: -10000px; top: auto; width: 1px; height: 1px; overflow: hidden; }
.erros { margin: 0; padding: 10px 12px 10px 28px; border-radius: 8px; background: #fee2e2; color: #991b1b; font-size: 14px; }
.btn { padding: 12px 16px; border-radius: 8px; border: 1px solid #cbd5e1; background: #fff; color: var(--p-texto); font-size: 15px; font-weight: 600; cursor: pointer; font-family: inherit; }
.btn:disabled { opacity: .6; cursor: default; }
.btn.enviar { background: var(--p-acento); border-color: var(--p-acento); color: #fff; }
.final { text-align: center; margin-top: 40px; }
.final .mdi { font-size: 44px; color: #15803d; }
.final .mensagem { margin: 6px 0 0; color: var(--p-suave); white-space: pre-line; overflow-wrap: anywhere; }
</style>
