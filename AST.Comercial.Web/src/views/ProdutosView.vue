<script setup lang="ts">
import { ref, reactive, computed, watch, onMounted } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { odataRequest } from '@/services/api'
import { campo, mensagemErro, carregarMoedas, type Registro, type MoedaInfo } from '@/composables/useEntidadeDetalhe'
import { useToast } from '@/composables/useToast'
import { usePermissoes } from '@/composables/usePermissoes'
import TabelaEntidade, { type ColunaConfig } from '@/components/shared/TabelaEntidade.vue'
import UiTabs, { type AbaConfig } from '@/components/ui/UiTabs.vue'
import UiModal from '@/components/ui/UiModal.vue'
import CamposExtrasFormulario from '@/components/shared/CamposExtrasFormulario.vue'
import ListasPrecoPainel from '@/components/produtos/ListasPrecoPainel.vue'
import FiltrosProdutoCampos from '@/components/produtos/FiltrosProdutoCampos.vue'
import { parametrosDeFiltros } from '@/composables/useFiltrosProduto'
import CampoMoeda from '@/components/detalhe/CampoMoeda.vue'
import { numeroOuNulo, UNIDADES, OUTRA_UNIDADE } from '@/components/produtos/tiposProduto'

const route = useRoute()
const router = useRouter()
const toast = useToast()

const colunas: ColunaConfig[] = [
  { campo: 'Codigo', label: 'Código' },
  { campo: 'Nome', label: 'Nome', tipo: 'avatar' },
  { campo: 'FamiliaProduto/Nome', label: 'Família' },
  { campo: 'GrupoProduto/Nome', label: 'Grupo' },
  { campo: 'Preco', label: 'Preço', tipo: 'moeda' },
  { campo: 'Disponivel', label: 'Disponível', tipo: 'booleano' },
  { campo: 'Ativo', label: 'Status', tipo: 'status' },
  { campo: 'CriadoEm', label: 'Criado em', tipo: 'data' },
]

const abas: AbaConfig[] = [
  { chave: 'produtos', rotulo: 'Produtos', icone: 'mdi-package-variant-closed' },
  { chave: 'listas', rotulo: 'Listas de preço', icone: 'mdi-tag-multiple-outline' },
]
// A aba fica na URL (?aba=listas) para sobreviver a recarregar a página.
const aba = computed({
  get: () => (route.query.aba === 'listas' ? 'listas' : 'produtos'),
  set: (v: string) => {
    const { aba: _a, ...resto } = route.query
    router.replace({ query: v === 'listas' ? { ...resto, aba: 'listas' } : resto })
  },
})

// Filtros dos campos marcados "Usar como filtro de produto" (campoId:valor)
const filtrosCampo = ref<string[]>([])
const consultaExtra = computed(() => (filtrosCampo.value.length ? [parametrosDeFiltros(filtrosCampo.value)] : []))

// ----- Criação rápida (já leva ao detalhe) -----
const criarAberto = ref(false)
const criando = ref(false)
const moedas = ref<MoedaInfo[]>([])
const novo = reactive({ Nome: '', Codigo: '', Preco: '' as number | string, PrecoCusto: '' as number | string, MoedaId: '' as number | string, Unidade: '' })
// Unidades comuns; 'Outra…' libera um texto livre (o texto escolhido é o que se grava).
const unidadeSel = ref('')
const OUTRA = OUTRA_UNIDADE
function aoMudarUnidade() { novo.Unidade = unidadeSel.value === OUTRA ? '' : unidadeSel.value }
const simboloMoeda = computed(() => moedas.value.find((m) => m.id === Number(novo.MoedaId))?.simbolo ?? '')
const erros = reactive<Record<string, string>>({})
// Campos do formulário de produtos além dos desta tela (ex.: descrição, custo, unidade, personalizados).
const FIXOS_NOVO = ['Nome', 'Codigo', 'Preco', 'PrecoCusto', 'Unidade', 'MoedaId', 'Disponivel']
const extrasRef = ref<InstanceType<typeof CamposExtrasFormulario> | null>(null)
const aberturaNovo = ref(0)

