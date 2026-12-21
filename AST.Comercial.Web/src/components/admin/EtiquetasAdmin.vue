<script setup lang="ts">
import { computed } from 'vue'
import CadastroLista from './comum/CadastroLista.vue'
import { apiOdata, type ApiCadastro, type CampoCadastro } from './comum/adminApi'
import { usePermissoes } from '@/composables/usePermissoes'

const { podeGeral } = usePermissoes()
const base = apiOdata('Etiquetas')
// Sem a permissão geral "Configurar marcadores", a lista é só de consulta (o servidor também recusa a escrita).
const api = computed<ApiCadastro>(() => podeGeral('configurarEtiquetas') ? base : { carregar: base.carregar })

/** Entidades que aceitam etiqueta (mesma lista do servidor: Etiqueta.EntidadesPermitidas). */
const ENTIDADES: { valor: string; rotulo: string }[] = [
  { valor: 'Cliente', rotulo: 'Cliente' }, { valor: 'PessoaContato', rotulo: 'Contato' }, { valor: 'Negocio', rotulo: 'Negócio' },
  { valor: 'Proposta', rotulo: 'Proposta' }, { valor: 'Atividade', rotulo: 'Atividade' },
]
const campos: CampoCadastro[] = [
  { chave: 'cor', rotulo: 'Cor', tipo: 'cor', lista: true, valorPadrao: '#06b6d4', ajuda: 'Formato #RRGGBB.' },
  { chave: 'nome', rotulo: 'Nome', tipo: 'texto', obrigatorio: true, maxLength: 100, lista: true },
  { chave: 'descricao', rotulo: 'Descrição', tipo: 'textarea', maxLength: 300, lista: true, largo: true },
  {
    chave: 'valePara', rotulo: 'Vale para', tipo: 'multi', lista: true, largo: true, opcoes: ENTIDADES, textoVazio: 'Todas as entidades',
    ajuda: 'Nenhuma marcada: a etiqueta vale para todas. As telas só oferecem a etiqueta nas entidades marcadas, e o servidor recusa as demais.',
  },
]
</script>

<template>
  <CadastroLista singular="Etiqueta" artigo="a" :api="api" :campos="campos" vazio="Nenhuma etiqueta cadastrada." />
</template>
