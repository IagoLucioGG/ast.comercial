<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useToast } from '@/composables/useToast'
import { usePermissoes } from '@/composables/usePermissoes'
import { carregarModulosEmpresa, salvarModulosEmpresa, type ModuloEmpresa } from './permissoes/permissoesApi'
import './comum/admin-comum.css'

const toast = useToast()
const permissoes = usePermissoes()
const modulos = ref<ModuloEmpresa[]>([])
const nomeErp = ref<string | null>(null)
const carregando = ref(true)
const erro = ref('')
const salvando = ref(false)

const DESCRICOES: Record<string, string> = {
  atividades: 'Tarefas, ligações e reuniões, com o calendário.',
  propostas: 'Propostas e documentos, numeração e envio.',
  pedidos: 'Pedidos gerados a partir das propostas.',
  produtos: 'Cadastro de produtos e listas de preço.',
  metas: 'Metas de vendas e o acompanhamento no menu.',
  relatorios: 'Painéis e gráficos de relatórios.',
  aprovacoes: 'Fluxos e caixa de aprovações.',
  ast: 'Assistente de IA: pergunte, resumo do dia e análise de negócios.',
}

function aplicar(r: { modulos: ModuloEmpresa[]; nomeErp: string | null }) {
  modulos.value = r.modulos
  nomeErp.value = r.nomeErp
}

async function carregar() {
  carregando.value = true
  erro.value = ''
  try {
    aplicar(await carregarModulosEmpresa())
  } catch (e) {
    erro.value = e instanceof Error ? e.message : 'Não foi possível carregar os módulos.'
  } finally {
    carregando.value = false
  }
}

const desligadosPeloUsuario = computed(() => modulos.value.filter((m) => !m.ativo && !m.bloqueadoPeloErp).map((m) => m.chave))

/** Liga ou desliga na hora. Pedidos integrado ao ERP não muda por aqui. */
async function alternar(m: ModuloEmpresa, ligado: boolean) {
  if (salvando.value || m.bloqueadoPeloErp) return
  const desativados = ligado
    ? desligadosPeloUsuario.value.filter((c) => c !== m.chave)
    : [...desligadosPeloUsuario.value, m.chave]
  salvando.value = true
  try {
    aplicar(await salvarModulosEmpresa(desativados))
    toast.success(ligado ? `${m.rotulo} ligado.` : `${m.rotulo} desligado para a empresa.`)
    void permissoes.carregar(true)
  } catch (e) {
    toast.error(e instanceof Error ? e.message : 'Não foi possível salvar os módulos.')
    await carregar()
  } finally {
    salvando.value = false
  }
}

onMounted(carregar)
</script>

<template>
  <div class="adm-tela">
    <div class="adm-aviso">
      Módulo desligado some do menu e das telas para <strong>todos os usuários, inclusive o Administrador</strong>, e o servidor
      recusa as chamadas dele. Os dados continuam guardados. Cada perfil também pode ter módulos desligados, em Perfis de usuário.
    </div>
    <p v-if="carregando" class="adm-vazio" role="status">Carregando módulos…</p>
    <div v-else-if="erro" class="adm-erro" role="alert">
      <p>{{ erro }}</p>
      <button type="button" class="adm-btn" @click="carregar">Tentar de novo</button>
    </div>
    <fieldset v-else class="mod-lista" :disabled="salvando">
      <legend class="sr-only">Módulos do sistema</legend>
      <label v-for="m in modulos" :key="m.chave" class="mod-item" :class="{ bloqueado: m.bloqueadoPeloErp }">
        <input
          type="checkbox"
          :checked="m.ativo"
          :disabled="m.bloqueadoPeloErp"
          @change="alternar(m, ($event.target as HTMLInputElement).checked)"
        />
        <span>
          <strong>{{ m.rotulo }}</strong>
          <small>{{ DESCRICOES[m.chave] }}</small>
          <small v-if="m.bloqueadoPeloErp" class="mod-erp">Desativado: as vendas são integradas ao {{ nomeErp || 'ERP' }}. Mude em Dados da empresa.</small>
        </span>
      </label>
    </fieldset>
  </div>
</template>

<style scoped>
.mod-lista { display: grid; grid-template-columns: repeat(auto-fill, minmax(320px, 1fr)); gap: 10px; border: 0; padding: 0; margin: 0; }
.mod-item { display: flex; gap: 10px; align-items: flex-start; padding: 12px 14px; border: 1px solid var(--border); border-radius: 10px; background: var(--bg-surface); cursor: pointer; }
.mod-item.bloqueado { cursor: not-allowed; opacity: .75; }
.mod-item input { margin-top: 3px; }
.mod-item span { display: flex; flex-direction: column; gap: 2px; }
.mod-item strong { color: var(--text-primary); font-size: 14px; }
.mod-item small { color: var(--text-muted); font-size: 12px; }
.mod-erp { color: var(--danger); }
</style>