async function abrirNovo() {
  if (!usePermissoes().pode('Produto', 'criar')) return // atalho ?novo=1 sem permissão: não abre o formulário
  novo.Nome = ''; novo.Codigo = ''; novo.Preco = ''; novo.PrecoCusto = ''; novo.Unidade = ''; unidadeSel.value = ''
  Object.keys(erros).forEach((k) => delete erros[k])
  moedas.value = await carregarMoedas()
  novo.MoedaId = moedas.value.find((m) => m.codigo === 'BRL')?.id ?? ''
  aberturaNovo.value++
  criarAberto.value = true
}

async function criar() {
  Object.keys(erros).forEach((k) => delete erros[k])
  if (!novo.Nome.trim()) erros.Nome = 'Informe o nome do produto.'
  const preco = novo.Preco === '' ? 0 : numeroOuNulo(novo.Preco)
  if (preco === null || preco < 0) erros.Preco = 'Informe um preço válido (zero ou maior).'
  const custo = novo.PrecoCusto === '' ? null : numeroOuNulo(novo.PrecoCusto)
  if (novo.PrecoCusto !== '' && (custo === null || custo < 0)) erros.PrecoCusto = 'O custo não pode ser negativo.'
  const extrasOk = extrasRef.value?.validar() ?? true
  if (Object.keys(erros).length || !extrasOk) return
  criando.value = true
  try {
    const criado = await odataRequest<Registro>('POST', 'Produtos', {
      Nome: novo.Nome.trim(),
      Codigo: novo.Codigo.trim() || null,
      Preco: preco,
      PrecoCusto: custo,
      Unidade: novo.Unidade.trim() || null,
      MoedaId: numeroOuNulo(novo.MoedaId),
      Disponivel: true,
      ...(extrasRef.value?.nativos() ?? {}),
    })
    try { await extrasRef.value?.salvar(Number(campo(criado, 'Id'))) }
    catch (e) { toast.error(mensagemErro(e, 'Produto criado, mas os campos personalizados não foram salvos')) }
    criarAberto.value = false
    toast.success('Produto criado.')
    router.push(`/produtos/${campo(criado, 'Id')}`)
  } catch (e) {
    toast.error(mensagemErro(e, 'Não foi possível criar o produto'))
  } finally {
    criando.value = false
  }
}

function abrirDetalhe(id: number) { router.push(`/produtos/${id}`) }

// ?novo=1 abre a criação rápida (e limpa o parâmetro).
function verificarNovo() {
  if (route.query.novo === '1') {
    const { novo: _n, ...resto } = route.query
    router.replace({ query: resto })
    abrirNovo()
  }
}
watch(() => route.query.novo, verificarNovo)
onMounted(verificarNovo)
</script>

