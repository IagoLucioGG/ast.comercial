<script setup lang="ts">
import { computed, nextTick, onBeforeUnmount, ref } from 'vue'
import { useFunisStore, type EtapaItem } from '@/stores/funis'
import { formatarData, formatarValor, iniciais } from '@/composables/useFunilFormato'
import { cardPadrao, idDoCampoCard } from '@/composables/camposCard'
import type { CardNegocio } from '@/composables/useFunilKanban'
import type { IndicadorNegocio } from '@/composables/useIndicadoresNegocio'
import { corEtiqueta } from '@/composables/useIndicadoresNegocio'
import { usePermissoes } from '@/composables/usePermissoes'
import { estiloAcao, textosFunil } from '@/composables/textosFunil'

/** Progresso do checklist da etapa atual do negócio (mantido para compatibilidade). */
export interface ProgressoChecklist { total: number; concluidos: number; obrigatoriosPendentes: number }

/** Campos do card configurados no funil: chaves em ordem, nomes e valores dos campos personalizados. Sem chaves = card padrão. */
export interface CamposDoCard { chaves: string[]; nomes: Record<number, string>; valores: Record<number, Record<number, string>> }

const props = defineProps<{
  card: CardNegocio; etapas: EtapaItem[]; arrastando?: boolean; indicador?: IndicadorNegocio | null; ganho?: boolean
  /** Atualização de outra pessoa depois da última abertura (funil com "Destacar negócios com atualização não lida"). */
  naoLido?: boolean
  camposDoCard?: CamposDoCard
}>()
const emit = defineEmits<{
  abrir: [id: number]
  mover: [id: number, etapaId: number]
  ganhar: [id: number]
  perder: [id: number]
  reabrir: [id: number]
  dragstart: [id: number, ev: DragEvent]
  dragend: []
}>()

const store = useFunisStore()
const { pode } = usePermissoes()
const permissaoGanharPerder = computed(() => pode('Negocio', 'ganharPerder'))
/** Funil do negócio (pela etapa do cartão): ele pode desligar "ganhar" e "perder". */
const funil = computed(() => store.funis.find((f) => f.etapas.some((e) => e.id === props.card.etapaId)))
const textos = computed(() => textosFunil(funil.value))
const podeGanhar = computed(() => permissaoGanharPerder.value && funil.value?.podeGanhar !== false)
const podePerder = computed(() => permissaoGanharPerder.value && funil.value?.podePerder !== false)
const podeReabrir = computed(() => pode('Negocio', 'reabrir'))
const valorTxt = computed(() => formatarValor(props.card.valor, store.moedaDe(props.card.moedaId)))
const outrasEtapas = computed(() => props.etapas.filter((e) => e.id !== props.card.etapaId))
/** Negócio fechado (ganho/perdido): cartão somente leitura, sem arrastar nem mover. */
const fechado = computed(() => !!props.card.fechadoEm)
const statusInfo = computed(() => store.status.find((s) => s.id === props.card.statusId))
const respIniciais = computed(() => iniciais(props.card.responsavelNome))

