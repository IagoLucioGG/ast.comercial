<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { usePermissoes } from '@/composables/usePermissoes'
import UiTabs, { type AbaConfig } from '@/components/ui/UiTabs.vue'
import AssistenteImportacao from './AssistenteImportacao.vue'
import HistoricoImportacoes from './HistoricoImportacoes.vue'

const { podeGeral } = usePermissoes()
// Sem a permissão geral "Importar planilhas", só o histórico fica disponível (o servidor também recusa a importação).
const podeImportar = computed(() => podeGeral('importar'))
const aba = ref(podeImportar.value ? 'nova' : 'historico')
watch(podeImportar, (pode) => { if (!pode) aba.value = 'historico' })
const totalHistorico = ref<number | undefined>(undefined)
/** Incrementa quando uma importação termina; o histórico recarrega sozinho. */
const versao = ref(0)

function abas(): AbaConfig[] {
  const historico = { chave: 'historico', rotulo: 'Histórico', icone: 'mdi-history', contador: totalHistorico.value }
  return podeImportar.value
    ? [{ chave: 'nova', rotulo: 'Nova importação', icone: 'mdi-database-import-outline' }, historico]
    : [historico]
}
</script>

<template>
  <div class="ia">
    <p class="ia-intro">
      Traga clientes, contatos, produtos e negócios de uma planilha CSV. Você relaciona as colunas, confere os erros
      antes de gravar e baixa o relatório do que ficou de fora.
    </p>
    <p v-if="!podeImportar" class="ia-intro" role="status">Seu perfil não pode importar planilhas. Você vê só o histórico das importações.</p>
    <UiTabs v-model="aba" :abas="abas()" />
    <div class="ia-corpo">
      <AssistenteImportacao v-if="podeImportar" v-show="aba === 'nova'" @concluida="versao++" />
      <HistoricoImportacoes
        v-show="aba === 'historico'"
        :atualizar="versao"
        @total="totalHistorico = $event"
      />
    </div>
  </div>
</template>

<style scoped>
.ia { display: flex; flex-direction: column; gap: 14px; }
.ia-intro { margin: 0; max-width: 720px; font-size: 13px; line-height: 1.5; color: var(--text-muted); }
.ia-corpo { padding-top: 4px; }
</style>
