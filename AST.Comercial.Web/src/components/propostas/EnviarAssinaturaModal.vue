<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import UiModal from '@/components/ui/UiModal.vue'
import CampoEmails from './CampoEmails.vue'
import { odataRequest, montarQuery } from '@/services/api'
import { useToast } from '@/composables/useToast'
import { enviarParaAssinatura, type AssinaturaProposta, type SugestaoSignatario } from '@/composables/useAssinaturaApi'

/**
 * Enviar a proposta para assinatura eletrônica: o servidor gera o PDF atual, cria o envelope no provedor e avisa os
 * signatários por e-mail. Quem assina: o contato do cliente, outros e-mails e, se quiser, o responsável da empresa.
 */
const props = defineProps<{
  modelValue: boolean
  propostaId: number
  codigo: string
  clienteId?: number | null
  provedor?: string | null
  contato?: SugestaoSignatario | null
  responsavel?: SugestaoSignatario | null
}>()
const emit = defineEmits<{ 'update:modelValue': [v: boolean]; enviado: [AssinaturaProposta] }>()

const toast = useToast()
const incluirContato = ref(true)
const incluirResponsavel = ref(false)
const outros = ref<string[]>([])
const mensagem = ref('')
const enviando = ref(false)
const erro = ref('')
const campoOutros = ref<InstanceType<typeof CampoEmails> | null>(null)
/** Contatos do cliente: sugestões para "outros e-mails" (e o nome que vai para o provedor). */
const contatos = ref<{ nome: string; email: string }[]>([])

function preparar() {
  erro.value = ''
  incluirContato.value = !!props.contato
  incluirResponsavel.value = false
  outros.value = []
  mensagem.value = `Segue a proposta ${props.codigo} para assinatura eletrônica.`
}

async function carregarContatos() {
  contatos.value = []
  if (!props.clienteId) return
  try {
    const r = await odataRequest<{ value: { Nome: string; Email: string | null }[] }>('GET', `PessoasContato${montarQuery({
      $filter: `ClienteId eq ${props.clienteId} and Email ne null`, $select: 'Nome,Email', $orderby: 'Nome,Id', $top: 100 })}`)
    contatos.value = (r.value ?? []).filter((c) => c.Email).map((c) => ({ nome: c.Nome, email: c.Email!.trim() }))
  } catch { contatos.value = [] }
}
watch(() => props.modelValue, (aberto) => { if (aberto) { preparar(); carregarContatos() } })

const total = computed(() => (incluirContato.value && props.contato ? 1 : 0) + (incluirResponsavel.value && props.responsavel ? 1 : 0) + outros.value.length)

function nomeDe(email: string) {
  return contatos.value.find((c) => c.email.toLowerCase() === email.toLowerCase())?.nome ?? (email.split('@')[0] || email)
}

async function enviar() {
  erro.value = ''
  campoOutros.value?.confirmarTexto()
  if (campoOutros.value?.invalidos.length) { erro.value = `Corrija o e-mail inválido: ${campoOutros.value.invalidos.join(', ')}`; return }
  const signatarios: { nome: string; email: string; papel: string }[] = []
  if (incluirContato.value && props.contato) signatarios.push({ nome: props.contato.nome, email: props.contato.email, papel: 'Contato' })
  if (incluirResponsavel.value && props.responsavel) signatarios.push({ nome: props.responsavel.nome, email: props.responsavel.email, papel: 'Responsavel' })
  for (const email of outros.value) signatarios.push({ nome: nomeDe(email), email, papel: 'Outro' })
  if (!signatarios.length) { erro.value = 'Escolha ao menos um signatário.'; return }
  enviando.value = true
  try {
    const r = await enviarParaAssinatura(props.propostaId, signatarios, mensagem.value.trim())
    toast.success('Proposta enviada para assinatura.')
    emit('enviado', r)
    emit('update:modelValue', false)
  } catch (e) {
    erro.value = e instanceof Error ? e.message : 'Não foi possível enviar para assinatura.'
  } finally {
    enviando.value = false
  }
}
</script>

<template>
  <UiModal :model-value="modelValue" titulo="Enviar para assinatura" largura="560px" @update:model-value="emit('update:modelValue', $event)">
    <form class="form" @submit.prevent="enviar">
      <p class="dica">
        O PDF atual da proposta vai para a {{ provedor ?? 'assinatura eletrônica' }} e cada signatário recebe um e-mail para assinar.
        Quando todos assinarem, a proposta fica aceita e o PDF assinado fica guardado aqui.
      </p>
      <fieldset class="quem">
        <legend>Quem assina</legend>
        <label v-if="contato" class="check"><input v-model="incluirContato" type="checkbox" /> <span><strong>{{ contato.nome }}</strong> · {{ contato.email }} <small>contato do cliente</small></span></label>
        <p v-else class="dica">A proposta não tem contato com e-mail. Informe os e-mails abaixo.</p>
        <label v-if="responsavel" class="check"><input v-model="incluirResponsavel" type="checkbox" /> <span><strong>{{ responsavel.nome }}</strong> · {{ responsavel.email }} <small>responsável da empresa</small></span></label>
      </fieldset>
      <CampoEmails ref="campoOutros" v-model="outros" rotulo="Outros e-mails" :sugestoes="contatos" placeholder="Enter ou vírgula separa os e-mails" :maximo="8" />
      <label class="campo"><span>Mensagem aos signatários</span><textarea v-model="mensagem" rows="3" maxlength="1000"></textarea></label>
      <p v-if="erro" class="erro" role="alert">{{ erro }}</p>
    </form>
    <template #rodape>
      <button type="button" class="btn" @click="emit('update:modelValue', false)">Cancelar</button>
      <button type="button" class="btn primario" :disabled="enviando" @click="enviar">
        {{ enviando ? 'Enviando...' : total > 1 ? `Enviar para ${total} signatários` : 'Enviar para assinatura' }}
      </button>
    </template>
  </UiModal>
</template>

<style scoped>
.form { display: flex; flex-direction: column; gap: 12px; }
.quem { border: 1px solid var(--border); border-radius: 8px; padding: 10px 12px; display: flex; flex-direction: column; gap: 8px; margin: 0; }
.quem legend { font-size: 12px; color: var(--text-secondary); padding: 0 4px; }
.check { display: flex; align-items: flex-start; gap: 8px; font-size: 13px; color: var(--text-primary); }
.check small { color: var(--text-muted); margin-left: 4px; }
.campo { display: flex; flex-direction: column; gap: 5px; }
.campo > span { font-size: 12px; color: var(--text-secondary); }
.campo textarea { padding: 8px 10px; background: var(--bg-primary); border: 1px solid var(--border); border-radius: 6px; color: var(--text-primary); font-size: 13px; font-family: inherit; resize: vertical; }
.dica { margin: 0; font-size: 12px; color: var(--text-muted); line-height: 1.5; }
.erro { margin: 0; font-size: 13px; color: var(--danger); }
.btn { display: inline-flex; align-items: center; gap: 6px; padding: 7px 14px; border-radius: 6px; border: 1px solid var(--border); background: var(--bg-elevated); color: var(--text-primary); font-size: 13px; cursor: pointer; }
.btn:disabled { opacity: .6; cursor: default; }
.btn.primario { background: var(--accent); border-color: var(--accent); color: #000; font-weight: 600; }
</style>