const saude = computed(() => props.indicador?.saude ?? null)
const nivel = computed(() => (props.indicador?.nivel ?? 'Bom').toLowerCase())
const parado = computed(() => props.indicador?.motivos.some((m) => m.startsWith('Parado')) ?? false)
const dias = computed(() => props.indicador?.diasParado ?? null)
const etiquetas = computed(() => props.indicador?.etiquetas ?? [])
const selo = computed(() => {
  if (fechado.value) {
    const tipo = statusInfo.value?.tipoBase
    return { texto: statusInfo.value?.nome ?? (props.ganho ? 'Ganho' : 'Fechado'), classe: tipo === 2 ? 'perdido' : 'ganho' }
  }
  if (dias.value === null) return null
  const d = dias.value
  const tempo = d === 1 ? '1 dia' : `${d} dias`
  return { texto: `${d}d`, classe: parado.value ? 'parado' : '', dica: `${tempo} sem movimentação${parado.value ? ' (parado)' : ''}` }
})
/** "N dias na etapa" e o aviso de prazo vencido (só em negócio aberto). */
const naEtapa = computed(() => {
  const i = props.indicador
  if (fechado.value || !i || i.diasNaEtapa === undefined) return null
  const d = i.diasNaEtapa
  return { texto: d === 0 ? 'Entrou hoje na etapa' : `${d === 1 ? '1 dia' : `${d} dias`} na etapa`, vencido: i.prazoEtapaVencido === true, prazo: i.prazoEtapaDias ?? null }
})
const padrao = computed(() => cardPadrao(props.camposDoCard?.chaves))
const previsao = computed(() => formatarData(props.card.previsaoFechamento))
const criadoEm = computed(() => formatarData(props.card.criadoEm))
const proxima = computed(() => props.indicador?.proximaAtividade ?? null)
/** Valor de um campo personalizado do card (vazio = não mostra). */
function valorCampo(chave: string): string {
  const id = idDoCampoCard(chave)
  return id === null ? '' : (props.camposDoCard?.valores[props.card.id]?.[id] ?? '')
}
const nomeCampo = (chave: string) => props.camposDoCard?.nomes[idDoCampoCard(chave) ?? 0] ?? ''
const titulo = computed(() => {
  const partes = [props.card.titulo]
  if (props.card.clienteNome) partes.push(props.card.clienteNome)
  if (props.card.responsavelNome) partes.push(`Responsável: ${props.card.responsavelNome}`)
  if (saude.value !== null) partes.push(`Saúde ${saude.value}%`)
  return partes.join(' · ')
})

// ---- menu de ações (também é a alternativa ao arrastar no celular e no teclado) ----
const aberto = ref(false)
const botao = ref<HTMLButtonElement | null>(null)
const menu = ref<HTMLElement | null>(null)
const pos = ref({ top: 0, left: 0 })

function itensMenu(): HTMLButtonElement[] {
  return [...(menu.value?.querySelectorAll<HTMLButtonElement>('button[role="menuitem"]') ?? [])]
}

async function abrirMenu() {
  const r = botao.value?.getBoundingClientRect()
  if (r) {
    const largura = 220
    pos.value = {
      top: Math.min(r.bottom + 4, window.innerHeight - 260),
      left: Math.max(8, Math.min(r.right - largura, window.innerWidth - largura - 8)),
    }
  }
  aberto.value = true
  document.addEventListener('mousedown', foraDoMenu)
  await nextTick()
  itensMenu()[0]?.focus()
}

function fecharMenu(devolverFoco = true) {
  aberto.value = false
  document.removeEventListener('mousedown', foraDoMenu)
  if (devolverFoco) botao.value?.focus()
}

function foraDoMenu(e: MouseEvent) {
  const alvo = e.target as Node
  if (menu.value?.contains(alvo) || botao.value?.contains(alvo)) return
  fecharMenu(false)
}

function teclado(e: KeyboardEvent) {
  if (e.key === 'Escape') { e.preventDefault(); e.stopPropagation(); fecharMenu(); return }
  if (e.key === 'Tab') { e.preventDefault(); fecharMenu(); return }
  const itens = itensMenu()
  if (!itens.length) return
  const i = itens.indexOf(document.activeElement as HTMLButtonElement)
  let prox = -1
  if (e.key === 'ArrowDown') prox = (i + 1) % itens.length
  else if (e.key === 'ArrowUp') prox = (i - 1 + itens.length) % itens.length
  else if (e.key === 'Home') prox = 0
  else if (e.key === 'End') prox = itens.length - 1
  if (prox < 0) return
  e.preventDefault()
  itens[prox]?.focus()
}

function escolher(fn: () => void) { fecharMenu(false); fn() }

onBeforeUnmount(() => document.removeEventListener('mousedown', foraDoMenu))
</script>

