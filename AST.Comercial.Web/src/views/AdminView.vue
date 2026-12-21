<script setup lang="ts">
import { computed, ref } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import AdminPainel from '@/components/admin/AdminPainel.vue'
import { usePermissoes, type ModuloSistema } from '@/composables/usePermissoes'

const route = useRoute()
const router = useRouter()
const painelAtivo = computed(() => route.params.painel as string | undefined)

interface AdminItem {
  icon: string
  label: string
  /** Chave do mapa de componentes em AdminPainel.vue. */
  componente: string
  slug: string
  /** Módulo do sistema: desligado para a empresa, o item some. */
  modulo?: ModuloSistema
  /** Para a busca e a dica ao passar o mouse. */
  descricao: string
}

interface AdminCategoria {
  titulo: string
  icon: string
  items: AdminItem[]
}

// Organização espelhada na administração da Ploomes (Geral, Usuários, Propostas e vendas, Integrações),
// com os cadastros auxiliares reunidos em "Opções pré-cadastradas".
const todasCategorias: AdminCategoria[] = [
  {
    titulo: 'Geral',
    icon: 'mdi-cog-outline',
    items: [
      { icon: 'mdi-domain', label: 'Dados da empresa', componente: 'DadosEmpresa', slug: 'dados-empresa', descricao: 'Nome, CNPJ, logotipo e vendas integradas ao ERP' },
      { icon: 'mdi-palette-outline', label: 'Aparência', componente: 'Aparencia', slug: 'aparencia', descricao: 'Logo, favicon, cores e nome do sistema no menu, nas páginas públicas e nos e-mails' },
      { icon: 'mdi-email-fast-outline', label: 'E-mails enviados', componente: 'EmailsEnviados', slug: 'emails-enviados', descricao: 'Cópia oculta dos e-mails do sistema e registro do que foi enviado' },
      { icon: 'mdi-form-select', label: 'Campos e formulários', componente: 'CamposFormularios', slug: 'campos-formularios', descricao: 'Campos personalizados, obrigatórios, fórmulas e formulários de cadastro' },
      { icon: 'mdi-form-textbox', label: 'Formulários externos', componente: 'FormulariosExternos', slug: 'formularios-externos', descricao: 'Páginas públicas que criam cliente, contato e negócio: link, código para incorporar e envios recentes' },
      { icon: 'mdi-filter-outline', label: 'Funis', componente: 'Funis', slug: 'funis', descricao: 'Etapas, regras para ganhar e perder, checklists' },
      { icon: 'mdi-auto-fix', label: 'Automações', componente: 'Automacoes', slug: 'automacoes', descricao: 'Gatilhos, filtros e ações automáticas' },
      { icon: 'mdi-timer-sand', label: 'Automações em execução', componente: 'FilaProcessamento', slug: 'fila-automacoes', descricao: 'Fila de processamento: execuções das automações que estão pendentes ou falharam' },
      { icon: 'mdi-view-module-outline', label: 'Módulos do sistema', componente: 'ModulosSistema', slug: 'modulos', descricao: 'Ligar e desligar módulos para a empresa toda: atividades, propostas, pedidos, produtos, metas, relatórios, aprovações e Ast' },
      { icon: 'mdi-creation', label: 'Ast (IA)', componente: 'Ast', slug: 'ast', modulo: 'ast', descricao: 'Modelo, token e comportamento do assistente de IA' },
    ],
  },
  {
    titulo: 'Usuários',
    icon: 'mdi-account-group-outline',
    items: [
      { icon: 'mdi-account-multiple-outline', label: 'Tabela de usuários', componente: 'TabelaUsuarios', slug: 'usuarios', descricao: 'Criar, editar, desativar e redefinir senha' },
      { icon: 'mdi-account-supervisor', label: 'Equipes de usuários', componente: 'Equipes', slug: 'equipes', descricao: 'Equipes, líderes e membros' },
      { icon: 'mdi-shield-account-outline', label: 'Perfis de usuário', componente: 'Perfis', slug: 'perfis', descricao: 'Perfis personalizados e permissões: ver, criar, editar, excluir, escopo' },
      { icon: 'mdi-briefcase-outline', label: 'Cargos', componente: 'Cargos', slug: 'cargos', descricao: 'Cargos dos usuários' },
      { icon: 'mdi-sitemap-outline', label: 'Departamentos', componente: 'Departamentos', slug: 'departamentos', descricao: 'Departamentos dos usuários' },
      { icon: 'mdi-shield-lock-outline', label: 'Segurança', componente: 'Seguranca', slug: 'seguranca', descricao: 'Política de senha (tamanho, validade, histórico) e verificação em duas etapas' },
      { icon: 'mdi-lifebuoy', label: 'Acesso do suporte', componente: 'Suporte', slug: 'acesso-suporte', descricao: 'Liberar o suporte da plataforma por tempo limitado, revogar e consultar o registro de acessos' },
      { icon: 'mdi-history', label: 'Registro de alterações', componente: 'RegistroAtividades', slug: 'atividades', descricao: 'Registros de auditoria: quem alterou o quê e os acessos ao sistema' },
    ],
  },
  {
    titulo: 'Propostas e vendas',
    icon: 'mdi-file-document-outline',
    items: [
      { icon: 'mdi-file-document-multiple-outline', label: 'Modelos de documento', componente: 'ModelosDocumentos', slug: 'modelos-documentos', descricao: 'Modelos de proposta e documentos' },
      { icon: 'mdi-numeric', label: 'Numeração de propostas', componente: 'NumeracaoPropostas', slug: 'numeracao-propostas', modulo: 'propostas', descricao: 'Prefixo e próximo número de propostas e documentos (PRO-252-1)' },
      { icon: 'mdi-shield-check-outline', label: 'Fluxos de aprovação', componente: 'FluxosAprovacao', slug: 'fluxos-aprovacao', modulo: 'aprovacoes', descricao: 'Quem aprova propostas e em que condições (desconto, valor)' },
      { icon: 'mdi-tag-multiple-outline', label: 'Listas de preço', componente: 'ListasPreco', slug: 'listas-preco', modulo: 'produtos', descricao: 'Preços por lista, moeda e vigência; a lista padrão sugere o preço no negócio' },
    ],
  },
  {
    titulo: 'Integrações',
    icon: 'mdi-connection',
    items: [
      { icon: 'mdi-puzzle-outline', label: 'Integrações e aplicativos', componente: 'Integracoes', slug: 'integracoes', descricao: 'ERP, webhooks e fluxos de integração' },
      { icon: 'mdi-lightning-bolt-outline', label: 'Integrações prontas', componente: 'IntegracoesProntas', slug: 'integracoes-prontas', descricao: 'RD Station, chaves de API e hooks para Zapier, Make e n8n' },
      { icon: 'mdi-account-convert-outline', label: 'Usuários de integração', componente: 'UsuariosIntegracao', slug: 'usuarios-integracao', descricao: 'Tokens de acesso para sistemas externos' },
      { icon: 'mdi-database-import-outline', label: 'Importação de dados', componente: 'ImportacaoDados', slug: 'importacao-dados', descricao: 'Importar clientes, contatos, negócios e produtos de planilha' },
      { icon: 'mdi-cloud-download-outline', label: 'Importar da Ploomes', componente: 'ImportadorPloomes', slug: 'importar-ploomes', descricao: 'Trazer os dados da conta Ploomes' },
    ],
  },
  {
    titulo: 'Gestão de dados',
    icon: 'mdi-database-cog-outline',
    items: [
      { icon: 'mdi-call-merge', label: 'Duplicados', componente: 'Duplicados', slug: 'duplicados', descricao: 'Encontrar e mesclar clientes e contatos duplicados' },
    ],
  },
  {
    titulo: 'Opções pré-cadastradas',
    icon: 'mdi-format-list-bulleted',
    items: [
      { icon: 'mdi-account-arrow-right-outline', label: 'Origens de contato', componente: 'Origens', slug: 'origens', descricao: 'Clientes: de onde o cliente veio' },
      { icon: 'mdi-factory', label: 'Ramos de atividade', componente: 'Ramos', slug: 'ramos', descricao: 'Clientes: segmento' },
      { icon: 'mdi-office-building-outline', label: 'Portes de empresa', componente: 'Portes', slug: 'portes', descricao: 'Clientes: tamanho da empresa' },
      { icon: 'mdi-list-status', label: 'Status de cliente', componente: 'StatusCliente', slug: 'status-cliente', descricao: 'Clientes: situação do cadastro' },
      { icon: 'mdi-flag-variant-outline', label: 'Status de negócio', componente: 'StatusNegocio', slug: 'status-negocio', descricao: 'Negócios: em aberto, ganho, perdido' },
      { icon: 'mdi-thumb-down-outline', label: 'Motivos de perda', componente: 'MotivosPerda', slug: 'motivos-perda', descricao: 'Negócios: por que o negócio foi perdido' },
      { icon: 'mdi-calendar-check-outline', label: 'Tipos de atividade', componente: 'TiposAtividade', slug: 'tipos-atividade', descricao: 'Atividades: tarefa, ligação, reunião e os que você criar' },
      { icon: 'mdi-message-text-clock-outline', label: 'Tipos de interação', componente: 'TiposInteracao', slug: 'tipos-interacao', descricao: 'Histórico: ligação feita, visita, WhatsApp e os que você criar' },
      { icon: 'mdi-tag-multiple-outline', label: 'Etiquetas', componente: 'Etiquetas', slug: 'etiquetas', descricao: 'Marcadores coloridos dos registros' },
      { icon: 'mdi-folder-outline', label: 'Famílias de produto', componente: 'FamiliasProduto', slug: 'familias-produto', modulo: 'produtos', descricao: 'Produtos: agrupamento principal' },
      { icon: 'mdi-folder-multiple-outline', label: 'Grupos de produto', componente: 'GruposProduto', slug: 'grupos-produto', modulo: 'produtos', descricao: 'Produtos: subgrupos' },
      { icon: 'mdi-currency-usd', label: 'Moedas', componente: 'Moedas', slug: 'moedas', descricao: 'Moedas aceitas e moeda padrão' },
    ],
  },
]

