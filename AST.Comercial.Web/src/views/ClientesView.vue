<script setup lang="ts">
import { ref, onMounted, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import TabelaEntidade, { type ColunaConfig } from '@/components/shared/TabelaEntidade.vue'
import FormularioDinamico from '@/components/shared/FormularioDinamico.vue'
import { carregarResumoClientes, haQuanto, valorCurto } from '@/composables/resumoClientes'

const route = useRoute()
const router = useRouter()

// Padrão: o que o vendedor procura (dono, negócios em aberto, última conversa); o resto fica em Colunas.
type Linha = Record<string, any>
const colunas: ColunaConfig[] = [
  { campo: 'Nome', label: 'Nome' },
  { campo: 'Responsavel/Nome', label: 'Responsável' },
  { campo: '_negocios', label: 'Negócios abertos', virtual: true, formatar: (r: Linha) => (r._resumo ? String(r._resumo.NegociosAbertos) : null) },
  { campo: '_valor', label: 'Valor em aberto', virtual: true, formatar: (r: Linha) => (r._resumo?.NegociosAbertos ? valorCurto(r._resumo.ValorAberto) : null) },
  { campo: '_ultima', label: 'Última atividade', virtual: true, formatar: (r: Linha) => haQuanto(r._resumo?.UltimaAtividade) || null },
  { campo: 'Cidade', label: 'Cidade/UF', camposExtras: ['Estado'], formatar: (r: Linha) => [r.Cidade, r.Estado].filter(Boolean).join('/') || null },
  { campo: 'Documento', label: 'CNPJ', oculta: true },
  { campo: 'Email', label: 'E-mail', oculta: true },
  { campo: 'Telefone', label: 'Telefone', oculta: true },
  { campo: 'StatusCliente/Nome', label: 'Status do cliente', oculta: true },
  { campo: 'Origem/Nome', label: 'Origem', oculta: true },
  { campo: 'Ativo', label: 'Ativo/Inativo', tipo: 'status', oculta: true },
  { campo: 'CriadoEm', label: 'Criado em', tipo: 'data', oculta: true },
]

/** Negócios abertos, valor e última atividade de cada cliente da página, numa consulta só. */
async function complementar(itens: Linha[]) {
  const resumo = await carregarResumoClientes(itens.map((i) => i.Id))
  for (const i of itens) i._resumo = resumo.get(i.Id) ?? null
}

const formAberto = ref(false)
const tabelaRef = ref<InstanceType<typeof TabelaEntidade> | null>(null)

// O fluxo de criação continua no formulário atual; editar leva ao detalhe do cliente.
function abrirNovo() { formAberto.value = true }
function abrirDetalhe(id: number) { router.push(`/clientes/${id}`) }
function onSalvo() { formAberto.value = false; tabelaRef.value?.carregar?.() }

// ?novo=1 abre o formulário de novo cliente (e limpa o parâmetro).
function verificarNovo() {
  if (route.query.novo === '1') {
    formAberto.value = true
    const { novo: _novo, ...resto } = route.query
    router.replace({ query: resto })
  }
}

watch(() => route.query.novo, verificarNovo)
onMounted(verificarNovo)
</script>

<template>
  <TabelaEntidade
    ref="tabelaRef"
    entidade="Cliente"
    endpoint="Clientes"
    titulo="Cliente"
    :colunas="colunas"
    :campos-busca="['Nome', 'Email']"
    placeholder-busca="Buscar por nome ou email..."
    ordenacao-padrao="Nome asc"
    titulo-pagina="Clientes"
    texto-vazio="Nenhum cliente ainda."
    acao-vazio="Cadastrar o primeiro cliente"
    rota-importar="/admin/importacao-dados"
    :complementar="complementar"
    :versao-colunas="2"
    sem-form-interno
    @novo="abrirNovo"
    @editar="abrirDetalhe"
  />
  <FormularioDinamico
    v-if="formAberto"
    entidade="Cliente"
    endpoint="Clientes"
    :id="null"
    titulo="Cliente"
    @fechar="formAberto = false"
    @salvo="onSalvo"
  />
</template>