<template>
  <article
    class="nc" :class="{ arrastando, fechado, ganho }" :draggable="!fechado" :title="titulo"
    @dragstart="emit('dragstart', card.id, $event)" @dragend="emit('dragend')" @click="emit('abrir', card.id)"
  >
    <div class="nc-l1">
      <span v-if="naoLido" class="nc-novo" title="Atualização não lida" role="img" aria-label="Atualização não lida"></span>
      <button class="nc-titulo" type="button" @click.stop="emit('abrir', card.id)">{{ card.titulo }}</button>
      <span v-if="selo" class="nc-selo" :class="selo.classe" :title="'dica' in selo ? selo.dica : undefined">{{ selo.texto }}</span>
      <button
        ref="botao" class="nc-menu-btn" type="button" aria-haspopup="menu" :aria-expanded="aberto"
        :aria-label="`Ações ${textos.feminino ? 'da' : 'do'} ${textos.singularMin} ${card.titulo}`" @click.stop="aberto ? fecharMenu() : abrirMenu()"
      ><i class="mdi mdi-dots-vertical" aria-hidden="true"></i></button>
    </div>
    <template v-if="padrao">
      <p v-if="card.clienteNome" class="nc-cliente">{{ card.clienteNome }}</p>
      <div class="nc-l3">
        <span v-if="card.responsavelNome" class="av-iniciais nc-av" :aria-label="`Responsável: ${card.responsavelNome}`">{{ respIniciais }}</span>
        <span v-if="saude !== null" class="nc-saude" :class="nivel" :aria-label="`Saúde ${saude}%`"><i></i>{{ saude }}%</span>
        <span class="nc-valor">{{ valorTxt }}</span>
      </div>
      <p v-if="naEtapa" class="nc-etapa" :class="{ vencido: naEtapa.vencido }" :title="naEtapa.prazo ? `Prazo da etapa: ${naEtapa.prazo} dias` : undefined">
        <i class="mdi" :class="naEtapa.vencido ? 'mdi-clock-alert-outline' : 'mdi-clock-outline'" aria-hidden="true"></i>
        {{ naEtapa.texto }}<template v-if="naEtapa.vencido"> · Prazo da etapa vencido</template>
      </p>
      <div v-if="etiquetas.length" class="nc-etq">
        <span v-for="e in etiquetas.slice(0, 3)" :key="e.id" class="nc-tag" :style="corEtiqueta(e.cor)">{{ e.nome }}</span>
        <span v-if="etiquetas.length > 3" class="nc-tag">+{{ etiquetas.length - 3 }}</span>
      </div>
    </template>
    <!-- Card configurado no funil: os campos escolhidos, na ordem escolhida. -->
    <div v-else class="nc-campos">
      <template v-for="chave in camposDoCard?.chaves" :key="chave">
        <p v-if="chave === 'cliente' && card.clienteNome" class="nc-cliente">{{ card.clienteNome }}</p>
        <p v-else-if="chave === 'responsavel' && card.responsavelNome" class="nc-campo">
          <span class="av-iniciais nc-av" aria-hidden="true">{{ respIniciais }}</span> {{ card.responsavelNome }}
        </p>
        <p v-else-if="chave === 'saude' && saude !== null" class="nc-campo">
          <span class="nc-saude" :class="nivel"><i></i>Saúde {{ saude }}%</span>
        </p>
        <p v-else-if="chave === 'valor'" class="nc-campo"><span class="nc-valor nc-valor-linha">{{ valorTxt }}</span></p>
        <p v-else-if="chave === 'diasEtapa' && naEtapa" class="nc-etapa" :class="{ vencido: naEtapa.vencido }" :title="naEtapa.prazo ? `Prazo da etapa: ${naEtapa.prazo} dias` : undefined">
          <i class="mdi" :class="naEtapa.vencido ? 'mdi-clock-alert-outline' : 'mdi-clock-outline'" aria-hidden="true"></i>
          {{ naEtapa.texto }}<template v-if="naEtapa.vencido"> · Prazo da etapa vencido</template>
        </p>
        <div v-else-if="chave === 'etiquetas' && etiquetas.length" class="nc-etq">
          <span v-for="e in etiquetas.slice(0, 3)" :key="e.id" class="nc-tag" :style="corEtiqueta(e.cor)">{{ e.nome }}</span>
          <span v-if="etiquetas.length > 3" class="nc-tag">+{{ etiquetas.length - 3 }}</span>
        </div>
        <p v-else-if="chave === 'previsao' && previsao" class="nc-campo"><i class="mdi mdi-calendar-outline" aria-hidden="true"></i> Previsão: {{ previsao }}</p>
        <p v-else-if="chave === 'criadoEm' && criadoEm" class="nc-campo"><i class="mdi mdi-calendar-plus" aria-hidden="true"></i> Criado em {{ criadoEm }}</p>
        <p v-else-if="chave === 'proximaAtividade' && proxima" class="nc-campo" :title="proxima.titulo">
          <i class="mdi mdi-calendar-check-outline" aria-hidden="true"></i> {{ proxima.titulo }}<template v-if="proxima.dataVencimento"> · {{ formatarData(proxima.dataVencimento) }}</template>
        </p>
        <p v-else-if="valorCampo(chave)" class="nc-campo" :title="`${nomeCampo(chave)}: ${valorCampo(chave)}`">
          <span class="nc-campo-rotulo">{{ nomeCampo(chave) }}:</span> {{ valorCampo(chave) }}
        </p>
      </template>
    </div>

    <Teleport to="body">
      <div v-if="aberto" ref="menu" class="nc-menu" role="menu" :aria-label="`Ações ${textos.feminino ? 'da' : 'do'} ${textos.singularMin} ${card.titulo}`" :style="{ top: pos.top + 'px', left: pos.left + 'px' }" @keydown="teclado" @click.stop>
        <template v-if="!fechado">
          <p class="nc-menu-rotulo" aria-hidden="true">Mover para…</p>
          <button v-for="e in outrasEtapas" :key="e.id" class="nc-item" type="button" role="menuitem" @click="escolher(() => emit('mover', card.id, e.id))">
            <i class="mdi mdi-arrow-right-thin" aria-hidden="true"></i> {{ e.nome }}
          </button>
          <p v-if="!outrasEtapas.length" class="nc-menu-vazio">Sem outras etapas</p>
          <template v-if="podeGanhar || podePerder">
            <hr />
            <button v-if="podeGanhar" class="nc-item nc-ganhar" :style="estiloAcao(textos.corGanhar, 'texto')" type="button" role="menuitem" @click="escolher(() => emit('ganhar', card.id))">
              <i class="mdi mdi-trophy-outline" aria-hidden="true"></i> {{ textos.ganhar }}
            </button>
            <button v-if="podePerder" class="nc-item nc-perder" :style="estiloAcao(textos.corPerder, 'texto')" type="button" role="menuitem" @click="escolher(() => emit('perder', card.id))">
              <i class="mdi mdi-close-circle-outline" aria-hidden="true"></i> {{ textos.perder }}
            </button>
          </template>
        </template>
        <button v-else-if="podeReabrir" class="nc-item" type="button" role="menuitem" @click="escolher(() => emit('reabrir', card.id))">
          <i class="mdi mdi-restore" aria-hidden="true"></i> Reabrir
        </button>
        <p v-else class="nc-menu-vazio">Seu perfil não pode reabrir {{ textos.pluralMin }}.</p>
      </div>
    </Teleport>
  </article>
