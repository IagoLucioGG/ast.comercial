<script setup lang="ts">
import { reactive, computed, ref, watch } from 'vue'
import { odataRequest } from '@/services/api'
import { campo, mensagemErro, type Registro, type MoedaInfo } from '@/composables/useEntidadeDetalhe'
import { useToast } from '@/composables/useToast'
import { usePermissoes } from '@/composables/usePermissoes'
import { CATEGORIAS, numeroOuNulo, OUTRA_UNIDADE, selecaoUnidade, UNIDADES, type Opcao } from './tiposProduto'
import CamposExtrasFormulario from '@/components/shared/CamposExtrasFormulario.vue'
import CampoMoeda from '@/components/detalhe/CampoMoeda.vue'

/** Aba "Dados" do produto: edita os campos reais de Produto.cs. */
const props = defineProps<{
  produto: Registro
  familias: Opcao[]
  grupos: Opcao[]
  moedas: MoedaInfo[]
}>()
const emit = defineEmits<{ salvo: [] }>()
const toast = useToast()

const salvando = ref(false)
// Esta tela edita todos os campos do sistema do produto; do formulário vêm os personalizados.
const FIXOS = ['Nome', 'Codigo', 'Descricao', 'Unidade', 'Categoria', 'Preco', 'PrecoCusto', 'MoedaId', 'FamiliaProdutoId', 'GrupoProdutoId', 'Disponivel']
const extrasRef = ref<InstanceType<typeof CamposExtrasFormulario> | null>(null)
const idProduto = computed(() => Number(campo(props.produto, 'Id')))
const erros = reactive<Record<string, string>>({})
const form = reactive({
  Nome: '', Codigo: '', Descricao: '', Unidade: '', Categoria: 'Produto',
  Preco: '' as number | string, PrecoCusto: '' as number | string,
  MoedaId: '' as number | string, FamiliaProdutoId: '' as number | string, GrupoProdutoId: '' as number | string,
  Disponivel: true,
})

function preencher() {
  const p = props.produto
  form.Nome = campo(p, 'Nome') ?? ''
  form.Codigo = campo(p, 'Codigo') ?? ''
  form.Descricao = campo(p, 'Descricao') ?? ''
  form.Unidade = campo(p, 'Unidade') ?? ''
  unidadeSel.value = selecaoUnidade(form.Unidade)
  const cat = campo(p, 'Categoria')
  form.Categoria = typeof cat === 'number' ? (CATEGORIAS[cat]?.valor ?? 'Produto') : (cat ?? 'Produto')
  form.Preco = campo(p, 'Preco') ?? 0
  form.PrecoCusto = campo(p, 'PrecoCusto') ?? ''
  form.MoedaId = campo(p, 'MoedaId') ?? ''
  form.FamiliaProdutoId = campo(p, 'FamiliaProdutoId') ?? ''
  form.GrupoProdutoId = campo(p, 'GrupoProdutoId') ?? ''
  form.Disponivel = campo(p, 'Disponivel') !== false
  Object.keys(erros).forEach((k) => delete erros[k])
}
// Unidade em lista; "Outra…" libera o texto livre (unidade antiga fora da lista aparece como Outra).
const unidadeSel = ref('')
function aoMudarUnidade() { if (unidadeSel.value !== OUTRA_UNIDADE) form.Unidade = unidadeSel.value }
/** Símbolo da moeda escolhida, para os campos de valor. */
const simbolo = computed(() => {
  const m = props.moedas.find((x) => x.id === numeroOuNulo(form.MoedaId))
  return m?.simbolo || m?.codigo || ''
})
watch(() => props.produto, preencher, { immediate: true })

// Grupos da família escolhida (grupos sem família aparecem sempre).
const gruposVisiveis = computed(() => {
  const fam = numeroOuNulo(form.FamiliaProdutoId)
  return props.grupos.filter((g) => !fam || !g.familiaId || g.familiaId === fam || g.id === numeroOuNulo(form.GrupoProdutoId))
})
function aoMudarFamilia() {
  const g = props.grupos.find((x) => x.id === numeroOuNulo(form.GrupoProdutoId))
  const fam = numeroOuNulo(form.FamiliaProdutoId)
  if (g && fam && g.familiaId && g.familiaId !== fam) form.GrupoProdutoId = ''
}