// Módulo desligado para a empresa: os itens de configuração dele somem.
const { moduloAtivo } = usePermissoes()
const categorias = computed(() => todasCategorias
  .map((c) => ({ ...c, items: c.items.filter((i) => !i.modulo || moduloAtivo(i.modulo)) }))
  .filter((c) => c.items.length))

// Links antigos continuam funcionando.
const ALIAS: Record<string, string> = { papeis: 'perfis', permissoes: 'perfis' }

const painelInfo = computed(() => {
  const slug = painelAtivo.value ? (ALIAS[painelAtivo.value] ?? painelAtivo.value) : undefined
  if (!slug) return null
  for (const cat of categorias.value) {
    const item = cat.items.find((i) => i.slug === slug)
    if (item) return { ...item, categoria: cat.titulo }
  }
  return null
})

// ---- busca
const busca = ref('')
const normalizar = (s: string) => s.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase()
const termos = computed(() => normalizar(busca.value.trim()).split(/\s+/).filter(Boolean))
const filtradas = computed(() => {
  if (!termos.value.length) return categorias.value
  return categorias.value
    .map((c) => ({
      ...c,
      items: c.items.filter((i) => {
        const texto = normalizar(`${i.label} ${i.descricao} ${c.titulo}`)
        return termos.value.every((t) => texto.includes(t))
      }),
    }))
    .filter((c) => c.items.length)
})
const totalResultados = computed(() => filtradas.value.reduce((n, c) => n + c.items.length, 0))

