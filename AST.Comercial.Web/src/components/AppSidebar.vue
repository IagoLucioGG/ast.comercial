<script setup lang="ts">
import { localeConta } from '@/composables/formatosRegionais'
import { computed, onMounted, ref } from 'vue'
import { useRoute } from 'vue-router'
import { usePermissoes, type ModuloSistema } from '@/composables/usePermissoes'
import { useAst } from '@/composables/useAst'
import { useAuthStore } from '@/stores/auth'
import { apiRequest, montarQuery, odataQuery } from '@/services/api'

const props = defineProps<{ collapsed: boolean; mobileAberta: boolean }>()
const emit = defineEmits<{ toggle: []; navegou: [] }>()

const route = useRoute()
const auth = useAuthStore()
const ast = useAst()
const { pode, administrador, moduloAtivo } = usePermissoes()

// entidade: chave do catálogo de permissões (o item some sem permissão de Ver). somenteAdmin: só Administrador.
// modulo: módulo do sistema do item sem entidade no catálogo (some com o módulo desligado na empresa ou no perfil).
interface ItemMenu { icon: string; label: string; to: string; entidade?: string; modulo?: ModuloSistema; somenteAdmin?: boolean; contador?: 'negocios' | 'propostas' | 'atrasadas' }

const grupos: { titulo: string; itens: ItemMenu[] }[] = [
  {
    titulo: 'Operação',
    itens: [
      { icon: 'mdi-view-grid-outline', label: 'Resumo', to: '/' },
      { icon: 'mdi-briefcase-outline', label: 'Negócios', to: '/negocios', entidade: 'Negocio', contador: 'negocios' },
      { icon: 'mdi-account-group-outline', label: 'Clientes', to: '/clientes', entidade: 'Cliente' },
      { icon: 'mdi-card-account-details-outline', label: 'Contatos', to: '/contatos', entidade: 'PessoaContato' },
      { icon: 'mdi-file-document-outline', label: 'Propostas', to: '/propostas', entidade: 'Proposta', contador: 'propostas' },
      { icon: 'mdi-calendar-check-outline', label: 'Atividades', to: '/atividades', entidade: 'Atividade', contador: 'atrasadas' },
      { icon: 'mdi-cart-outline', label: 'Pedidos', to: '/pedidos', entidade: 'Pedido' },
      { icon: 'mdi-package-variant-closed', label: 'Produtos', to: '/produtos', entidade: 'Produto' },
    ],
  },
  {
    titulo: 'Gestão',
    itens: [
      { icon: 'mdi-check-decagram-outline', label: 'Aprovações', to: '/aprovacoes', modulo: 'aprovacoes' },
      { icon: 'mdi-bullseye-arrow', label: 'Metas', to: '/metas', entidade: 'Meta' },
      { icon: 'mdi-chart-box-outline', label: 'Relatórios', to: '/relatorios', entidade: 'PainelRelatorio' },
      { icon: 'mdi-cog-outline', label: 'Configurações', to: '/admin', somenteAdmin: true },
    ],
  },
]

const gruposVisiveis = computed(() => grupos
  .map((g) => ({ ...g, itens: g.itens.filter((i) => (i.somenteAdmin ? administrador.value : (!i.entidade || pode(i.entidade, 'ver')) && (!i.modulo || moduloAtivo(i.modulo)))) }))
  .filter((g) => g.itens.length))

function ativo(to: string) {
  if (to === '/') return route.path === '/'
  return route.path.startsWith(to)
}

// ---- contadores ----
const negociosAbertos = ref<number | null>(null)
const contador = (c?: ItemMenu['contador']): number | null => {
  if (c === 'negocios') return negociosAbertos.value
  if (c === 'propostas') return ast.briefing.value?.contagens.propostasVencendo || null
  return null
}
const temAtrasadas = computed(() => (ast.briefing.value?.contagens.atividadesAtrasadas ?? 0) > 0)

async function carregarContadores() {
  if (!pode('Negocio', 'ver')) return
  try {
    const r = await odataQuery<unknown>(`Negocios${montarQuery({ $filter: 'FechadoEm eq null', $count: true, $top: 0 })}`)
    negociosAbertos.value = r['@odata.count'] ?? null
  } catch { negociosAbertos.value = null }
}