function validar(): boolean {
  Object.keys(erros).forEach((k) => delete erros[k])
  if (!form.Nome.trim()) erros.Nome = 'Informe o nome.'
  const preco = numeroOuNulo(form.Preco)
  if (preco === null || preco < 0) erros.Preco = 'Informe um preço válido (zero ou maior).'
  const custo = numeroOuNulo(form.PrecoCusto)
  if (custo !== null && custo < 0) erros.PrecoCusto = 'O custo não pode ser negativo.'
  return Object.keys(erros).length === 0
}

// Sem permissão de editar produtos: campos só para leitura e sem os botões (o servidor também barra).
const podeEditar = computed(() => usePermissoes().pode('Produto', 'editar'))

async function salvar() {
  if (!podeEditar.value) return
  const extrasOk = extrasRef.value?.validar() ?? true
  if (!validar() || !extrasOk) return
  salvando.value = true
  try {
    await odataRequest('PATCH', `Produtos(${campo(props.produto, 'Id')})`, {
      Nome: form.Nome.trim(),
      Codigo: form.Codigo.trim() || null,
      Descricao: form.Descricao.trim() || null,
      Unidade: form.Unidade.trim() || null,
      Categoria: form.Categoria,
      Preco: numeroOuNulo(form.Preco) ?? 0,
      PrecoCusto: numeroOuNulo(form.PrecoCusto),
      MoedaId: numeroOuNulo(form.MoedaId),
      FamiliaProdutoId: numeroOuNulo(form.FamiliaProdutoId),
      GrupoProdutoId: numeroOuNulo(form.GrupoProdutoId),
      Disponivel: form.Disponivel,
    })
    await extrasRef.value?.salvar(idProduto.value)
    toast.success('Produto salvo.')
    emit('salvo')
  } catch (e) {
    toast.error(mensagemErro(e, 'Não foi possível salvar o produto'))
  } finally {
    salvando.value = false
  }
}
</script>

<template>
  <form class="pd-form" novalidate @submit.prevent="salvar">
    <p v-if="!podeEditar" class="pd-leitura">Seu perfil só pode consultar os produtos.</p>
    <fieldset class="pd-grade" :disabled="!podeEditar">
      <label class="pd-campo pd-largo">
        <span>Nome *</span>
        <input v-model="form.Nome" maxlength="200" :aria-invalid="!!erros.Nome" />
        <small v-if="erros.Nome" class="pd-erro" role="alert">{{ erros.Nome }}</small>
      </label>
      <label class="pd-campo"><span>Código</span><input v-model="form.Codigo" maxlength="100" /></label>
      <div class="pd-campo">
        <label for="pd-unidade">Unidade</label>
        <select id="pd-unidade" v-model="unidadeSel" @change="aoMudarUnidade">
          <option value="">Não informada</option>
          <option v-for="u in UNIDADES" :key="u.valor" :value="u.valor">{{ u.rotulo }}</option>
          <option :value="OUTRA_UNIDADE">Outra…</option>
        </select>
        <input v-if="unidadeSel === OUTRA_UNIDADE" v-model="form.Unidade" maxlength="30" aria-label="Outra unidade" placeholder="Ex.: pacote" />
      </div>
      <label class="pd-campo">
        <span>Categoria</span>
        <select v-model="form.Categoria"><option v-for="c in CATEGORIAS" :key="c.valor" :value="c.valor">{{ c.rotulo }}</option></select>
      </label>
      <label class="pd-campo">
        <span>Moeda</span>
        <select v-model="form.MoedaId">
          <option value="">Sem moeda</option>
          <option v-for="m in moedas" :key="m.id" :value="m.id">{{ m.simbolo }} · {{ m.codigo }}</option>
        </select>
      </label>
      <!-- Máscara de moeda: os dígitos entram pelos centavos (como no Novo produto). -->
      <div class="pd-campo">
        <label for="pd-preco">Preço base *</label>
        <CampoMoeda id="pd-preco" v-model="form.Preco" :simbolo="simbolo" aria-label="Preço base *" />
        <small v-if="erros.Preco" class="pd-erro" role="alert">{{ erros.Preco }}</small>
      </div>
      <div class="pd-campo">
        <label for="pd-custo">Preço de custo</label>
        <CampoMoeda id="pd-custo" v-model="form.PrecoCusto" :simbolo="simbolo" aria-label="Preço de custo" />
        <small v-if="erros.PrecoCusto" class="pd-erro" role="alert">{{ erros.PrecoCusto }}</small>
      </div>
      <label class="pd-campo">
        <span>Família</span>
        <select v-model="form.FamiliaProdutoId" @change="aoMudarFamilia">
          <option value="">Sem família</option>
          <option v-for="f in familias" :key="f.id" :value="f.id">{{ f.nome }}</option>
        </select>
      </label>
      <label class="pd-campo">
        <span>Grupo</span>
        <select v-model="form.GrupoProdutoId">
          <option value="">Sem grupo</option>
          <option v-for="g in gruposVisiveis" :key="g.id" :value="g.id">{{ g.nome }}</option>
        </select>
      </label>
      <label class="pd-campo pd-check"><input v-model="form.Disponivel" type="checkbox" /> <span>Disponível para venda</span></label>
      <label class="pd-campo pd-largo pd-total">
        <span>Descrição</span>
        <textarea v-model="form.Descricao" rows="4" maxlength="2000"></textarea>
      </label>
      <CamposExtrasFormulario ref="extrasRef" class="pd-total" entidade="Produto" :fixos="FIXOS" :colunas="2"
        :registro-id="idProduto" :registro="produto" :somente-leitura="!podeEditar" :grupo-produto-id="numeroOuNulo(form.GrupoProdutoId)" />
    </fieldset>
    <div v-if="podeEditar" class="pd-acoes">
      <button type="button" class="pd-btn" :disabled="salvando" @click="preencher(); extrasRef?.recarregar()">Descartar alterações</button>
      <button type="submit" class="pd-btn pd-prim" :disabled="salvando">
        <i class="mdi" :class="salvando ? 'mdi-loading mdi-spin' : 'mdi-content-save-outline'"></i> Salvar
      </button>
    </div>
  </form>
