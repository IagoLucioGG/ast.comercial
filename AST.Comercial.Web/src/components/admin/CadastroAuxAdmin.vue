<script setup lang="ts">
// Listas de apoio configuráveis (origens, ramos, portes, status de cliente, motivos de perda,
// status de negócio, famílias e grupos de produto, tipos de atividade). Backend: odata/AdminCadastros/{tipo}.
import { computed } from 'vue'
import CadastroLista from './comum/CadastroLista.vue'
import { apiCadastroAux, type ApiCadastro, type CampoCadastro } from './comum/adminApi'
import { recarregarTiposAtividade } from '@/composables/useTiposAtividade'
import { recarregarTiposInteracao } from '@/composables/useTiposInteracao'

type Tipo = 'origens' | 'ramos' | 'portes' | 'status-cliente' | 'motivos-perda' | 'status-negocio' | 'familias-produto' | 'grupos-produto' | 'tipos-atividade' | 'tipos-interacao'
const props = defineProps<{ tipo: Tipo }>()

const nome = (rotulo = 'Nome'): CampoCadastro => ({ chave: 'nome', rotulo, tipo: 'texto', obrigatorio: true, maxLength: 150, lista: true })
const ordem: CampoCadastro = { chave: 'ordem', rotulo: 'Ordem', tipo: 'numero', lista: true, valorPadrao: 0, ajuda: 'Menor número aparece primeiro.' }
const cor: CampoCadastro = { chave: 'cor', rotulo: 'Cor', tipo: 'cor', lista: true, valorPadrao: '#06b6d4', ajuda: 'Formato #RRGGBB.' }
const padrao: CampoCadastro = { chave: 'padrao', rotulo: 'Padrão', tipo: 'checkbox', lista: true, ajuda: 'Só um registro pode ser o padrão.' }

/** Ícones oferecidos para os tipos de atividade (Material Design Icons). */
const ICONES_ATIVIDADE: [string, string][] = [
  ['mdi-checkbox-marked-circle-outline', 'Tarefa'], ['mdi-phone-outline', 'Telefone'], ['mdi-email-outline', 'E-mail'],
  ['mdi-account-group-outline', 'Reunião'], ['mdi-note-text-outline', 'Nota'], ['mdi-whatsapp', 'WhatsApp'],
  ['mdi-video-outline', 'Videochamada'], ['mdi-car-outline', 'Visita'], ['mdi-map-marker-outline', 'Local'],
  ['mdi-presentation', 'Apresentação'], ['mdi-file-document-outline', 'Documento'], ['mdi-file-sign', 'Contrato'],
  ['mdi-currency-usd', 'Financeiro'], ['mdi-truck-outline', 'Entrega'], ['mdi-tools', 'Suporte técnico'],
  ['mdi-school-outline', 'Treinamento'], ['mdi-coffee-outline', 'Café'], ['mdi-silverware-fork-knife', 'Almoço'],
  ['mdi-calendar-outline', 'Agenda'], ['mdi-bell-outline', 'Lembrete'], ['mdi-message-text-outline', 'Mensagem'],
  ['mdi-linkedin', 'LinkedIn'], ['mdi-star-outline', 'Destaque'], ['mdi-flag-outline', 'Marco'],
]

interface Config { singular: string; artigo: 'o' | 'a'; vazio: string; campos: (itens: Record<string, unknown>[]) => CampoCadastro[] }

