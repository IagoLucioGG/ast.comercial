<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useRouter } from 'vue-router'
import { SUGESTOES_AST, useAst, type EscopoBriefing, type ItemRadar } from '@/composables/useAst'
import { useToast } from '@/composables/useToast'
import UiMenu from '@/components/ui/UiMenu.vue'
import { ATALHOS_REAGENDAR, concluirAtividadeId, novaData, reagendarAtividade, rotuloData, type AtalhoReagendar } from '@/composables/reagendarAtividade'
import { useAuthStore } from '@/stores/auth'

const router = useRouter()
const ast = useAst()
const auth = useAuthStore()

const saudacao = computed(() => {
  const h = new Date().getHours()
  const primeiro = (auth.nome ?? '').split(' ')[0]
  return `${h < 12 ? 'Bom dia' : h < 18 ? 'Boa tarde' : 'Boa noite'}${primeiro ? ', ' + primeiro : ''}`
})
const c = computed(() => ast.briefing.value?.contagens)
const moeda = (v: number) => v.toLocaleString('pt-BR', { style: 'currency', currency: 'BRL', maximumFractionDigits: 0 })
const icone: Record<string, string> = {
  atividade_atrasada: 'mdi-alarm-light-outline', atividade_hoje: 'mdi-calendar-today',
  proposta_vencendo: 'mdi-file-clock-outline', negocio_risco: 'mdi-alert-outline',
}

function trocar(e: EscopoBriefing) { ast.carregarBriefing(e) }

// ---- ações no radar: concluir e reagendar sem sair do Resumo ----
const emit = defineEmits<{ 'atividade-alterada': [] }>()
const toast = useToast()
const ocupado = ref<number | null>(null)
async function acaoAtividade(r: ItemRadar, fn: () => Promise<void>, mensagem: string) {
  if (!r.atividadeId) return
  ocupado.value = r.atividadeId
  try {
    await fn()
    toast.success(mensagem)
    emit('atividade-alterada')
    await ast.carregarBriefing()
  } catch (e) {
    toast.error(e instanceof Error ? e.message : 'Não foi possível alterar a atividade.')
  } finally {
    ocupado.value = null
  }
}
const concluirRadar = (r: ItemRadar) => acaoAtividade(r, () => concluirAtividadeId(r.atividadeId!), 'Atividade concluída.')
function reagendarRadar(r: ItemRadar, atalho: AtalhoReagendar) {
  const d = novaData(atalho, r.quando)
  return acaoAtividade(r, () => reagendarAtividade(r.atividadeId!, d), `Atividade reagendada para ${rotuloData(d)}.`)
}
const plural = (n: number | undefined, um: string, varios: string) => `${n ?? 0} ${(n ?? 0) === 1 ? um : varios}`
onMounted(() => { ast.carregarStatus(); ast.carregarBriefing(ast.briefingEscopo.value) })
</script>

