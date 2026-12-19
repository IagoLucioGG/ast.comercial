<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import UiModal from '@/components/ui/UiModal.vue'
import { odataRequest, montarQuery } from '@/services/api'
import { useToast } from '@/composables/useToast'
import CampoEmails from './CampoEmails.vue'

/**
 * Enviar a proposta: por e-mail (servidor de e-mail do sistema, com PDF opcional), por WhatsApp (abre o wa.me com a
 * mensagem) ou copiando o link. Cada envio ganha um código no link, para saber se o cliente abriu.
 */
const props = defineProps<{
  modelValue: boolean
  propostaId: number
  codigo: string
  titulo: string
  contatoId?: number | null
  /** Cliente da proposta: os contatos dele aparecem como sugestão de destinatário. */
  clienteId?: number | null
  responsavel?: string | null
}>()
const emit = defineEmits<{ 'update:modelValue': [v: boolean]; enviado: [] }>()

interface Resultado { envioId: number; link: string; situacao: string; erro: string | null; whatsApp: string | null }

const toast = useToast()
const canal = ref<'email' | 'whatsapp' | 'link'>('email')
const contatoNome = ref('')
const para = ref<string[]>([])
const copia = ref<string[]>([])
const assunto = ref('')
const mensagem = ref('')
const anexarPdf = ref(true)
const celular = ref('')
const mensagemWhats = ref('')
const enviando = ref(false)
const erro = ref('')
const linkCopiado = ref('')

const saudacao = computed(() => (contatoNome.value ? `Olá, ${contatoNome.value.split(' ')[0]}!` : 'Olá!'))

async function preparar() {
  erro.value = ''
  linkCopiado.value = ''
  contatoNome.value = ''
  para.value = []
  celular.value = ''
  copia.value = []
  anexarPdf.value = true
  if (props.contatoId) {
    try {
      const c = await odataRequest<{ Nome?: string; Email?: string | null; Telefone?: string | null }>(
        'GET', `PessoasContato(${props.contatoId})${montarQuery({ $select: 'Nome,Email,Telefone' })}`)
      contatoNome.value = c.Nome ?? ''
      para.value = c.Email ? [c.Email.trim().toLowerCase()] : []
      celular.value = c.Telefone ?? ''
    } catch { /* o destinatário é digitado */ }
  }
  assunto.value = `Proposta ${props.codigo}${props.titulo ? ` - ${props.titulo}` : ''}`
  const assinatura = props.responsavel ? `\n\nAtenciosamente,\n${props.responsavel}` : ''
  mensagem.value = `${saudacao.value}\n\nSegue a proposta ${props.codigo}. Pelo link abaixo você pode ver o documento, baixar o PDF e responder.${assinatura}`
  mensagemWhats.value = `${saudacao.value} Segue a proposta ${props.codigo}${props.titulo ? ` (${props.titulo})` : ''}:`
}
watch(() => props.modelValue, (aberto) => { if (aberto) preparar() })

// ---------- contatos do cliente (sugestões de destinatário) ----------
const contatos = ref<{ nome: string; email: string }[]>([])
async function carregarContatos() {
  contatos.value = []
  if (!props.clienteId) return
  try {
    const r = await odataRequest<{ value: { Nome: string; Email: string | null }[] }>('GET', `PessoasContato${montarQuery({
      $filter: `ClienteId eq ${props.clienteId} and Email ne null`, $select: 'Nome,Email', $orderby: 'Nome,Id', $top: 100 })}`)
    contatos.value = (r.value ?? []).filter((c) => c.Email).map((c) => ({ nome: c.Nome, email: c.Email!.trim() }))
  } catch { contatos.value = [] }
}
watch(() => props.modelValue, (aberto) => { if (aberto) carregarContatos() })

const campoPara = ref<InstanceType<typeof CampoEmails> | null>(null)
const campoCopia = ref<InstanceType<typeof CampoEmails> | null>(null)

// ---------- como o cliente recebe ----------
const verPrevia = ref(false)
const paragrafos = computed(() => mensagem.value.replace(/\r\n/g, '\n').split(/\n{2,}/).map((p) => p.trim()).filter(Boolean))