function abrirPainel(item: AdminItem) {
  router.push({ name: 'admin-painel', params: { painel: item.slug } })
}
function abrirPrimeiro() {
  const primeiro = filtradas.value[0]?.items[0]
  if (primeiro) abrirPainel(primeiro)
}
function fecharPainel() {
  router.push({ name: 'admin' })
}
</script>

<template>
  <div class="cfg">
    <template v-if="!painelInfo">
      <header class="cfg-topo">
        <div class="cfg-topo-txt">
          <h1><i class="mdi mdi-cog-outline" aria-hidden="true"></i> Configurações</h1>
          <p>Tudo o que define como o AST Comercial funciona na sua empresa: usuários e permissões, funis, campos, automações e integrações.</p>
        </div>
        <div class="cfg-busca">
          <i class="mdi mdi-magnify" aria-hidden="true"></i>
          <input
            v-model="busca" type="search" placeholder="Buscar configuração (ex.: motivo, permissão, funil)"
            aria-label="Buscar configuração" @keydown.enter.prevent="abrirPrimeiro" @keydown.esc="busca = ''"
          />
        </div>
      </header>

      <p v-if="termos.length" class="cfg-resultado" role="status">
        {{ totalResultados === 0 ? 'Nenhuma configuração encontrada.' : `${totalResultados} ${totalResultados === 1 ? 'resultado' : 'resultados'}. Enter abre o primeiro.` }}
      </p>

      <div class="cfg-grade">
        <section v-for="cat in filtradas" :key="cat.titulo" class="cfg-painel" :aria-labelledby="`cfg-${cat.titulo}`">
          <h2 :id="`cfg-${cat.titulo}`" class="cfg-painel-titulo">{{ cat.titulo }}</h2>
          <ul class="cfg-lista">
            <li v-for="item in cat.items" :key="item.slug">
              <button type="button" class="cfg-item" :title="item.descricao" @click="abrirPainel(item)">
                <i class="mdi" :class="item.icon" aria-hidden="true"></i>
                <span>{{ item.label }}</span>
              </button>
            </li>
          </ul>
        </section>
      </div>
    </template>

    <AdminPainel
      v-else
      :titulo="painelInfo.label"
      :categoria="painelInfo.categoria"
      :componente="painelInfo.componente"
      @fechar="fecharPainel"
    />
  </div>