<template>
  <section class="bd">
    <header class="bd-cab">
      <div>
        <h1>{{ saudacao }}</h1>
        <p>Briefing do dia do <strong>Ast</strong>, montado com os dados do sistema.</p>
      </div>
      <div class="bd-seg" role="group" aria-label="Recorte do briefing">
        <button v-for="o in ([['meus', 'Meus'], ['equipe', 'Minha equipe'], ['todos', 'Todos']] as const)" :key="o[0]" type="button"
          :class="{ on: ast.briefingEscopo.value === o[0] }" @click="trocar(o[0])">{{ o[1] }}</button>
      </div>
    </header>

    <p v-if="ast.erroBriefing.value" class="bd-erro">{{ ast.erroBriefing.value }}</p>
    <div v-else-if="ast.carregandoBriefing.value && !ast.briefing.value" class="bd-sk"></div>
    <template v-else-if="ast.briefing.value">
      <div class="bd-grade">
        <div class="bd-card bd-ast">
          <p class="bd-rot"><i class="mdi mdi-creation"></i> Ast</p>
          <ul><li v-for="f in ast.briefing.value.frases" :key="f">{{ f }}</li></ul>
          <div class="bd-sug">
            <button v-for="s in SUGESTOES_AST.slice(0, 3)" :key="s" type="button" @click="ast.perguntar(s)">{{ s }}</button>
          </div>
        </div>
        <div class="bd-kpis">
          <div class="bd-kpi"><span>Negócios abertos</span><strong>{{ c?.negociosAbertos }}</strong><small>{{ moeda(c?.valorAberto ?? 0) }}</small></div>
          <div class="bd-kpi"><span>Atividades hoje</span><strong>{{ c?.atividadesHoje }}</strong><small :class="{ ruim: c?.atividadesAtrasadas }">{{ plural(c?.atividadesAtrasadas, 'atrasada', 'atrasadas') }}</small></div>
          <div class="bd-kpi"><span>Propostas vencendo</span><strong>{{ c?.propostasVencendo }}</strong><small>próximos 7 dias</small></div>
          <div class="bd-kpi"><span>Em risco</span><strong :class="{ ruim: c?.negociosEmRisco }">{{ c?.negociosEmRisco }}</strong><small>saúde abaixo de 45%</small></div>
        </div>
      </div>

      <div class="bd-card">
        <p class="bd-rot">Radar do dia</p>
        <p v-if="!ast.briefing.value.radar.length" class="bd-vazio">Nada pendente no radar. Bom momento para prospectar.</p>
        <ul v-else class="bd-lista" aria-label="Radar do dia">
          <li v-for="(r, i) in ast.briefing.value.radar" :key="i" class="bd-radar" :class="r.nivel">
            <button type="button" class="bd-radar-abrir" @click="router.push(r.rota)">
              <i class="mdi" :class="icone[r.tipo] ?? 'mdi-circle-small'" aria-hidden="true"></i>
              <span><strong>{{ r.titulo }}</strong><small v-if="r.detalhe">{{ r.detalhe }}</small></span>
            </button>
            <div v-if="r.atividadeId" class="bd-radar-acoes">
              <button type="button" class="bd-acao" :disabled="ocupado !== null" :aria-label="`Concluir ${r.titulo}`" title="Concluir" @click="concluirRadar(r)">
                <i class="mdi mdi-check" aria-hidden="true"></i><span class="bd-acao-txt">Concluir</span>
              </button>
              <UiMenu v-slot="{ escolher }" rotulo="Reagendar" icone="mdi-calendar-arrow-right" :rotulo-acessivel="`Reagendar ${r.titulo}`">
                <button v-for="a in ATALHOS_REAGENDAR" :key="a.chave" type="button" role="menuitem" :disabled="ocupado !== null"
                  @click="escolher(() => reagendarRadar(r, a.chave))">{{ a.rotulo }} <small>({{ rotuloData(novaData(a.chave, r.quando)) }})</small></button>
              </UiMenu>
            </div>
          </li>
        </ul>
      </div>
    </template>
  </section>
</template>

