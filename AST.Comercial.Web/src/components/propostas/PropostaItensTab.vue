<script setup lang="ts">
import { localeConta } from '@/composables/formatosRegionais'
import { reactive, ref, watch } from 'vue'
import BuscaAssincrona, { type OpcaoBusca } from './BuscaAssincrona.vue'
import EscolhaPartesKit from '@/components/produtos/EscolhaPartesKit.vue'
import FiltrosProdutoCampos from '@/components/produtos/FiltrosProdutoCampos.vue'
import { carregarKit, exigeEscolha, partesDaProposta, partesPorItem, rotuloParte, type Kit, type ParteItem } from '@/composables/useKitProduto'
import { odataRequest } from '@/services/api'
import { useToast } from '@/composables/useToast'
import { buscarProdutos, type ItemProposta } from '@/composables/usePropostaApi'
import { totalLinha, formatarMoeda, arredondar, simboloMoeda } from '@/composables/usePropostaTotais'
import CampoMoeda from '@/components/detalhe/CampoMoeda.vue'

const props = defineProps<{
  propostaId: number
  moeda: string
  somenteLeitura?: boolean
}>()
const itens = defineModel<ItemProposta[]>({ required: true })
const emit = defineEmits<{ mudou: [] }>()

const toast = useToast()
const salvandoIds = ref<Set<number>>(new Set())
const adicionando = ref(false)
// Filtros dos campos marcados "Usar como filtro de produto" (campoId:valor) na busca de produtos
const filtrosCampo = ref<string[]>([])
const buscarComFiltros = (termo: string) => buscarProdutos(termo, filtrosCampo.value)
// Kits: partes escolhidas de cada item e a escolha em andamento (item novo a partir da linha em branco, ou troca de partes)
const partes = ref<Map<number, ParteItem[]>>(new Map())
const escolha = reactive<{ aberta: boolean; nome: string; kit: Kit | null; atuais: number[]; produtoId: number; item: ItemProposta | null; novo: boolean; salvando: boolean }>({
  aberta: false, nome: '', kit: null, atuais: [], produtoId: 0, item: null, novo: false, salvando: false,
})
async function carregarPartes() {
  try { partes.value = partesPorItem(await partesDaProposta(props.propostaId)) } catch { partes.value = new Map() }
}
watch(() => [props.propostaId, itens.value.length] as const, carregarPartes, { immediate: true })

function corpo(i: ItemProposta) {
  return {
    ProdutoId: i.ProdutoId ?? null,
    ProdutoNome: i.ProdutoNome ?? '',
    ProdutoCodigo: i.ProdutoCodigo ?? null,
    Quantidade: Number(i.Quantidade ?? 0),
    PrecoUnitario: arredondar(Number(i.PrecoUnitario ?? 0)),
    Desconto: Number(i.Desconto ?? 0),
    Total: totalLinha(i),
    Ordem: i.Ordem,
  }
}

async function adicionar() {
  adicionando.value = true
  try {
    const ordem = itens.value.reduce((m, i) => Math.max(m, i.Ordem), 0) + 1
    const criado = await odataRequest<ItemProposta>('POST', 'Propostas@Produtos', {
      PropostaId: props.propostaId,
      ProdutoNome: '',
      Quantidade: 1,
      PrecoUnitario: 0,
      Desconto: 0,
      Total: 0,
      Ordem: ordem,
    })
    itens.value = [...itens.value, { ...criado }]
    emit('mudou')
  } catch (e) {
    toast.error(e instanceof Error ? e.message : 'Não foi possível adicionar o item.')
  } finally {
    adicionando.value = false
  }
}

async function salvar(i: ItemProposta) {
  i.Total = totalLinha(i)
  salvandoIds.value.add(i.Id)
  try {
    await odataRequest('PATCH', `Propostas@Produtos(${i.Id})`, corpo(i))
    emit('mudou')
  } catch (e) {
    toast.error(e instanceof Error ? e.message : 'Não foi possível salvar o item.')
  } finally {
    salvandoIds.value.delete(i.Id)
  }
}