</template>

<style scoped>
.cfg { position: relative; height: 100%; display: flex; flex-direction: column; gap: 16px; }

.cfg-topo {
  display: flex; align-items: center; justify-content: space-between; gap: 20px; flex-wrap: wrap;
  padding: 18px 22px; border: 1px solid var(--border); border-radius: 12px;
  background: linear-gradient(120deg, var(--accent-soft), var(--bg-surface) 70%);
}
.cfg-topo-txt { min-width: 260px; flex: 1; }
.cfg-topo h1 { margin: 0; display: flex; align-items: center; gap: 8px; font-size: 18px; font-weight: 600; color: var(--text-primary); }
.cfg-topo h1 .mdi { color: var(--accent); font-size: 22px; }
.cfg-topo p { margin: 4px 0 0; font-size: 13px; color: var(--text-secondary); }

.cfg-busca { position: relative; flex: 0 1 380px; min-width: 240px; }
.cfg-busca .mdi { position: absolute; left: 11px; top: 50%; transform: translateY(-50%); color: var(--text-muted); font-size: 17px; pointer-events: none; }
.cfg-busca input {
  width: 100%; padding: 9px 12px 9px 34px; border: 1px solid var(--border); border-radius: 8px;
  background: var(--bg-surface); color: var(--text-primary); font-size: 13px; font-family: inherit; outline: none;
}
.cfg-busca input:focus { border-color: var(--accent); box-shadow: 0 0 0 3px var(--accent-soft); }

.cfg-resultado { margin: -4px 0 0; font-size: 12px; color: var(--text-muted); }

.cfg-grade {
  display: grid; grid-template-columns: repeat(auto-fill, minmax(220px, 1fr)); gap: 16px; align-items: start;
}
.cfg-painel { border: 1px solid var(--border); border-radius: 10px; background: var(--bg-surface); overflow: hidden; }
.cfg-painel-titulo {
  margin: 0; padding: 10px 14px; font-size: 13px; font-weight: 600; color: var(--text-secondary);
  background: var(--bg-secondary); border-bottom: 1px solid var(--border);
}
.cfg-lista { list-style: none; margin: 0; padding: 4px 0; }
.cfg-item {
  width: 100%; display: flex; align-items: center; gap: 10px; padding: 8px 14px; border: 0; background: transparent;
  color: var(--text-primary); font-size: 13px; font-family: inherit; text-align: left; cursor: pointer;
}
.cfg-item .mdi { font-size: 17px; color: var(--accent); flex-shrink: 0; }
.cfg-item span { min-width: 0; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.cfg-item:hover { background: var(--accent-soft); color: var(--accent); }
.cfg-item:focus-visible { outline: 2px solid var(--accent); outline-offset: -2px; }
</style>