<style scoped>
.bd { display: flex; flex-direction: column; gap: 12px; }
.bd-cab { display: flex; justify-content: space-between; align-items: flex-end; gap: 12px; flex-wrap: wrap; }
.bd-cab h1 { font-size: 22px; font-weight: 750; }
.bd-cab p { font-size: 13px; color: var(--text-secondary); }
.bd-seg { display: inline-flex; padding: 3px; border: 1px solid var(--border); border-radius: 10px; background: var(--bg-surface); }
.bd-seg button { height: 28px; padding: 0 12px; border: 0; border-radius: 7px; background: none; color: var(--text-secondary); font-size: 12.5px; cursor: pointer; }
.bd-seg button.on { background: var(--accent); color: var(--accent-contrast); font-weight: 600; }
.bd-erro { color: var(--danger); font-size: 13px; }
.bd-sk { height: 180px; border-radius: var(--raio); background: var(--bg-elevated); }
.bd-grade { display: grid; grid-template-columns: minmax(0, 1.3fr) minmax(0, 1fr); gap: 12px; }
.bd-card { background: var(--bg-surface); border: 1px solid var(--border); border-radius: var(--raio); padding: 14px; box-shadow: var(--sombra-card); }
.bd-rot { font-size: 11px; font-weight: 700; letter-spacing: .1em; text-transform: uppercase; color: var(--text-muted); margin-bottom: 8px; }
.bd-ast { border-left: 3px solid var(--accent); }
.bd-ast .bd-rot { color: var(--accent); }
.bd-ast ul { margin-left: 18px; display: flex; flex-direction: column; gap: 4px; font-size: 13.5px; }
.bd-sug { display: flex; flex-wrap: wrap; gap: 6px; margin-top: 12px; }
.bd-sug button { padding: 5px 10px; border: 1px solid var(--border); border-radius: 999px; background: var(--bg-surface); color: var(--accent); font-size: 12px; cursor: pointer; }
.bd-sug button:hover { border-color: var(--accent); }
.bd-kpis { display: grid; grid-template-columns: 1fr 1fr; gap: 10px; }
.bd-kpi { display: flex; flex-direction: column; background: var(--bg-surface); border: 1px solid var(--border); border-radius: var(--raio); padding: 12px; box-shadow: var(--sombra-card); }
.bd-kpi span { font-size: 11px; font-weight: 700; letter-spacing: .06em; text-transform: uppercase; color: var(--text-muted); }
.bd-kpi strong { font-size: 24px; font-weight: 800; margin-top: 2px; }
.bd-kpi small { font-size: 12px; color: var(--text-secondary); }
.ruim { color: var(--danger) !important; }
.bd-vazio { font-size: 13px; color: var(--text-muted); }
.bd-lista { list-style: none; margin: 0; padding: 0; display: flex; flex-direction: column; }
.bd-radar { display: flex; align-items: center; gap: 8px; border-radius: 8px; }
.bd-radar:hover { background: var(--bg-elevated); }
.bd-radar-abrir { flex: 1; min-width: 0; display: flex; align-items: center; gap: 10px; padding: 8px; border: 0; background: none; text-align: left; cursor: pointer; color: var(--text-primary); font-family: inherit; }
.bd-radar-acoes { display: flex; gap: 6px; padding-right: 6px; flex-shrink: 0; }
.bd-radar-acoes :deep(.ui-menu-botao), .bd-acao { padding: 5px 10px; font-size: 12px; }
.bd-acao { display: inline-flex; align-items: center; gap: 4px; border-radius: 6px; border: 1px solid var(--border); background: var(--bg-surface); color: var(--text-primary); cursor: pointer; font-family: inherit; }
.bd-acao:hover:not(:disabled) { border-color: var(--success, #22c55e); color: var(--success, #22c55e); }
.bd-acao:disabled { opacity: .5; cursor: default; }
.bd-radar-abrir > i { font-size: 18px; width: 30px; height: 30px; flex-shrink: 0; border-radius: 8px; display: inline-flex; align-items: center; justify-content: center; background: var(--accent-soft); color: var(--accent); }
.bd-radar.risco .bd-radar-abrir > i { background: var(--danger-soft); color: var(--danger); }
.bd-radar.atencao .bd-radar-abrir > i { background: var(--warn-soft); color: var(--warn); }
.bd-radar-abrir > span { display: flex; flex-direction: column; min-width: 0; font-size: 13px; }
.bd-radar-abrir small { color: var(--text-muted); font-size: 12px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
@media (max-width: 900px) { .bd-grade { grid-template-columns: 1fr; } }
/* Celular: ações em ícone, abaixo do texto quando não cabem. */
@media (max-width: 640px) {
  .bd-radar { flex-wrap: wrap; }
  .bd-radar-acoes { padding: 0 8px 8px 48px; }
  .bd-acao-txt { display: none; }
  .bd-kpi strong { font-size: 20px; }
}
</style>
