<script setup lang="ts">
import { RouterView } from 'vue-router'
import UiToastHost from '@/components/ui/UiToastHost.vue'
</script>

<template>
  <RouterView />
  <UiToastHost />
</template>

<style>
/*
 * Paleta do AST Comercial (protótipo validado):
 * fundo quase branco neutro, cards e barra superior brancos, sidebar azul-marinho royal,
 * texto grafite, azul royal só como acento; verde/âmbar/vermelho suaves só em indicadores.
 * Os nomes antigos (--bg-*, --text-*, --accent) continuam valendo para as telas existentes.
 */
:root {
  --bg-primary: #f5f6f8;
  --bg-secondary: #eef0f4;
  --bg-surface: #ffffff;
  --bg-elevated: #f1f3f7;
  --border: #e2e6ed;
  --border-forte: #cfd5e0;
  --text-primary: #1f2a44;
  --text-secondary: #4b5568;
  --text-muted: #8a93a6;

  --accent: #1f4fd8;
  --accent-hover: #1a43bb;
  --accent-soft: #e9effd;
  --accent-contrast: #ffffff;

  --ok: #15803d;
  --ok-soft: #e7f5ec;
  --warn: #b45309;
  --warn-soft: #fdf3e1;
  --danger: #dc2626;
  --danger-soft: #fdecec;
  --info: #6d28d9;
  --info-soft: #f1ebfd;

  --sidebar-bg: #13214a;
  --sidebar-borda: #22325f;
  --sidebar-text: #c7d0e6;
  --sidebar-muted: #7f8bb0;
  --sidebar-ativo: #1f4fd8;
  --sidebar-card: #1a2a58;

  --coluna-bg: #eef0f4;
  --coluna-ganho: #ecf6ef;
  --sombra-card: 0 1px 2px rgba(16, 24, 40, .06);
  --sombra-flutuante: 0 10px 30px rgba(16, 24, 40, .14);
  --raio: 10px;
  --raio-sm: 6px;
  --header-h: 60px;
  --fonte: 'Inter', 'Plus Jakarta Sans', 'Segoe UI', -apple-system, BlinkMacSystemFont, Roboto, 'Helvetica Neue', Arial, sans-serif;
  color-scheme: light;
}

[data-theme="dark"] {
  --bg-primary: #0b1220;
  --bg-secondary: #0f182b;
  --bg-surface: #121c31;
  --bg-elevated: #18243d;
  --border: #22304d;
  --border-forte: #2e3f62;
  --text-primary: #e6eaf3;
  --text-secondary: #a7b1c6;
  --text-muted: #6d7894;

  --accent: #4d7bff;
  --accent-hover: #6b91ff;
  --accent-soft: rgba(77, 123, 255, .16);
  --accent-contrast: #ffffff;

  --ok: #34d399;
  --ok-soft: rgba(52, 211, 153, .14);
  --warn: #fbbf24;
  --warn-soft: rgba(251, 191, 36, .14);
  --danger: #f87171;
  --danger-soft: rgba(248, 113, 113, .14);
  --info: #a78bfa;
  --info-soft: rgba(167, 139, 250, .16);

  --sidebar-bg: #0a1430;
  --sidebar-borda: #1a2850;
  --sidebar-text: #c2cbe2;
  --sidebar-muted: #6f7ca3;
  --sidebar-ativo: #3a67f0;
  --sidebar-card: #111d40;

  --coluna-bg: #0f182b;
  --coluna-ganho: rgba(52, 211, 153, .07);
  --sombra-card: none;
  --sombra-flutuante: 0 12px 32px rgba(0, 0, 0, .45);
  color-scheme: dark;
}

*,
*::before,
*::after {
  margin: 0;
  padding: 0;
  box-sizing: border-box;
}

html {
  -webkit-text-size-adjust: 100%;
}

body {
  font-family: var(--fonte);
  font-size: 14px;
  background: var(--bg-primary);
  color: var(--text-primary);
  -webkit-font-smoothing: antialiased;
  -moz-osx-font-smoothing: grayscale;
  line-height: 1.5;
  min-height: 100vh;
  min-height: 100dvh;
}

button, input, select, textarea { font-family: inherit; }

::-webkit-scrollbar { width: 8px; height: 8px; }
::-webkit-scrollbar-track { background: transparent; }
::-webkit-scrollbar-thumb { background: var(--border-forte); border-radius: 4px; }
::-webkit-scrollbar-thumb:hover { background: var(--text-muted); }
::-webkit-scrollbar-corner { background: transparent; }
* { scrollbar-width: thin; scrollbar-color: var(--border-forte) transparent; }

/* Avatar de iniciais usado em várias telas */
.av-iniciais {
  display: inline-flex; align-items: center; justify-content: center; flex-shrink: 0;
  border-radius: 50%; background: var(--accent-soft); color: var(--accent);
  font-size: 10px; font-weight: 700; letter-spacing: .02em;
}
</style>