async function enviar() {
  erro.value = ''
  enviando.value = true
  const origem = window.location.origin
  try {
    if (canal.value === 'email') {
      // Texto digitado sem Enter também vale.
      campoPara.value?.confirmarTexto()
      campoCopia.value?.confirmarTexto()
      if (!para.value.length) { erro.value = 'Informe o e-mail do destinatário.'; return }
      const invalidos = [...(campoPara.value?.invalidos ?? []), ...(campoCopia.value?.invalidos ?? [])]
      if (invalidos.length) { erro.value = `Corrija o e-mail inválido: ${invalidos.join(', ')}`; return }
      await odataRequest<Resultado>('POST', `Propostas(${props.propostaId})/EnviarEmail`, {
        para: para.value, copia: copia.value, assunto: assunto.value, mensagem: mensagem.value, anexarPdf: anexarPdf.value, origem,
      })
      toast.success(`E-mail enviado para ${para.value.join(', ')}.`)
      emit('enviado')
      emit('update:modelValue', false)
    } else if (canal.value === 'whatsapp') {
      // A janela abre antes da resposta (bloqueador de pop-up); o endereço chega depois.
      const janela = window.open('about:blank', '_blank')
      try {
        const r = await odataRequest<Resultado>('POST', `Propostas(${props.propostaId})/RegistrarEnvio`, {
          canal: 'WhatsApp', destinatario: celular.value, mensagem: mensagemWhats.value, origem,
        })
        if (janela && r.whatsApp) { janela.opener = null; janela.location.href = r.whatsApp } else if (r.whatsApp) window.open(r.whatsApp, '_blank', 'noopener')
        toast.success('WhatsApp aberto com a mensagem e o link.')
        emit('enviado')
        emit('update:modelValue', false)
      } catch (e) { janela?.close(); throw e }
    } else {
      const r = await odataRequest<Resultado>('POST', `Propostas(${props.propostaId})/RegistrarEnvio`, { canal: 'Link', origem })
      linkCopiado.value = r.link
      try { await navigator.clipboard.writeText(r.link); toast.success('Link copiado.') } catch { toast.info('Copie o link abaixo.') }
      emit('enviado')
    }
  } catch (e) {
    erro.value = e instanceof Error ? e.message : 'Não foi possível enviar.'
  } finally {
    enviando.value = false
  }
}

const rotuloBotao = computed(() => ({ email: 'Enviar e-mail', whatsapp: 'Abrir WhatsApp', link: 'Gerar e copiar link' })[canal.value])
</script>

<template>
  <UiModal :model-value="modelValue" titulo="Enviar proposta" largura="560px" @update:model-value="emit('update:modelValue', $event)">
    <div class="canais" role="tablist" aria-label="Como enviar">
      <button type="button" role="tab" :aria-selected="canal === 'email'" :class="{ ativo: canal === 'email' }" @click="canal = 'email'"><i aria-hidden="true" class="mdi mdi-email-outline"></i> E-mail</button>
      <button type="button" role="tab" :aria-selected="canal === 'whatsapp'" :class="{ ativo: canal === 'whatsapp' }" @click="canal = 'whatsapp'"><i aria-hidden="true" class="mdi mdi-whatsapp"></i> WhatsApp</button>
      <button type="button" role="tab" :aria-selected="canal === 'link'" :class="{ ativo: canal === 'link' }" @click="canal = 'link'"><i aria-hidden="true" class="mdi mdi-link-variant"></i> Link</button>
    </div>

    <form class="form" @submit.prevent="enviar">
      <template v-if="canal === 'email'">
        <CampoEmails ref="campoPara" v-model="para" rotulo="Para *" :sugestoes="contatos" placeholder="cliente@empresa.com.br" :maximo="10" />
        <CampoEmails ref="campoCopia" v-model="copia" rotulo="Cópia" :sugestoes="contatos" placeholder="Enter ou vírgula separa os e-mails" :maximo="10" />
        <label class="campo"><span>Assunto *</span><input v-model="assunto" type="text" maxlength="200" /></label>
        <label class="campo"><span>Mensagem</span><textarea v-model="mensagem" rows="7" maxlength="5000"></textarea></label>
        <label class="check"><input v-model="anexarPdf" type="checkbox" /> Anexar o PDF da proposta</label>
        <p class="dica">O e-mail leva um botão com o link da proposta. As respostas do cliente vão para o responsável.</p>
        <button type="button" class="link-previa" :aria-expanded="verPrevia" @click="verPrevia = !verPrevia">
          <i class="mdi" :class="verPrevia ? 'mdi-chevron-up' : 'mdi-eye-outline'" aria-hidden="true"></i> {{ verPrevia ? 'Esconder' : 'Ver como o cliente recebe' }}
        </button>
        <!-- Mesmo formato do e-mail montado no servidor (mensagem como texto, botão do link, rodapé com o código). -->
        <div v-if="verPrevia" class="previa" role="region" aria-label="Como o cliente recebe">
          <p class="previa-cab"><strong>{{ assunto || '(sem assunto)' }}</strong><br />Para: {{ para.join(', ') || '—' }}<template v-if="anexarPdf"> · com PDF anexo</template></p>
          <p v-for="(p, i) in paragrafos" :key="i" class="previa-par">{{ p }}</p>
          <p><span class="previa-botao">Ver a proposta</span></p>
          <p class="previa-rodape">{{ codigo }}<template v-if="titulo"> · {{ titulo }}</template></p>
        </div>
      </template>
      <template v-else-if="canal === 'whatsapp'">
        <label class="campo"><span>Celular *</span><input v-model="celular" type="tel" placeholder="(11) 98765-4321" /></label>
        <label class="campo"><span>Mensagem</span><textarea v-model="mensagemWhats" rows="4" maxlength="2000"></textarea></label>
        <p class="dica">O WhatsApp abre com a mensagem e o link prontos; é só enviar.</p>
      </template>
      <template v-else>
        <p class="dica">Gera um link com código próprio (para saber quando o cliente abriu) e copia para colar onde quiser.</p>
        <input v-if="linkCopiado" class="link" :value="linkCopiado" readonly aria-label="Link da proposta" @focus="($event.target as HTMLInputElement).select()" />
      </template>
      <p v-if="erro" class="erro" role="alert">{{ erro }}</p>
    </form>

    <template #rodape>
      <button type="button" class="btn" @click="emit('update:modelValue', false)">{{ linkCopiado ? 'Fechar' : 'Cancelar' }}</button>
      <button type="button" class="btn primario" :disabled="enviando" @click="enviar">{{ enviando ? 'Enviando...' : rotuloBotao }}</button>
    </template>
  </UiModal>