const configs: Record<Tipo, Config> = {
  origens: { singular: 'Origem', artigo: 'a', vazio: 'Nenhuma origem cadastrada.', campos: () => [nome(), { chave: 'descricao', rotulo: 'Descrição', tipo: 'textarea', maxLength: 300, lista: true }, ordem] },
  ramos: { singular: 'Ramo de atividade', artigo: 'o', vazio: 'Nenhum ramo cadastrado.', campos: () => [nome(), ordem] },
  portes: { singular: 'Porte', artigo: 'o', vazio: 'Nenhum porte cadastrado.', campos: () => [nome(), ordem] },
  'status-cliente': { singular: 'Status de cliente', artigo: 'o', vazio: 'Nenhum status cadastrado.', campos: () => [nome(), cor, ordem, padrao] },
  'motivos-perda': {
    singular: 'Motivo de perda', artigo: 'o', vazio: 'Nenhum motivo cadastrado.',
    campos: () => [nome(), { chave: 'funis', rotulo: 'Vale para os funis', tipo: 'multi', lista: true, largo: true, opcoes: funis.value, textoVazio: 'Todos os funis', ajuda: 'Nenhum marcado: vale para todos os funis. Ao perder um negócio, só aparecem os motivos do funil dele.' }, ordem],
  },
  'status-negocio': {
    singular: 'Status de negócio', artigo: 'o', vazio: 'Nenhum status cadastrado.',
    campos: () => [
      nome(), cor,
      { chave: 'tipoBase', rotulo: 'Tipo base', tipo: 'select', lista: true, obrigatorio: true, valorPadrao: 'Aberto', opcoes: [{ valor: 'Aberto', rotulo: 'Aberto' }, { valor: 'Ganho', rotulo: 'Ganho' }, { valor: 'Perdido', rotulo: 'Perdido' }], ajuda: 'Define se o status representa um negócio aberto, ganho ou perdido.' },
      ordem, padrao,
    ],
  },
  'familias-produto': { singular: 'Família de produto', artigo: 'a', vazio: 'Nenhuma família cadastrada.', campos: () => [nome(), ordem] },
  'tipos-atividade': {
    singular: 'Tipo de atividade', artigo: 'o', vazio: 'Nenhum tipo cadastrado.',
    campos: () => [
      nome(),
      { chave: 'icone', rotulo: 'Ícone', tipo: 'icone', lista: true, largo: true, valorPadrao: ICONES_ATIVIDADE[0]![0], opcoes: ICONES_ATIVIDADE.map(([valor, rotulo]) => ({ valor, rotulo })) },
      cor, ordem,
      { ...padrao, ajuda: 'Usado quando a atividade é criada sem escolher o tipo. Só um tipo pode ser o padrão.' },
    ],
  },
  'tipos-interacao': {
    singular: 'Tipo de interação', artigo: 'o', vazio: 'Nenhum tipo cadastrado.',
    campos: () => [
      nome(),
      { chave: 'icone', rotulo: 'Ícone', tipo: 'icone', lista: true, largo: true, valorPadrao: ICONES_ATIVIDADE[4]![0], opcoes: ICONES_ATIVIDADE.map(([valor, rotulo]) => ({ valor, rotulo })) },
      cor, ordem,
      { ...padrao, ajuda: 'Usado quando o registro de interação é criado sem escolher o tipo. Só um tipo pode ser o padrão.' },
    ],
  },
  'grupos-produto': {
    singular: 'Grupo de produto', artigo: 'o', vazio: 'Nenhum grupo cadastrado.',
    campos: () => [nome(), { chave: 'familiaProdutoId', rotulo: 'Família', tipo: 'select', lista: true, opcoes: familias.value }, ordem],
  },
}

// Famílias para o select de grupos (carregadas só nesse tipo).
import { ref, onMounted } from 'vue'
import { odataRequest } from '@/services/api'
const familias = ref<{ valor: number; rotulo: string }[]>([])
const funis = ref<{ valor: number; rotulo: string }[]>([])
onMounted(async () => {
  if (props.tipo === 'motivos-perda') {
    try {
      const r = await odataRequest<{ value: { Id: number; Nome: string }[] }>('GET', 'Funis?$select=Id,Nome&$orderby=Ordem asc,Id asc&$top=100')
      funis.value = r.value.map((f) => ({ valor: f.Id, rotulo: f.Nome }))
    } catch { /* sem funis, o motivo vale para todos */ }
    return
  }
  if (props.tipo !== 'grupos-produto') return
  try {
    const r = await odataRequest<{ id: number; nome: string }[]>('GET', 'AdminCadastros/familias-produto')
    familias.value = r.map((f) => ({ valor: f.id, rotulo: f.nome }))
  } catch { /* o select fica vazio; a lista principal mostra o erro próprio */ }
})

const cfg = computed(() => configs[props.tipo])
// Tipos de atividade e de interação ficam em cache nas telas: recarrega depois de qualquer alteração.
function comRecarga(api: ApiCadastro): ApiCadastro {
  const recarregar = props.tipo === 'tipos-interacao' ? recarregarTiposInteracao : recarregarTiposAtividade
  const depois = async <T>(p: Promise<T>) => { const r = await p; void recarregar().catch(() => {}); return r }
  return {
    carregar: api.carregar,
    criar: api.criar && ((d) => depois(api.criar!(d))),
    atualizar: api.atualizar && ((id, d) => depois(api.atualizar!(id, d))),
    remover: api.remover && ((id) => depois(api.remover!(id))),
  }
}
const api = computed(() => props.tipo === 'tipos-atividade' || props.tipo === 'tipos-interacao' ? comRecarga(apiCadastroAux(props.tipo)) : apiCadastroAux(props.tipo))
</script>

<template>
  <CadastroLista
    :key="tipo"
    :singular="cfg.singular"
    :artigo="cfg.artigo"
    :api="api"
    :campos="cfg.campos"
    :vazio="cfg.vazio"
  />
</template>
