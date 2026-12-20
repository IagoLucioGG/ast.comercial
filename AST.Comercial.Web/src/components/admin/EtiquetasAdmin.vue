<script setup lang="ts">
import { computed } from 'vue'
import CadastroLista from './comum/CadastroLista.vue'
import { apiOdata, type ApiCadastro, type CampoCadastro } from './comum/adminApi'
import { usePermissoes } from '@/composables/usePermissoes'

const { podeGeral } = usePermissoes()
const base = apiOdata('Etiquetas')
// Sem a permissão geral "Configurar marcadores", a lista é só de consulta (o servidor também recusa a escrita).
const api = computed<ApiCadastro>(() => podeGeral('configurarEtiquetas') ? base : { carregar: base.carregar })

const campos: CampoCadastro[] = [
  { chave: 'cor', rotulo: 'Cor', tipo: 'cor', lista: true, valorPadrao: '#06b6d4', ajuda: 'Formato #RRGGBB.' },
  { chave: 'nome', rotulo: 'Nome', tipo: 'texto', obrigatorio: true, maxLength: 100, lista: true },
]
</script>

<template>
  <CadastroLista singular="Etiqueta" artigo="a" :api="api" :campos="campos" vazio="Nenhuma etiqueta cadastrada." />
</template>