</template>

<style scoped>
.canais { display: flex; gap: 6px; margin-bottom: 14px; }
.canais button { flex: 1; display: inline-flex; align-items: center; justify-content: center; gap: 6px; padding: 8px; border: 1px solid var(--border); border-radius: 8px; background: var(--bg-surface); color: var(--text-secondary); cursor: pointer; font-size: 13px; }
.canais button.ativo { border-color: var(--accent); color: var(--accent); font-weight: 600; }
.form { display: flex; flex-direction: column; gap: 12px; }
.campo { display: flex; flex-direction: column; gap: 5px; }
.campo > span { font-size: 12px; color: var(--text-secondary); }
.campo input, .campo textarea, .link { padding: 8px 10px; background: var(--bg-primary); border: 1px solid var(--border); border-radius: 6px; color: var(--text-primary); font-size: 13px; font-family: inherit; }
.campo textarea { resize: vertical; }
.check { display: flex; align-items: center; gap: 8px; font-size: 13px; color: var(--text-primary); }
.dica { margin: 0; font-size: 12px; color: var(--text-muted); }
.erro { margin: 0; font-size: 13px; color: var(--danger); }
.link-previa { align-self: flex-start; display: inline-flex; align-items: center; gap: 4px; background: none; border: 0; padding: 0; color: var(--accent); font-size: 12px; cursor: pointer; font-family: inherit; }
.previa { padding: 14px; border-radius: 8px; background: #fff; color: #1f2933; font-family: Arial, Helvetica, sans-serif; font-size: 14px; line-height: 1.5; max-height: 280px; overflow: auto; }
.previa p { margin: 0 0 10px; white-space: pre-line; overflow-wrap: anywhere; }
.previa-cab { font-size: 12px; color: #6b7280; border-bottom: 1px solid #e5e7eb; padding-bottom: 8px; }
.previa-cab strong { color: #1f2933; font-size: 14px; }
.previa-botao { display: inline-block; background: #1d4ed8; color: #fff; padding: 8px 18px; border-radius: 6px; font-weight: bold; }
.previa-rodape { font-size: 12px; color: #6b7280; }
.btn { display: inline-flex; align-items: center; gap: 6px; padding: 7px 14px; border-radius: 6px; border: 1px solid var(--border); background: var(--bg-elevated); color: var(--text-primary); font-size: 13px; cursor: pointer; }
.btn:disabled { opacity: .6; cursor: default; }
.btn.primario { background: var(--accent); border-color: var(--accent); color: #000; font-weight: 600; }
</style>