async function remover(i: ItemProposta) {
  try {
    await odataRequest('DELETE', `Propostas@Produtos(${i.Id})`)
    itens.value = itens.value.filter((x) => x.Id !== i.Id)
    emit('mudou')
  } catch (e) {
    toast.error(e instanceof Error ? e.message : 'Não foi possível remover o item.')
  }
}

/** Kit escolhido na linha: abre a escolha das partes (se houver o que escolher) ou já cria o item de kit. */
async function escolherKit(i: ItemProposta, p: { Id: number; Nome: string }) {
  try {
    const kit = await carregarKit(p.Id)
    if (exigeEscolha(kit)) Object.assign(escolha, { aberta: true, nome: p.Nome, kit, atuais: [], produtoId: p.Id, item: i, novo: true })
    else await criarKit(i, p.Id, [])
  } catch (e) {
    toast.error(e instanceof Error ? e.message : 'Não foi possível abrir o kit.')
  }
}
/** Troca a linha em branco pelo item de kit (o servidor calcula nome, preço e partes). */
async function criarKit(i: ItemProposta, produtoId: number, ids: number[]) {
  const criado = await odataRequest<ItemProposta>('POST', 'Propostas@ProdutosKit', {
    PropostaId: props.propostaId, ProdutoId: produtoId, Quantidade: i.Quantidade || 1, Desconto: i.Desconto ?? 0, Ordem: i.Ordem,
    SecaoId: (i as ItemProposta & { SecaoId?: number | null }).SecaoId ?? null, Partes: ids,
  })
  await odataRequest('DELETE', `Propostas@Produtos(${i.Id})`)
  itens.value = itens.value.map((x) => (x.Id === i.Id ? { ...criado } : x))
  await carregarPartes()
  emit('mudou')
}
async function trocarPartes(i: ItemProposta) {
  if (i.ProdutoId == null) return
  try {
    const kit = await carregarKit(i.ProdutoId)
    const atuais = (partes.value.get(i.Id) ?? []).map((x) => x.parteKitId).filter((x): x is number => x != null)
    Object.assign(escolha, { aberta: true, nome: i.ProdutoNome ?? '', kit, atuais, produtoId: i.ProdutoId, item: i, novo: false })
  } catch (e) {
    toast.error(e instanceof Error ? e.message : 'Não foi possível abrir as partes do kit.')
  }
}
async function confirmarPartes(ids: number[]) {
  const i = escolha.item
  if (!i) return
  escolha.salvando = true
  try {
    if (escolha.novo) await criarKit(i, escolha.produtoId, ids)
    else {
      const atualizado = await odataRequest<ItemProposta>('PUT', `Propostas@ProdutosKit(${i.Id})`, { Partes: ids })
      itens.value = itens.value.map((x) => (x.Id === i.Id ? { ...x, ...atualizado } : x))
      await carregarPartes()
      emit('mudou')
    }
    escolha.aberta = false
  } catch (e) {
    toast.error(e instanceof Error ? e.message : 'Não foi possível salvar as partes do kit.')
  } finally {
    escolha.salvando = false
  }
}

function escolherProduto(i: ItemProposta, o: OpcaoBusca) {
  const p = o.extra as { Id: number; Nome: string; Codigo?: string | null; Preco: number; EhKit?: boolean }
  if (p.EhKit) { sujos.delete(i.Id); escolherKit(i, p); return }
  sujos.delete(i.Id)
  i.ProdutoId = p.Id
  i.ProdutoNome = p.Nome
  i.ProdutoCodigo = p.Codigo ?? null
  i.PrecoUnitario = arredondar(p.Preco)
  if (!i.Quantidade) i.Quantidade = 1
  salvar(i)
}

const sujos = new Set<number>()

function aoSairDescricao(i: ItemProposta) {
  if (sujos.delete(i.Id)) salvar(i)
}

function digitarDescricao(i: ItemProposta, texto: string) {
  sujos.add(i.Id)
  // texto livre: desvincula do produto do catálogo
  i.ProdutoNome = texto
  if (i.ProdutoId) { i.ProdutoId = null; i.ProdutoCodigo = null; partes.value.delete(i.Id) }
}

