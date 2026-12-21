<script setup lang="ts">
import { computed, nextTick, onMounted, ref, watch } from 'vue'
import { useRoute } from 'vue-router'
import { useMarcaPublica } from '@/composables/useMarca'
import { formatarMoeda } from '@/composables/usePropostaTotais'
import { aoCarregarIframe } from '@/composables/alturaIframe'
import AssinaturaPad from '@/components/propostas/AssinaturaPad.vue'

interface ItemPublico { descricao?: string | null; quantidade?: number | null; precoUnitario?: number | null; desconto?: number | null; total?: number | null }
interface ParcelaPublica { numero: number; vencimento?: string | null; valor?: number | null }
interface PropostaPublica {
  numero?: number | string | null
  /** Código exibido (PRO-252-1). */
  codigo?: string | null
  tipo?: string | null
  titulo?: string | null
  empresaNome?: string | null
  empresaLogoUrl?: string | null
  responsavelNome?: string | null
  responsavelEmail?: string | null
  clienteNome?: string | null
  valor?: number | null
  moeda?: string | null
  validadeAte?: string | null
  status?: string | null
  itens?: ItemPublico[]
  parcelas?: ParcelaPublica[]
  documentoHtml?: string | null
  podeResponder?: boolean
  /** Link de revisão antiga: código da revisão que a substituiu. */
  substituidaPor?: string | null
  /** O prazo terminou sem resposta. */
  vencida?: boolean
  /** Depois do aceite. */
  aceitaPor?: string | null
  aceitaEm?: string | null
  assinatura?: string | null
}

type Estado = 'carregando' | 'ok' | 'naoEncontrada' | 'erro'

const route = useRoute()
const chave = computed(() => String(route.params.chave ?? ''))
// Marca da empresa (cores, logo, favicon), pela chave da própria proposta.
const marcaPublica = useMarcaPublica('proposta', chave)
const estado = ref<Estado>('carregando')
const dados = ref<PropostaPublica | null>(null)
const mensagemErro = ref('')

// resposta do cliente
const modo = ref<'aceitar' | 'recusar' | null>(null)
const nome = ref('')
const email = ref('')
const motivo = ref('')
/** Assinatura desenhada no aceite (PNG em data URL). */
const assinatura = ref<string | null>(null)
const enviando = ref(false)
const erroEnvio = ref('')
const resultado = ref('')

// Chamadas diretas (fetch) SEM o cabeçalho Authorization: página pública e anônima
function url(sufixo = ''): string {
  return `/api/publico/propostas/${encodeURIComponent(chave.value)}${sufixo}`
}

async function carregar() {
  estado.value = 'carregando'
  dados.value = null
  resultado.value = ''
  modo.value = null
  try {
    // O código do envio (?e=) diz de qual e-mail ou WhatsApp veio a abertura.
    const envio = typeof route.query.e === 'string' && /^[\w-]{1,64}$/.test(route.query.e) ? `?e=${route.query.e}` : ''
    const res = await fetch(url(envio), { headers: { Accept: 'application/json' } })
    if (res.status === 404) { estado.value = 'naoEncontrada'; return }
    if (!res.ok) throw new Error(`Falha ao carregar a proposta (${res.status}).`)
    dados.value = (await res.json()) as PropostaPublica
    estado.value = 'ok'
  } catch (e) {
    mensagemErro.value = e instanceof Error ? e.message : 'Falha ao carregar a proposta.'
    estado.value = 'erro'
  }
}

async function mensagemDe(res: Response, padrao: string): Promise<string> {
  try {
    const j = (await res.json()) as { erro?: string; message?: string }
    return j.erro ?? j.message ?? padrao
  } catch { return padrao }
}

