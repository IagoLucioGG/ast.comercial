<script setup lang="ts">
// Chaves de API (Zapier, Make, n8n): cada chave age como um usuário de integração, com o perfil de acesso dele.
// A chave só aparece uma vez, ao criar.
import { computed, onMounted, ref } from 'vue'
import UiModal from '@/components/ui/UiModal.vue'
import { useToast } from '@/composables/useToast'
import { odataRequest, montarQuery } from '@/services/api'
import { dataHoraBr, ehIntegracao, msgErro } from '../comum/adminApi'
import { integracoesProntasApi as api, type ChaveApi } from './integracoesProntas'
import '../comum/admin-comum.css'
interface UsuarioInteg { Id: number; Nome: string; Tipo: number | string; Ativo: boolean }
const toast = useToast()
const itens = ref<ChaveApi[]>([])
const usuarios = ref<UsuarioInteg[]>([])
const carregando = ref(false)
const erro = ref('')
async function carregar() {
  carregando.value = true
  erro.value = ''
  try {
    itens.value = await api.chaves.listar()
    const q = montarQuery({ $orderby: 'Nome asc', $top: 100, $select: 'Id,Nome,Tipo,Ativo' })
    const lista = await odataRequest<UsuarioInteg[]>('GET', `Usuarios@Todos${q}`)
    usuarios.value = lista.filter((u) => ehIntegracao(u.Tipo) && u.Ativo)
  } catch (e) {
    erro.value = msgErro(e, 'Não foi possível carregar as chaves.')
  } finally { carregando.value = false }
}
onMounted(carregar)