<template>
  <div class="pv">
    <UiTabs v-model="aba" :abas="abas" />
    <div class="pv-corpo">
      <FiltrosProdutoCampos v-if="aba === 'produtos'" v-model="filtrosCampo" class="pv-filtros" />
      <TabelaEntidade
        v-if="aba === 'produtos'"
        :consulta-extra="consultaExtra"
        entidade="Produto"
        endpoint="Produtos"
        titulo="Produto"
        :colunas="colunas"
        :campos-busca="['Nome', 'Codigo']"
        placeholder-busca="Buscar produto..."
        ordenacao-padrao="Nome asc"
        texto-vazio="Nenhum produto ainda."
        acao-vazio="Cadastrar o primeiro produto"
        rota-importar="/admin/importacao-dados"
        sem-form-interno
        @novo="abrirNovo"
        @editar="abrirDetalhe"
      />
      <ListasPrecoPainel v-else />
    </div>

    <UiModal v-model="criarAberto" titulo="Novo produto" largura="460px">
      <form class="pv-form" novalidate @submit.prevent="criar">
        <label class="pv-campo">
          <span>Nome *</span>
          <input v-model="novo.Nome" maxlength="200" autofocus :aria-invalid="!!erros.Nome" />
          <small v-if="erros.Nome" class="pv-erro" role="alert">{{ erros.Nome }}</small>
        </label>
        <label class="pv-campo"><span>Código</span><input v-model="novo.Codigo" maxlength="100" /></label>
        <div class="pv-linha">
          <label class="pv-campo">
            <span>Moeda</span>
            <select v-model="novo.MoedaId">
              <option value="">Sem moeda</option>
              <option v-for="m in moedas" :key="m.id" :value="m.id">{{ m.simbolo }} · {{ m.codigo }}</option>
            </select>
          </label>
          <label class="pv-campo">
            <span>Preço base</span>
            <CampoMoeda v-model="novo.Preco" :simbolo="simboloMoeda" aria-label="Preço base" />
            <small v-if="erros.Preco" class="pv-erro" role="alert">{{ erros.Preco }}</small>
          </label>
        </div>
        <div class="pv-linha">
          <label class="pv-campo">
            <span>Custo</span>
            <CampoMoeda v-model="novo.PrecoCusto" :simbolo="simboloMoeda" aria-label="Custo" />
            <small v-if="erros.PrecoCusto" class="pv-erro" role="alert">{{ erros.PrecoCusto }}</small>
          </label>
          <div class="pv-campo">
            <span>Unidade</span>
            <select v-model="unidadeSel" aria-label="Unidade" @change="aoMudarUnidade">
              <option value="">Não informada</option>
              <option v-for="u in UNIDADES" :key="u.valor" :value="u.valor">{{ u.rotulo }}</option>
              <option :value="OUTRA">Outra…</option>
            </select>
            <input v-if="unidadeSel === OUTRA" v-model="novo.Unidade" maxlength="30" aria-label="Outra unidade" placeholder="Ex.: pacote" />
          </div>
        </div>        <CamposExtrasFormulario v-if="criarAberto" ref="extrasRef" :key="aberturaNovo" entidade="Produto" :fixos="FIXOS_NOVO" />
        <button type="submit" hidden>Criar</button>
      </form>
      <template #rodape>
        <button class="pv-btn" @click="criarAberto = false">Cancelar</button>
        <button class="pv-btn pv-prim" :disabled="criando" @click="criar">
          <i class="mdi" :class="criando ? 'mdi-loading mdi-spin' : 'mdi-check'"></i> Criar e abrir
        </button>
      </template>
    </UiModal>
  </div>
</template>

<style scoped>
.pv-corpo { padding-top: 12px; }
.pv-filtros { margin-bottom: 12px; }
.pv-form { display: flex; flex-direction: column; gap: 12px; }
.pv-linha { display: grid; grid-template-columns: 1fr 1fr; gap: 12px; }
.pv-campo { display: flex; flex-direction: column; gap: 5px; font-size: 12px; color: var(--text-muted); }
.pv-campo input, .pv-campo select { padding: 8px 10px; background: var(--bg-primary); border: 1px solid var(--border); border-radius: 8px; color: var(--text-primary); font-size: 13px; }
.pv-campo input:focus, .pv-campo select:focus { outline: none; border-color: var(--accent); }
.pv-campo [aria-invalid='true'] { border-color: var(--danger); }
.pv-erro { color: var(--danger); font-size: 11px; }
.pv-btn { padding: 7px 14px; border: 1px solid var(--border); border-radius: 8px; background: var(--bg-primary); color: var(--text-secondary); font-size: 13px; cursor: pointer; display: inline-flex; align-items: center; gap: 6px; }
.pv-btn:hover:not(:disabled) { background: var(--bg-elevated); color: var(--text-primary); }
.pv-btn:disabled { opacity: .6; cursor: default; }
.pv-prim { background: var(--accent); border-color: var(--accent); color: #000; font-weight: 600; }
.pv-prim:hover:not(:disabled) { background: var(--accent-hover); color: #000; }
</style>