// ---- meta do mês ----
interface Meta {
  nome: string; metrica: string; alvo: number; realizado: number; percentual: number; noRitmo: boolean
  usuarioId: number | null; moedaId?: number | null; moedaSimbolo?: string | null; escopo?: 'usuario' | 'equipe' | 'empresa'; equipeNome?: string | null
}
const meta = ref<Meta | null>(null)
const metaCarregada = ref(false)
async function carregarMeta() {
  if (!pode('Meta', 'ver')) { metaCarregada.value = true; return }
  try {
    const lista = await apiRequest<Meta[]>('GET', '/api/metas/progresso')
    const eu = auth.usuario?.usuarioId
    // Nunca a meta pessoal de outra pessoa: a minha, senão a da equipe, senão a da empresa (de valor antes das outras).
    const escopoDe = (m: Meta) => m.escopo ?? (m.usuarioId !== null ? 'usuario' : 'empresa')
    const candidatas = lista.filter((m) => escopoDe(m) !== 'usuario' || m.usuarioId === eu)
    const ordem = (m: Meta) => ({ usuario: 0, equipe: 1, empresa: 2 })[escopoDe(m)] * 2 + (m.metrica === 'ValorGanho' ? 0 : 1)
    meta.value = [...candidatas].sort((a, b) => ordem(a) - ordem(b))[0] ?? null
  } catch { meta.value = null }
  finally { metaCarregada.value = true }
}
const ehValor = computed(() => meta.value?.metrica === 'ValorGanho' || (meta.value?.metrica === 'Personalizada' && meta.value.moedaId != null))
function fmt(v: number) {
  if (!ehValor.value) return v.toLocaleString(localeConta())
  return v.toLocaleString(localeConta(), { style: 'currency', currency: 'BRL', maximumFractionDigits: 0 })
}
function fmtCurto(v: number) {
  if (!ehValor.value) return v.toLocaleString(localeConta())
  return v >= 1000 ? `R$ ${(v / 1000).toLocaleString(localeConta(), { maximumFractionDigits: 0 })} mil` : fmt(v)
}
const faltam = computed(() => (meta.value ? Math.max(0, meta.value.alvo - meta.value.realizado) : 0))
/** De quem é a meta mostrada: título do cartão, frase do ritmo e o filtro da tela Metas. */
const escopoMeta = computed(() => meta.value?.escopo ?? (meta.value?.usuarioId != null ? 'usuario' : 'empresa'))
const tituloMeta = computed(() => {
  if (!meta.value) return 'Meta do mês'
  if (escopoMeta.value === 'usuario') return 'Sua meta do mês'
  if (escopoMeta.value === 'equipe') return meta.value.equipeNome ? `Meta da equipe ${meta.value.equipeNome}` : 'Meta da equipe'
  return 'Meta da empresa'
})
const rotaMeta = computed(() => ({ path: '/metas', query: { escopo: ({ usuario: 'minhas', equipe: 'equipe', empresa: 'empresa' } as const)[escopoMeta.value] } }))

const clientes = computed(() => ast.briefing.value?.clientes ?? [])
function iniciais(nome: string) {
  const p = nome.replace(/^\s*(\[[^\]]*\]\s*)+/, '').trim().split(/\s+/)
  return ((p[0]?.[0] ?? '') + (p.length > 1 ? p[p.length - 1]![0] : '')).toUpperCase() || '?'
}

onMounted(() => {
  carregarContadores()
  carregarMeta()
  if (!ast.briefing.value && !ast.carregandoBriefing.value && ast.moduloAtivo.value) ast.carregarBriefing()
})
</script>