function numero(i: ItemProposta, campo: 'Quantidade' | 'PrecoUnitario' | 'Desconto', ev: Event) {
  const v = Number((ev.target as HTMLInputElement).value)
  i[campo] = Number.isFinite(v) && v >= 0 ? v : 0
  if (campo === 'Desconto' && (i.Desconto ?? 0) > 100) i.Desconto = 100
}
</script>

<template>
  <div class="itens">
    <FiltrosProdutoCampos v-if="!somenteLeitura" v-model="filtrosCampo" rotulo="Filtros da busca de produtos" />
    <div class="tabela-wrap">
      <table class="tabela">
        <thead>
          <tr>
            <th class="c-prod">Produto / descrição</th>
            <th class="c-num">Qtd.</th>
            <th class="c-num">Preço</th>
            <th class="c-num">Desc. %</th>
            <th class="c-tot">Total</th>
            <th class="c-acao"></th>
          </tr>
        </thead>
        <tbody>
          <tr v-if="!itens.length">
            <td colspan="6" class="vazio">Nenhum item. Adicione o primeiro produto.</td>
          </tr>
          <!-- Revisão antiga: valores como texto (não parecem editáveis). -->
          <template v-if="somenteLeitura">
            <tr v-for="i in itens" :key="i.Id" class="leitura">
              <td class="c-prod">
                {{ i.ProdutoNome || '-' }}<small v-if="i.ProdutoCodigo" class="cod">{{ i.ProdutoCodigo }}</small>
                <ul v-if="partes.get(i.Id)?.length" class="partes" :aria-label="`Partes de ${i.ProdutoNome}`">
                  <li v-for="x in partes.get(i.Id)" :key="x.id">{{ rotuloParte(x) }}<small v-if="x.grupo"> · {{ x.grupo }}</small></li>
                </ul>
              </td>
              <td class="c-num">{{ Number(i.Quantidade ?? 0).toLocaleString(localeConta()) }}</td>
              <td class="c-num">{{ formatarMoeda(i.PrecoUnitario ?? 0, moeda) }}</td>
              <td class="c-num">{{ Number(i.Desconto ?? 0).toLocaleString(localeConta()) }}%</td>
              <td class="c-tot">{{ formatarMoeda(totalLinha(i), moeda) }}</td>
              <td class="c-acao"></td>
            </tr>
          </template>
          <tr v-for="i in (somenteLeitura ? [] : itens)" :key="i.Id">
            <td class="c-prod">
              <BuscaAssincrona
                :texto="i.ProdutoNome ?? ''"
                rotulo="Produto ou descrição"
                placeholder="Buscar produto ou digitar descrição"
                :buscar="buscarComFiltros"
                :desabilitado="somenteLeitura"
                @selecionar="(o) => escolherProduto(i, o)"
                @digitar="(t) => digitarDescricao(i, t)"
                @focusout="aoSairDescricao(i)"
              />
              <small v-if="i.ProdutoCodigo" class="cod">{{ i.ProdutoCodigo }}</small>
              <div v-if="partes.get(i.Id)?.length" class="partes-linha">
                <ul class="partes" :aria-label="`Partes de ${i.ProdutoNome}`">
                  <li v-for="x in partes.get(i.Id)" :key="x.id">{{ rotuloParte(x) }}<small v-if="x.grupo"> · {{ x.grupo }}</small></li>
                </ul>
                <button type="button" class="icone" :aria-label="`Trocar as partes de ${i.ProdutoNome}`" title="Trocar partes" @click="trocarPartes(i)"><i aria-hidden="true" class="mdi mdi-pencil-outline"></i></button>
              </div>
            </td>
            <td class="c-num">
              <input type="number" min="0" step="any" aria-label="Quantidade" :value="i.Quantidade ?? 0"
                @input="numero(i, 'Quantidade', $event)" @change="salvar(i)" />
            </td>
            <td class="c-preco">
              <!-- Máscara de moeda (os dígitos entram pelos centavos); grava ao sair do campo. -->
              <CampoMoeda
                :model-value="i.PrecoUnitario ?? 0" :simbolo="simboloMoeda(moeda)" aria-label="Preço unitário"
                @update:model-value="(v) => (i.PrecoUnitario = v === '' ? 0 : v)" @change="salvar(i)"
              />
            </td>
            <td class="c-num">
              <div class="sufixo">
                <input type="number" min="0" max="100" step="0.01" aria-label="Desconto em porcentagem" :value="i.Desconto ?? 0"
                  @input="numero(i, 'Desconto', $event)" @change="salvar(i)" />
                <span aria-hidden="true">%</span>
              </div>
            </td>
            <td class="c-tot">{{ formatarMoeda(totalLinha(i), moeda) }}</td>
            <td class="c-acao">
              <button v-if="!somenteLeitura" type="button" class="icone" aria-label="Remover item" :disabled="salvandoIds.has(i.Id)" @click="remover(i)">
                <i aria-hidden="true" class="mdi mdi-delete-outline"></i>
              </button>
            </td>
          </tr>
        </tbody>
      </table>
    </div>
    <button v-if="!somenteLeitura" type="button" class="btn" :disabled="adicionando" @click="adicionar">
      <i aria-hidden="true" class="mdi mdi-plus"></i> Adicionar item
    </button>
    <EscolhaPartesKit v-model="escolha.aberta" :produto-nome="escolha.nome" :kit="escolha.kit" :atuais="escolha.atuais" :salvando="escolha.salvando" :simbolo="simboloMoeda(moeda)" @confirmar="confirmarPartes" />
  </div>
