<script setup lang="ts">
// Integrações prontas: RD Station (entrada de leads), chaves de API e hooks para Zapier, Make e n8n.
import { ref } from 'vue'
import RdStationAdmin from './integracoesProntas/RdStationAdmin.vue'
import ChavesApiAdmin from './integracoesProntas/ChavesApiAdmin.vue'
import HooksAdmin from './integracoesProntas/HooksAdmin.vue'
const abas = [
  { chave: 'rd', rotulo: 'RD Station', componente: RdStationAdmin },
  { chave: 'chaves', rotulo: 'Chaves de API', componente: ChavesApiAdmin },
  { chave: 'hooks', rotulo: 'Zapier, Make e n8n', componente: HooksAdmin },
]
const ativa = ref('rd')
</script>
<template>
  <div class="ip-tela">
    <div class="ip-abas" role="tablist" aria-label="Integrações prontas">
      <button v-for="a in abas" :id="`ip-aba-${a.chave}`" :key="a.chave" type="button" role="tab" class="ip-aba" :class="{ ativa: ativa === a.chave }"
        :aria-selected="ativa === a.chave" :aria-controls="`ip-painel-${a.chave}`" @click="ativa = a.chave">{{ a.rotulo }}</button>
    </div>
    <template v-for="a in abas" :key="a.chave">
      <div v-if="ativa === a.chave" :id="`ip-painel-${a.chave}`" role="tabpanel" :aria-labelledby="`ip-aba-${a.chave}`" class="ip-painel">
        <component :is="a.componente" />
      </div>
    </template>
  </div>
</template>
<style scoped>
.ip-tela { display: flex; flex-direction: column; height: 100%; }
.ip-abas { display: flex; gap: 4px; border-bottom: 1px solid var(--border); margin-bottom: 14px; }
.ip-aba { background: none; border: none; border-bottom: 2px solid transparent; padding: 8px 14px; font-size: 13px; font-weight: 500; color: var(--text-muted); cursor: pointer; }
.ip-aba:hover { color: var(--text-primary); }
.ip-aba.ativa { color: var(--text-primary); border-bottom-color: var(--accent, #6366f1); }
.ip-painel { flex: 1; min-height: 0; }
</style>