<template>
  <aside class="sb" :class="{ recolhida: collapsed && !mobileAberta, aberta: mobileAberta }" aria-label="Menu principal">
    <nav class="sb-nav">
      <div v-for="g in gruposVisiveis" :key="g.titulo" class="sb-grupo">
        <p class="sb-grupo-tit">{{ g.titulo }}</p>
        <router-link
          v-for="item in g.itens" :key="item.to" :to="item.to" class="sb-item" :class="{ ativo: ativo(item.to) }"
          :title="props.collapsed ? item.label : undefined" @click="emit('navegou')"
        >
          <i class="mdi" :class="item.icon" aria-hidden="true"></i>
          <span class="sb-rotulo">{{ item.label }}</span>
          <span v-if="contador(item.contador)" class="sb-cont">{{ contador(item.contador) }}</span>
          <span v-else-if="item.contador === 'atrasadas' && temAtrasadas" class="sb-ponto" title="Há atividades atrasadas"></span>
        </router-link>
      </div>
    </nav>

    <section v-if="metaCarregada && pode('Meta', 'ver')" class="sb-card sb-meta" aria-label="Meta do mês">
      <p class="sb-card-tit"><router-link :to="rotaMeta" class="sb-meta-link" @click="emit('navegou')">{{ tituloMeta }}</router-link></p>
      <template v-if="meta">
        <div class="sb-meta-valores">
          <strong>{{ fmt(meta.realizado) }}</strong>
          <span>de {{ fmtCurto(meta.alvo) }}</span>
        </div>
        <div class="sb-barra" role="progressbar" :aria-valuenow="Math.round(meta.percentual)" aria-valuemin="0" aria-valuemax="100">
          <span :style="{ width: Math.min(100, meta.percentual) + '%' }"></span>
        </div>
        <p class="sb-meta-txt">
          <template v-if="faltam > 0">Faltam <strong>{{ fmt(faltam) }}</strong>. {{ meta.noRitmo ? (escopoMeta === 'usuario' ? 'No ritmo atual, você bate a meta.' : 'No ritmo atual, a meta é batida.') : 'Abaixo do ritmo para bater a meta.' }}</template>
          <template v-else><strong>Meta batida</strong> ({{ Math.round(meta.percentual) }}%).</template>
        </p>
      </template>
      <p v-else class="sb-meta-txt">Nenhuma meta para este mês. <router-link to="/metas">Definir meta</router-link></p>
    </section>

    <section v-if="clientes.length" class="sb-card sb-clientes" aria-label="Clientes em destaque">
      <p class="sb-card-tit">Clientes em destaque</p>
      <router-link v-for="c in clientes" :key="c.clienteId" :to="`/clientes/${c.clienteId}`" class="sb-cli" @click="emit('navegou')">
        <span class="sb-cli-av">{{ iniciais(c.nome) }}</span>
        <span class="sb-cli-txt"><strong>{{ c.nome }}</strong><small>{{ c.resumo }}</small></span>
        <span class="sb-cli-nota" :title="`Saúde média ${c.saude}%`">{{ c.saude }}</span>
      </router-link>
    </section>

    <button class="sb-recolher" type="button" @click="emit('toggle')">
      <i class="mdi" :class="collapsed && !mobileAberta ? 'mdi-chevron-right' : 'mdi-chevron-left'" aria-hidden="true"></i>
      <span class="sb-rotulo">Recolher menu</span>
    </button>
  </aside>
</template>