</template>

<style scoped>
.itens { display: flex; flex-direction: column; gap: 12px; }
.tabela-wrap { overflow-x: auto; border: 1px solid var(--border); border-radius: 8px; }
.tabela { width: 100%; border-collapse: collapse; min-width: 720px; }
th { text-align: left; font-size: 11px; text-transform: uppercase; letter-spacing: .04em; color: var(--text-muted); padding: 8px 10px; background: var(--bg-secondary); }
td { padding: 6px 10px; border-top: 1px solid var(--border); vertical-align: middle; }
.c-prod { min-width: 260px; }
.c-num { width: 110px; }
.c-tot { width: 130px; text-align: right; font-variant-numeric: tabular-nums; color: var(--text-primary); }
th.c-tot { text-align: right; }
.c-acao { width: 44px; text-align: center; }
.c-num input { width: 100%; padding: 6px 8px; background: var(--bg-surface); border: 1px solid var(--border); border-radius: 6px; color: var(--text-primary); font-size: 13px; text-align: right; }
.c-num input:focus { outline: none; border-color: var(--accent); }
.c-preco { width: 160px; }
.c-preco :deep(.cm) { border-radius: 6px; }
.c-preco :deep(.cm-input) { padding: 6px 8px; font-size: 13px; }
.c-preco :deep(.cm-simbolo) { padding: 0 8px; font-size: 12px; }
.sufixo { display: flex; align-items: center; gap: 4px; }
.sufixo span { color: var(--text-muted); font-size: 12px; }
tr.leitura td { color: var(--text-secondary); font-size: 13px; }
tr.leitura .c-num { text-align: right; font-variant-numeric: tabular-nums; }
.partes { list-style: none; margin: 4px 0 0; padding: 0; font-size: 12px; color: var(--text-muted); flex: 1; }
.partes-linha { display: flex; align-items: flex-start; gap: 6px; }
.cod { display: block; margin-top: 2px; font-size: 11px; color: var(--text-muted); }
.vazio { text-align: center; color: var(--text-muted); font-size: 13px; padding: 24px; }
.icone { background: none; border: 0; color: var(--text-secondary); cursor: pointer; font-size: 18px; padding: 4px; border-radius: 4px; }
.icone:hover { color: var(--danger); }
.btn { align-self: flex-start; display: inline-flex; align-items: center; gap: 6px; padding: 7px 14px; border-radius: 6px; border: 1px solid var(--border); background: var(--bg-elevated); color: var(--text-primary); font-size: 13px; cursor: pointer; }
.btn:hover { border-color: var(--accent); color: var(--accent); }
.btn:disabled { opacity: .6; cursor: default; }
</style>