const ativas = computed(() => itens.value.filter((c) => !c.revogadaEm))
// ---- criar
const modalAberto = ref(false)
const form = ref({ nome: '', usuarioId: null as number | null })
const erroForm = ref('')
const salvando = ref(false)
function abrirNova() {
  form.value = { nome: '', usuarioId: usuarios.value[0]?.Id ?? null }
  erroForm.value = ''
  modalAberto.value = true
}
const valorExibido = ref('')
const valorAberto = computed({ get: () => !!valorExibido.value, set: (v) => { if (!v) valorExibido.value = '' } })
async function criar() {
  if (!form.value.nome.trim()) { erroForm.value = 'Dê um nome à chave (ex.: Zapier).'; return }
  if (!form.value.usuarioId) { erroForm.value = 'Escolha o usuário de integração.'; return }
  salvando.value = true
  try {
    const r = await api.chaves.criar(form.value.nome.trim(), form.value.usuarioId)
    modalAberto.value = false
    valorExibido.value = r.valor
    await carregar()
  } catch (e) { erroForm.value = msgErro(e) } finally { salvando.value = false }
}
async function copiarValor() {
  try { await navigator.clipboard.writeText(valorExibido.value); toast.info('Chave copiada.') } catch { toast.warning('Não foi possível copiar. Selecione o texto e copie manualmente.') }
}
// ---- revogar
const alvo = ref<ChaveApi | null>(null)
const revogarAberto = computed({ get: () => !!alvo.value, set: (v) => { if (!v) alvo.value = null } })
async function revogar() {
  const c = alvo.value
  if (!c) return
  try {
    await api.chaves.revogar(c.id)
    toast.success('Chave revogada.')
    alvo.value = null
    await carregar()
  } catch (e) { toast.error(msgErro(e)) }
}
</script>
<template>
  <div class="adm-tela">
    <div class="adm-aviso"><strong>Atenção:</strong> a chave aparece só uma vez, ao criar. Envie no cabeçalho <code>X-Api-Key</code>. Ela vale as permissões do usuário de integração escolhido.</div>
    <div class="adm-barra">
      <button type="button" class="adm-btn primario" :disabled="!usuarios.length" @click="abrirNova"><i class="mdi mdi-plus" aria-hidden="true"></i> Nova chave</button>
      <span class="adm-total">{{ ativas.length }} {{ ativas.length === 1 ? 'chave ativa' : 'chaves ativas' }}</span>
    </div>
    <p v-if="!carregando && !usuarios.length" class="adm-ajuda-topo">Crie antes um usuário de integração em "Usuários de integração".</p>
    <div class="adm-tabela-wrap">
      <table class="adm-tabela">
        <thead><tr><th>Nome</th><th>Início da chave</th><th>Usuário de integração</th><th>Último uso</th><th>Status</th><th></th></tr></thead>
        <tbody>
          <tr v-if="carregando"><td colspan="6" class="adm-vazio">Carregando...</td></tr>
          <tr v-else-if="erro"><td colspan="6" class="adm-erro">{{ erro }}<br /><button type="button" class="adm-btn" @click="carregar">Tentar novamente</button></td></tr>
          <tr v-else-if="!itens.length"><td colspan="6" class="adm-vazio">Nenhuma chave de API.</td></tr>
          <template v-else>
            <tr v-for="c in itens" :key="c.id">
              <td class="adm-principal">{{ c.nome }}</td>
              <td><code>{{ c.prefixo }}…</code></td>
              <td>{{ c.usuarioNome || '-' }}</td>
              <td>{{ c.ultimoUsoEm ? dataHoraBr(c.ultimoUsoEm) : 'Nunca' }}</td>
              <td><span class="adm-dot" :class="{ on: !c.revogadaEm }"></span>{{ c.revogadaEm ? `Revogada em ${dataHoraBr(c.revogadaEm)}` : 'Ativa' }}</td>
              <td class="adm-acoes">
                <button v-if="!c.revogadaEm" type="button" class="adm-icone perigo" :aria-label="`Revogar ${c.nome}`" title="Revogar" @click="alvo = c"><i class="mdi mdi-key-remove" aria-hidden="true"></i></button>
              </td>
            </tr>
          </template>
        </tbody>
      </table>
    </div>

    <UiModal v-model="modalAberto" titulo="Nova chave de API" largura="480px">
      <form id="form-chave" class="adm-form" @submit.prevent="criar">
        <div class="adm-campo"><label for="ch-nome">Nome <span class="adm-obrig">*</span></label>
          <input id="ch-nome" v-model="form.nome" class="adm-input" maxlength="150" placeholder="Ex.: Zapier" /></div>
        <div class="adm-campo"><label for="ch-usuario">Usuário de integração <span class="adm-obrig">*</span></label>
          <select id="ch-usuario" v-model="form.usuarioId" class="adm-select">
            <option v-for="u in usuarios" :key="u.Id" :value="u.Id">{{ u.Nome }}</option>
          </select></div>
        <p v-if="erroForm" class="adm-invalido" role="alert">{{ erroForm }}</p>
      </form>
      <template #rodape>
        <button type="button" class="adm-btn" @click="modalAberto = false">Cancelar</button>
        <button type="submit" form="form-chave" class="adm-btn primario" :disabled="salvando">{{ salvando ? 'Criando...' : 'Criar chave' }}</button>
      </template>
    </UiModal>
    <UiModal v-model="valorAberto" titulo="Sua nova chave" largura="560px" :fechar-ao-clicar-fora="false">
      <p class="ch-txt">Copie e guarde a chave agora. Ela não será exibida novamente.</p>
      <div class="adm-token" style="margin-top: 12px">{{ valorExibido }}</div>
      <template #rodape>
        <button type="button" class="adm-btn" @click="copiarValor"><i class="mdi mdi-content-copy" aria-hidden="true"></i> Copiar</button>
        <button type="button" class="adm-btn primario" @click="valorExibido = ''">Já guardei</button>
      </template>
    </UiModal>
    <UiModal v-model="revogarAberto" titulo="Revogar chave" largura="460px">
      <p class="ch-txt">Revogar <strong>{{ alvo?.nome }}</strong>? Os sistemas que usam esta chave, e os hooks assinados com ela, param de funcionar na hora.</p>
      <template #rodape>
        <button type="button" class="adm-btn" @click="alvo = null">Cancelar</button>
        <button type="button" class="adm-btn perigo" @click="revogar">Revogar</button>
      </template>
    </UiModal>
  </div>
</template>
<style scoped>
.ch-txt { font-size: 14px; color: var(--text-secondary); line-height: 1.5; }
code { background: var(--bg-secondary); padding: 1px 5px; border-radius: 4px; font-size: 12px; }
</style>