<style scoped>
.sb {
  position: sticky; top: var(--header-h); align-self: flex-start; flex-shrink: 0;
  width: 236px; height: calc(100vh - var(--header-h)); height: calc(100dvh - var(--header-h));
  display: flex; flex-direction: column; gap: 12px; padding: 14px 12px 12px;
  background: var(--sidebar-bg); color: var(--sidebar-text); overflow-y: auto; scrollbar-width: none;
  transition: width .18s ease;
}
.sb::-webkit-scrollbar { display: none; }
.sb-nav { display: flex; flex-direction: column; gap: 10px; }
.sb-grupo { display: flex; flex-direction: column; gap: 2px; }
.sb-grupo-tit { padding: 0 10px 4px; font-size: 10.5px; font-weight: 700; letter-spacing: .12em; text-transform: uppercase; color: var(--sidebar-muted); }
.sb-item { position: relative; display: flex; align-items: center; gap: 10px; height: 36px; padding: 0 10px; border-radius: 8px; color: var(--sidebar-text); text-decoration: none; font-size: 13.5px; font-weight: 500; }
.sb-item .mdi { font-size: 19px; width: 20px; text-align: center; opacity: .9; }
.sb-item:hover { background: rgba(255, 255, 255, .07); color: #fff; }
.sb-item.ativo { background: var(--sidebar-ativo); color: #fff; font-weight: 600; }
.sb-cont { margin-left: auto; min-width: 22px; padding: 0 7px; height: 20px; border-radius: 999px; background: rgba(255, 255, 255, .14); color: #fff; font-size: 11px; font-weight: 700; display: inline-flex; align-items: center; justify-content: center; }
.sb-item.ativo .sb-cont { background: rgba(255, 255, 255, .25); }
.sb-ponto { margin-left: auto; width: 8px; height: 8px; border-radius: 50%; background: #f87171; }
.sb-card { background: var(--sidebar-card); border: 1px solid var(--sidebar-borda); border-radius: var(--raio); padding: 12px; }
.sb-card-tit { font-size: 10.5px; font-weight: 700; letter-spacing: .12em; text-transform: uppercase; color: var(--sidebar-muted); margin-bottom: 8px; }
.sb-meta-link { color: inherit; text-decoration: none; }
.sb-meta-link:hover, .sb-meta-link:focus-visible { text-decoration: underline; }
.sb-meta-valores { display: flex; align-items: baseline; justify-content: space-between; gap: 6px; }
.sb-meta-valores strong { font-size: 17px; font-weight: 800; color: #fff; }
.sb-meta-valores span { font-size: 11px; color: var(--sidebar-muted); white-space: nowrap; }
.sb-barra { height: 6px; border-radius: 999px; background: rgba(255, 255, 255, .12); overflow: hidden; margin: 8px 0; }
.sb-barra span { display: block; height: 100%; border-radius: 999px; background: #5b8cff; }
.sb-meta-txt { font-size: 12px; line-height: 1.45; color: var(--sidebar-text); }
.sb-meta-txt strong { color: #fff; }
.sb-meta-txt a { color: #8fb0ff; }
.sb-clientes { display: flex; flex-direction: column; gap: 4px; }
.sb-cli { display: flex; align-items: center; gap: 9px; padding: 6px 4px; border-radius: 8px; text-decoration: none; color: var(--sidebar-text); }
.sb-cli:hover { background: rgba(255, 255, 255, .06); }
.sb-cli-av { width: 30px; height: 30px; flex-shrink: 0; border-radius: 8px; background: rgba(255, 255, 255, .1); color: #fff; font-size: 11px; font-weight: 700; display: inline-flex; align-items: center; justify-content: center; }
.sb-cli-txt { flex: 1; min-width: 0; display: flex; flex-direction: column; line-height: 1.25; }
.sb-cli-txt strong { font-size: 12.5px; color: #fff; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.sb-cli-txt small { font-size: 11px; color: var(--sidebar-muted); overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.sb-cli-nota { font-size: 13px; font-weight: 800; color: #fff; }
.sb-recolher { margin-top: auto; display: flex; align-items: center; gap: 8px; height: 36px; padding: 0 12px; border: 1px solid var(--sidebar-borda); border-radius: 8px; background: transparent; color: var(--sidebar-text); font-size: 13px; cursor: pointer; flex-shrink: 0; }
.sb-recolher:hover { background: rgba(255, 255, 255, .06); color: #fff; }

/* Recolhida: só ícones */
.sb.recolhida { width: 68px; padding-left: 10px; padding-right: 10px; }
.sb.recolhida .sb-rotulo, .sb.recolhida .sb-grupo-tit, .sb.recolhida .sb-card, .sb.recolhida .sb-cont { display: none; }
.sb.recolhida .sb-item, .sb.recolhida .sb-recolher { justify-content: center; padding: 0; }
.sb.recolhida .sb-ponto { position: absolute; top: 6px; right: 10px; }

@media (max-height: 760px) { .sb-clientes { display: none; } }

/* Celular: vira gaveta sobre o conteúdo */
@media (max-width: 900px) {
  .sb { position: fixed; top: var(--header-h); left: 0; z-index: 60; width: 260px; transform: translateX(-100%); transition: transform .2s ease; box-shadow: var(--sombra-flutuante); }
  .sb.aberta { transform: translateX(0); }
  .sb-recolher { display: none; }
}
</style>