</template>

<style scoped>
.nc { background: var(--bg-surface); border: 1px solid var(--border); border-radius: 8px; padding: 8px 10px 9px; cursor: grab; box-shadow: var(--sombra-card); transition: border-color .12s, box-shadow .12s; }
.nc:hover { border-color: var(--border-forte); box-shadow: 0 2px 8px rgba(16, 24, 40, .08); }
.nc:active { cursor: grabbing; }
.nc.arrastando { opacity: .4; }
.nc.fechado { cursor: pointer; }
.nc-l1 { display: flex; align-items: flex-start; gap: 6px; }
.nc-novo { flex-shrink: 0; width: 8px; height: 8px; margin-top: 5px; border-radius: 50%; background: var(--accent); }
.nc-campos { display: flex; flex-direction: column; gap: 4px; margin-top: 4px; }
.nc-campo { display: flex; align-items: center; gap: 4px; font-size: 11.5px; color: var(--text-secondary); overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.nc-campo-rotulo { color: var(--text-muted); }
.nc-valor-linha { margin-left: 0; }
.nc-titulo { flex: 1; min-width: 0; text-align: left; background: none; border: 0; padding: 0; color: var(--text-primary); font-size: 13px; font-weight: 650; line-height: 1.3; cursor: pointer; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.nc-titulo:hover { color: var(--accent); }
.nc-selo { flex-shrink: 0; padding: 1px 7px; border-radius: 6px; background: var(--bg-elevated); color: var(--text-secondary); font-size: 10.5px; font-weight: 700; line-height: 16px; }
.nc-selo.parado { background: var(--danger-soft); color: var(--danger); }
.nc-selo.ganho { background: var(--ok-soft); color: var(--ok); }
.nc-selo.perdido { background: var(--danger-soft); color: var(--danger); }
.nc-menu-btn { flex-shrink: 0; width: 20px; height: 18px; margin-right: -4px; border: 0; border-radius: 4px; background: none; color: var(--text-muted); font-size: 15px; cursor: pointer; display: flex; align-items: center; justify-content: center; opacity: 0; }
.nc:hover .nc-menu-btn, .nc-menu-btn:focus-visible, .nc-menu-btn[aria-expanded='true'] { opacity: 1; }
.nc-menu-btn:hover { background: var(--bg-elevated); color: var(--text-primary); }
@media (hover: none) { .nc-menu-btn { opacity: 1; } }
.nc-cliente { margin-top: 1px; font-size: 11.5px; color: var(--text-muted); overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.nc-l3 { display: flex; align-items: center; gap: 6px; margin-top: 7px; }
.nc-av { width: 20px; height: 20px; font-size: 8.5px; }
.nc-saude { display: inline-flex; align-items: center; gap: 4px; font-size: 11px; font-weight: 600; color: var(--text-secondary); }
.nc-saude i { width: 7px; height: 7px; border-radius: 50%; background: var(--ok); }
.nc-saude.atencao i { background: #e0a100; }
.nc-saude.risco i { background: var(--danger); }
.nc-valor { margin-left: auto; font-size: 13.5px; font-weight: 800; color: var(--text-primary); white-space: nowrap; }
.nc-etapa { display: flex; align-items: center; gap: 4px; margin-top: 6px; font-size: 11px; color: var(--text-muted); }
.nc-etapa.vencido { color: var(--danger); font-weight: 600; }
.nc-etq { display: flex; flex-wrap: wrap; gap: 4px; margin-top: 7px; }
.nc-tag { max-width: 100%; padding: 0 6px; border-radius: 4px; background: var(--bg-elevated); color: var(--text-secondary); font-size: 10.5px; font-weight: 600; line-height: 17px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.nc-menu { position: fixed; z-index: 3000; width: 220px; max-height: 300px; overflow-y: auto; padding: 6px; background: var(--bg-surface); border: 1px solid var(--border); border-radius: var(--raio); box-shadow: var(--sombra-flutuante); }
.nc-menu-rotulo { padding: 4px 8px; font-size: 10px; font-weight: 700; text-transform: uppercase; letter-spacing: .6px; color: var(--text-muted); }
.nc-menu-vazio { padding: 6px 8px; font-size: 12px; color: var(--text-muted); }
.nc-menu hr { border: 0; border-top: 1px solid var(--border); margin: 6px 0; }
.nc-item { width: 100%; display: flex; align-items: center; gap: 8px; text-align: left; padding: 7px 8px; border: 0; border-radius: 6px; background: none; color: var(--text-primary); font-size: 13px; cursor: pointer; }
.nc-item:hover, .nc-item:focus-visible { background: var(--bg-elevated); outline: none; }
.nc-ganhar { color: var(--ok); }
.nc-perder { color: var(--danger); }
</style>
