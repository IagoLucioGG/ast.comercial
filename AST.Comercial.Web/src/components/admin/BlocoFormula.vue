<script setup lang="ts">
// Bloco de uma fórmula no cadastro do campo: explica a regra, mostra a fórmula salva e abre o editor.
defineProps<{ rotulo: string; descricao: string; exemplo: string; formula: string }>()
defineEmits<{ editar: []; remover: [] }>()
</script>

<template>
  <div class="bf">
    <label class="bf-rotulo">{{ rotulo }}</label>
    <small class="bf-desc">{{ descricao }} Ex.: <code>{{ exemplo }}</code></small>
    <template v-if="formula">
      <pre class="bf-codigo">{{ formula }}</pre>
      <div class="bf-acoes">
        <button type="button" class="bf-btn" @click="$emit('editar')"><i class="mdi mdi-pencil-outline" aria-hidden="true"></i> Editar regra</button>
        <button type="button" class="bf-link" @click="$emit('remover')">Remover</button>
      </div>
    </template>
    <button v-else type="button" class="bf-btn bf-largo" @click="$emit('editar')"><i class="mdi mdi-function-variant" aria-hidden="true"></i> Criar regra</button>
  </div>
</template>

<style scoped>
.bf { display: flex; flex-direction: column; gap: 6px; }
.bf-rotulo { font-size: 11px; font-weight: 600; text-transform: uppercase; letter-spacing: .4px; color: var(--text-muted); }
.bf-desc { font-size: 12px; color: var(--text-muted); line-height: 1.5; }
.bf-desc code { padding: 0 4px; border-radius: 4px; background: var(--bg-secondary); font-size: 11px; color: var(--text-secondary); }
.bf-codigo { margin: 0; padding: 10px 12px; border: 1px solid var(--border); border-radius: 8px; background: var(--bg-secondary); color: var(--text-primary); font-family: Consolas, 'Courier New', monospace; font-size: 12px; white-space: pre-wrap; word-break: break-word; max-height: 120px; overflow: auto; }
.bf-acoes { display: flex; align-items: center; gap: 10px; }
.bf-btn { display: inline-flex; align-items: center; gap: 8px; padding: 9px 14px; border: 1px solid var(--border); border-radius: 8px; background: var(--bg-surface); color: var(--text-secondary); font-size: 13px; cursor: pointer; }
.bf-btn .mdi { color: var(--accent); }
.bf-btn:hover { border-color: var(--accent); color: var(--accent); }
.bf-largo { width: 100%; }
.bf-link { border: 0; background: none; padding: 0; color: var(--danger, #dc2626); font-size: 12px; cursor: pointer; }
.bf-link:hover { text-decoration: underline; }
</style>