</template>

<style scoped>
fieldset.pd-grade { border: 0; margin: 0; padding: 0; min-width: 0; }
.pd-leitura { margin: 0 0 12px; font-size: 12px; color: var(--text-secondary); }
.pd-form { background: var(--bg-surface); border: 1px solid var(--border); border-radius: 12px; padding: 18px; }
.pd-grade { display: grid; grid-template-columns: repeat(auto-fill, minmax(240px, 1fr)); gap: 14px; }
.pd-campo { display: flex; flex-direction: column; gap: 5px; font-size: 12px; color: var(--text-muted); }
.pd-campo input, .pd-campo select, .pd-campo textarea { padding: 8px 10px; background: var(--bg-primary); border: 1px solid var(--border); border-radius: 8px; color: var(--text-primary); font-size: 13px; font-family: inherit; }
.pd-campo input:focus, .pd-campo select:focus, .pd-campo textarea:focus { outline: none; border-color: var(--accent); }
.pd-campo [aria-invalid='true'] { border-color: var(--danger); }
.pd-largo { grid-column: span 2; }
.pd-total { grid-column: 1 / -1; }
.pd-check { flex-direction: row; align-items: center; gap: 8px; color: var(--text-secondary); font-size: 13px; }
.pd-check input { width: 16px; height: 16px; accent-color: var(--accent); }
.pd-erro { color: var(--danger); font-size: 11px; }
.pd-acoes { display: flex; justify-content: flex-end; gap: 8px; margin-top: 18px; }
.pd-btn { display: inline-flex; align-items: center; gap: 6px; padding: 8px 16px; border: 1px solid var(--border); border-radius: 8px; background: var(--bg-primary); color: var(--text-secondary); font-size: 13px; cursor: pointer; }
.pd-btn:hover:not(:disabled) { background: var(--bg-elevated); color: var(--text-primary); }
.pd-btn:disabled { opacity: .6; cursor: default; }
.pd-prim { background: var(--accent); border-color: var(--accent); color: #000; font-weight: 600; }
.pd-prim:hover:not(:disabled) { background: var(--accent-hover); color: #000; }
@media (max-width: 640px) { .pd-largo { grid-column: 1 / -1; } }
</style>