async function enviar() {
  erroEnvio.value = ''
  if (modo.value === 'aceitar' && !nome.value.trim()) { erroEnvio.value = 'Informe seu nome para aceitar.'; return }
  if (modo.value === 'aceitar' && !assinatura.value) { erroEnvio.value = 'Desenhe sua assinatura para aceitar.'; return }
  enviando.value = true
  try {
    const aceitar = modo.value === 'aceitar'
    const corpo = aceitar
      ? { nome: nome.value.trim(), email: email.value.trim() || undefined, assinatura: assinatura.value }
      : { motivo: motivo.value.trim() || undefined }
    const res = await fetch(url(aceitar ? '/aceitar' : '/recusar'), {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', Accept: 'application/json' },
      body: JSON.stringify(corpo),
    })
    if (res.status === 404) { estado.value = 'naoEncontrada'; return }
    if (res.status === 409) {
      // já respondida (por esta ou outra pessoa): recarrega para mostrar o status real
      modo.value = null
      await carregar()
      resultado.value = 'Esta proposta já foi respondida; a resposta anterior foi mantida.'
      return
    }
    if (!res.ok) { erroEnvio.value = await mensagemDe(res, `Não foi possível registrar sua resposta (${res.status}).`); return }
    resultado.value = aceitar ? 'Proposta aceita. Obrigado!' : 'Resposta registrada. Você recusou a proposta.'
    modo.value = null
    if (dados.value) dados.value.podeResponder = false
    // atualiza o status exibido; se falhar, mantém o que já está na tela
    try {
      const r = await fetch(url(), { headers: { Accept: 'application/json' } })
      if (r.ok) dados.value = (await r.json()) as PropostaPublica
    } catch { /* mantém os dados atuais */ }
  } catch {
    erroEnvio.value = 'Sem conexão com o servidor. Tente novamente.'
  } finally {
    enviando.value = false
  }
}

/** Logo só por http/https (nada de javascript:, data: etc.). */
const logo = computed(() => {
  if (marcaPublica.logoUrl.value) return marcaPublica.logoUrl.value // logo enviada como arquivo (endereço do próprio sistema)
  const u = dados.value?.empresaLogoUrl
  if (!u) return null
  try { return ['http:', 'https:'].includes(new URL(u).protocol) ? u : null } catch { return null }
})
const emailResponsavel = computed(() => {
  const e = dados.value?.responsavelEmail?.trim()
  return e && /^[^\s@<>"']+@[^\s@<>"']+$/.test(e) ? e : null
})

const formRef = ref<HTMLElement | null>(null)
async function responder(m: 'aceitar' | 'recusar') {
  modo.value = m
  erroEnvio.value = ''
  await nextTick()
  formRef.value?.scrollIntoView({ behavior: 'smooth', block: 'start' })
  formRef.value?.querySelector<HTMLElement>('input, textarea')?.focus({ preventScroll: true })
}

function dinheiro(v: number | null | undefined): string {
  // sem moeda informada pelo servidor mostra só o número (nunca assume R$)
  const m = dados.value?.moeda ?? ''
  return formatarMoeda(v, /^[A-Za-z]{3}$/.test(m) ? m : '')
}
function dataBR(iso?: string | null): string {
  if (!iso) return '-'
  const d = new Date(iso)
  return Number.isNaN(d.getTime()) ? '-' : d.toLocaleDateString('pt-BR', { timeZone: 'UTC' })
}

onMounted(carregar)
watch(chave, carregar)
</script>

<template>
  <div class="publica" :style="marcaPublica.estilo.value">
    <main class="pagina">
      <p v-if="estado === 'carregando'" class="estado" role="status">Carregando proposta...</p>

      <div v-else-if="estado === 'naoEncontrada'" class="estado cartao" role="alert">
        <h1>Proposta não encontrada</h1>
        <p>O link pode estar incorreto ou a proposta expirou. Entre em contato com quem enviou o link.</p>
      </div>

      <div v-else-if="estado === 'erro'" class="estado cartao" role="alert">
        <h1>Não foi possível carregar</h1>
        <p>{{ mensagemErro }}</p>
        <button type="button" class="btn" @click="carregar">Tentar novamente</button>
      </div>

      <template v-else-if="dados">
        <header class="topo">
          <div v-if="logo || dados.empresaNome" class="marca">
            <img v-if="logo" class="logo" :src="logo" :alt="dados.empresaNome ? `Logo ${dados.empresaNome}` : 'Logo'" referrerpolicy="no-referrer" />
            <p v-if="dados.empresaNome" class="empresa">{{ dados.empresaNome }}</p>
          </div>
          <p class="numero">{{ dados.tipo === 'Documento' ? 'Documento' : 'Proposta' }} <span v-if="dados.codigo || dados.numero">{{ dados.codigo ?? `nº ${dados.numero}` }}</span></p>
          <h1>{{ dados.titulo || 'Proposta comercial' }}</h1>
          <p v-if="dados.clienteNome" class="cliente">Para: {{ dados.clienteNome }}</p>
          <p v-if="dados.podeResponder" class="selo aguardando">Aguardando sua resposta</p>
          <p v-else-if="dados.status" class="selo">{{ dados.status }}</p>
          <p v-if="dados.responsavelNome" class="contato">
            Dúvidas? Fale com <strong>{{ dados.responsavelNome }}</strong><template v-if="emailResponsavel">:
              <a :href="`mailto:${emailResponsavel}`">{{ emailResponsavel }}</a></template>
          </p>
        </header>

        <p v-if="resultado" class="aviso ok" role="status">{{ resultado }}</p>
        <section v-if="dados.aceitaPor" class="cartao aceite" aria-label="Aceite">
          <h2>Aceite</h2>
          <p>Aceita por <strong>{{ dados.aceitaPor }}</strong><template v-if="dados.aceitaEm"> em {{ new Date(dados.aceitaEm).toLocaleString('pt-BR') }}</template>.</p>
          <img v-if="dados.assinatura" class="assinatura-img" :src="dados.assinatura" :alt="`Assinatura de ${dados.aceitaPor}`" />
        </section>
        <p v-if="dados.substituidaPor != null" class="aviso" role="note">
          Esta proposta foi substituída por uma revisão mais nova<template v-if="dados.substituidaPor"> ({{ dados.substituidaPor }})</template>
          e não aceita mais resposta. Peça o link atualizado a quem enviou.
        </p>

        <section class="cartao resumo">
          <div><small>Valor total</small><strong>{{ dinheiro(dados.valor) }}</strong></div>
          <div><small>Válida até</small><strong>{{ dataBR(dados.validadeAte) }}</strong></div>
        </section>

        <!-- Com documento, os itens já estão nele: a tabela fica recolhida. -->
        <component :is="dados.documentoHtml ? 'details' : 'section'" v-if="dados.itens?.length" class="cartao itens">
          <summary v-if="dados.documentoHtml">Ver itens ({{ dados.itens.length }})</summary>
          <h2 v-else>Itens</h2>
          <div class="rolagem">
            <table class="tabela-itens">
              <thead>
                <tr><th>Descrição</th><th class="n">Qtd.</th><th class="n">Preço</th><th class="n">Desc.</th><th class="n">Total</th></tr>
              </thead>
              <tbody>
                <tr v-for="(i, idx) in dados.itens" :key="idx">
                  <td class="descricao">{{ i.descricao }}</td>
                  <td class="n" data-rotulo="Qtd.">{{ i.quantidade }}</td>
                  <td class="n" data-rotulo="Preço">{{ dinheiro(i.precoUnitario) }}</td>
                  <td class="n" data-rotulo="Desc.">{{ i.desconto ? `${i.desconto}%` : '-' }}</td>
                  <td class="n total" data-rotulo="Total">{{ dinheiro(i.total) }}</td>
                </tr>
              </tbody>
            </table>
          </div>
        </component>

        <section v-if="dados.parcelas?.length" class="cartao">
          <h2>Parcelas</h2>
          <div class="rolagem">
            <table>
              <thead><tr><th>Nº</th><th>Vencimento</th><th class="n">Valor</th></tr></thead>
              <tbody>
                <tr v-for="p in dados.parcelas" :key="p.numero">
                  <td>{{ p.numero }}</td><td>{{ dataBR(p.vencimento) }}</td><td class="n">{{ dinheiro(p.valor) }}</td>
                </tr>
              </tbody>
            </table>
          </div>
        </section>

        <section v-if="dados.documentoHtml" class="cartao">
          <h2>Documento</h2>
          <!-- HTML do servidor só dentro de iframe com sandbox, sem scripts. allow-same-origin só para medir a altura. -->
          <iframe class="doc" sandbox="allow-same-origin" :srcdoc="dados.documentoHtml" title="Documento da proposta" @load="aoCarregarIframe($event, 360)"></iframe>
        </section>

        <section v-if="dados.podeResponder && modo" ref="formRef" class="cartao resposta">
          <form class="form" @submit.prevent="enviar">
            <h2>{{ modo === 'aceitar' ? 'Confirmar aceite' : 'Recusar proposta' }}</h2>
            <template v-if="modo === 'aceitar'">
              <label><span>Seu nome *</span><input v-model="nome" type="text" maxlength="120" autocomplete="name" required /></label>
              <label><span>Seu e-mail (opcional)</span><input v-model="email" type="email" maxlength="160" autocomplete="email" /></label>
              <div class="campo-assinatura"><span>Sua assinatura *</span><AssinaturaPad v-model="assinatura" /></div>
              <p class="dica">Ao confirmar, você aceita esta proposta nas condições acima.</p>
            </template>
            <label v-else><span>Motivo (opcional)</span><textarea v-model="motivo" rows="3" maxlength="1000"></textarea></label>
            <p v-if="erroEnvio" class="aviso erro" role="alert">{{ erroEnvio }}</p>
            <div class="botoes">
              <button type="button" class="btn" :disabled="enviando" @click="modo = null">Voltar</button>
              <button type="submit" class="btn" :class="modo === 'aceitar' ? 'aceitar' : 'recusar'" :disabled="enviando">
                {{ enviando ? 'Enviando...' : modo === 'aceitar' ? 'Confirmar aceite' : 'Confirmar recusa' }}
              </button>
            </div>
          </form>
        </section>
        <template v-else-if="!dados.podeResponder">
          <p v-if="dados.vencida" class="aviso" role="note">O prazo desta proposta terminou<template v-if="dados.validadeAte"> em {{ new Date(dados.validadeAte).toLocaleDateString('pt-BR') }}</template>. Fale com quem enviou para receber uma proposta atualizada.</p>
          <p v-else-if="!resultado && dados.substituidaPor == null" class="aviso">{{ ['Aceita', 'Recusada'].includes(dados.status ?? '') ? `Esta proposta já foi respondida (${dados.status}).` : 'Esta proposta não está recebendo respostas no momento.' }}</p>
        </template>

        <!-- Barra fixa no rodapé: valor, validade e as ações sempre à mão (no celular, sem rolar até o fim). -->
        <div v-if="dados.documentoHtml || (dados.podeResponder && !modo)" class="barra-acoes" role="region" aria-label="Ações da proposta">
          <div class="barra-info">
            <strong>{{ dinheiro(dados.valor) }}</strong>
            <small v-if="dados.validadeAte">Válida até {{ dataBR(dados.validadeAte) }}</small>
          </div>
          <div class="barra-botoes">
            <!-- Link direto (sem token): o servidor devolve o PDF como anexo. -->
            <a v-if="dados.documentoHtml" class="btn baixar" :href="url('/pdf')" download><i class="mdi mdi-file-pdf-box" aria-hidden="true"></i> Baixar PDF</a>
            <template v-if="dados.podeResponder && !modo">
              <button type="button" class="btn recusar" @click="responder('recusar')">Recusar</button>
              <button type="button" class="btn aceitar" @click="responder('aceitar')">Aceitar proposta</button>
            </template>
          </div>
        </div>
      </template>
    </main>
  </div>
</template>

<style scoped>
/* Tema próprio e claro, independente do tema do aplicativo */
.publica {
  --p-bg: #f3f4f6; --p-card: #ffffff; --p-borda: #e5e7eb; --p-texto: #111827; --p-suave: #6b7280; --p-acento: #0e7490;
  min-height: 100vh; background: var(--p-bg); color: var(--p-texto); color-scheme: light;
  font-family: system-ui, -apple-system, 'Segoe UI', Roboto, sans-serif; overflow-y: auto; position: fixed; inset: 0;
}
.pagina { max-width: 860px; margin: 0 auto; padding: 20px 14px 48px; display: flex; flex-direction: column; gap: 14px; }
.estado { text-align: center; color: var(--p-suave); margin-top: 60px; }
.cartao { background: var(--p-card); border: 1px solid var(--p-borda); border-radius: 12px; padding: 16px; }
.estado.cartao { margin-top: 60px; }
.campo-assinatura { display: flex; flex-direction: column; gap: 6px; }
.campo-assinatura > span { font-size: 13px; }
.aceite p { margin: 0 0 8px; }
.assinatura-img { max-width: 280px; max-height: 120px; background: #fff; border-bottom: 1px solid #9ca3af; }
.baixar { display: inline-flex; align-items: center; justify-content: center; gap: 6px; text-decoration: none; }
.topo { padding: 4px 2px; }
.marca { display: flex; align-items: center; gap: 10px; margin-bottom: 6px; }
.logo { max-height: 40px; max-width: 160px; object-fit: contain; }
.contato { margin: 10px 0 0; font-size: 13px; color: var(--p-suave); }
.contato a { color: var(--p-acento); overflow-wrap: anywhere; }
.selo.aguardando { background: #fef3c7; color: #92400e; }
.itens > summary { cursor: pointer; font-size: 15px; font-weight: 600; }
details.itens[open] > summary { margin-bottom: 10px; }
.barra-acoes {
  position: sticky; bottom: 0; z-index: 5; display: flex; align-items: center; justify-content: space-between; gap: 12px; flex-wrap: wrap;
  background: var(--p-card); border: 1px solid var(--p-borda); border-radius: 12px; padding: 10px 14px; box-shadow: 0 -4px 16px rgba(17, 24, 39, .08);
}
.barra-info { display: flex; flex-direction: column; }
.barra-info strong { font-size: 18px; font-variant-numeric: tabular-nums; }
.barra-info small { font-size: 12px; color: var(--p-suave); }
.barra-botoes { display: flex; gap: 8px; flex-wrap: wrap; flex: 1 1 auto; justify-content: flex-end; }
.barra-botoes .btn { flex: 0 1 auto; padding: 10px 16px; font-size: 14px; }
.empresa { margin: 0; font-size: 13px; font-weight: 600; color: var(--p-acento); text-transform: uppercase; letter-spacing: .05em; }
.numero { margin: 2px 0 0; font-size: 13px; color: var(--p-suave); }
h1 { margin: 4px 0; font-size: 24px; line-height: 1.25; overflow-wrap: anywhere; }
h2 { margin: 0 0 10px; font-size: 15px; }
.cliente { margin: 0; color: var(--p-suave); font-size: 14px; }
.selo { display: inline-block; margin: 8px 0 0; padding: 2px 10px; border-radius: 999px; background: #e0f2fe; color: #075985; font-size: 12px; font-weight: 600; }
.resumo { display: grid; grid-template-columns: repeat(auto-fit, minmax(160px, 1fr)); gap: 12px; }
.resumo small { display: block; font-size: 11px; color: var(--p-suave); text-transform: uppercase; letter-spacing: .04em; }
.resumo strong { font-size: 20px; font-variant-numeric: tabular-nums; }
.rolagem { overflow-x: auto; }
table { width: 100%; border-collapse: collapse; font-size: 14px; min-width: 420px; }
th { text-align: left; font-size: 11px; color: var(--p-suave); text-transform: uppercase; padding: 6px 8px; border-bottom: 1px solid var(--p-borda); }
td { padding: 8px; border-bottom: 1px solid var(--p-borda); }
.n { text-align: right; font-variant-numeric: tabular-nums; white-space: nowrap; }
.doc { width: 100%; height: 70vh; min-height: 360px; border: 1px solid var(--p-borda); border-radius: 8px; background: #fff; }
.form { display: flex; flex-direction: column; gap: 12px; }
.form label { display: flex; flex-direction: column; gap: 4px; font-size: 13px; color: var(--p-suave); }
.form input, .form textarea { padding: 10px; border: 1px solid #cbd5e1; border-radius: 8px; font-size: 16px; color: var(--p-texto); background: #fff; font-family: inherit; }
.form input:focus, .form textarea:focus { outline: 2px solid var(--p-acento); outline-offset: 0; }
.dica { margin: 0; font-size: 12px; color: var(--p-suave); }
.botoes { display: flex; gap: 10px; flex-wrap: wrap; }
.btn { flex: 1 1 140px; padding: 12px 16px; border-radius: 8px; border: 1px solid #cbd5e1; background: #fff; color: var(--p-texto); font-size: 15px; font-weight: 600; cursor: pointer; }
.btn:disabled { opacity: .6; cursor: default; }
.btn.aceitar { background: #15803d; border-color: #15803d; color: #fff; }
.btn.recusar { background: #fff; border-color: #b91c1c; color: #b91c1c; }
.aviso { margin: 0; padding: 10px 12px; border-radius: 8px; background: #f3f4f6; color: var(--p-suave); font-size: 14px; text-align: center; }
.aviso.ok { background: #dcfce7; color: #166534; }
.aviso.erro { background: #fee2e2; color: #991b1b; text-align: left; }
@media (max-width: 520px) {
  h1 { font-size: 20px; }
  .resumo strong { font-size: 18px; }
  .pagina { padding-bottom: 16px; }
  .barra-acoes { border-radius: 12px 12px 0 0; margin: 0 -14px; }
  .barra-botoes { flex-basis: 100%; }
  .barra-botoes .btn { flex: 1 1 0; }
  /* Itens como cartões: sem rolagem lateral no celular. */
  .tabela-itens { min-width: 0; }
  .tabela-itens thead { display: none; }
  .tabela-itens tr { display: grid; grid-template-columns: repeat(3, 1fr); gap: 2px 10px; padding: 10px 0; border-bottom: 1px solid var(--p-borda); }
  .tabela-itens td { display: block; padding: 0; border: none; text-align: left; }
  .tabela-itens td.descricao { grid-column: 1 / -1; font-weight: 600; margin-bottom: 4px; overflow-wrap: anywhere; }
  .tabela-itens td[data-rotulo]::before { content: attr(data-rotulo); display: block; font-size: 11px; color: var(--p-suave); text-transform: uppercase; }
  .tabela-itens td.total { grid-column: 1 / -1; font-weight: 600; }
}
</style>
