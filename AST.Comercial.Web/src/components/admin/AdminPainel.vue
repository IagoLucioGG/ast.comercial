<script setup lang="ts">
import TabelaUsuarios from './TabelaUsuarios.vue'
import RegistroAtividades from './RegistroAtividades.vue'
import UsuariosIntegracao from './UsuariosIntegracao.vue'
import EquipesAdmin from './EquipesAdmin.vue'
import AutomacoesAdmin from './AutomacoesAdmin.vue'
import FilaProcessamento from './automacoes/FilaProcessamento.vue'
import FunisAdmin from './FunisAdmin.vue'
import EtiquetasAdmin from './EtiquetasAdmin.vue'
import AstAdmin from './AstAdmin.vue'
import IntegracoesAdmin from './IntegracoesAdmin.vue'
import IntegracoesProntasAdmin from './IntegracoesProntasAdmin.vue'
import DadosEmpresa from './DadosEmpresa.vue'
import CamposFormularios from './CamposFormularios.vue'
import FormulariosExternosAdmin from './FormulariosExternosAdmin.vue'
import ImportadorPloomes from './ImportadorPloomes.vue'
import ImportacaoAdmin from './importacao/ImportacaoAdmin.vue'
import DuplicadosAdmin from './duplicados/DuplicadosAdmin.vue'
import ModelosDocumentoAdmin from './ModelosDocumentoAdmin.vue'
import CargosAdmin from './CargosAdmin.vue'
import DepartamentosAdmin from './DepartamentosAdmin.vue'
import MoedasAdmin from './MoedasAdmin.vue'
import PerfisPermissoes from './permissoes/PerfisPermissoes.vue'
import FluxosAprovacaoAdmin from './aprovacoes/FluxosAprovacaoAdmin.vue'
import ListasPrecoPainel from '@/components/produtos/ListasPrecoPainel.vue'
import NumeracaoPropostasAdmin from './NumeracaoPropostasAdmin.vue'
import SegurancaAdmin from './SegurancaAdmin.vue'
import ModulosSistemaAdmin from './ModulosSistemaAdmin.vue'
import AparenciaAdmin from './AparenciaAdmin.vue'
import EmailsEnviadosAdmin from './EmailsEnviadosAdmin.vue'
import SuporteAdmin from './SuporteAdmin.vue'
import {
  OrigensAdmin, RamosAdmin, PortesAdmin, StatusClienteAdmin,
  MotivosPerdaAdmin, StatusNegocioAdmin, FamiliasProdutoAdmin, GruposProdutoAdmin, TiposAtividadeAdmin, TiposInteracaoAdmin,
} from './comum/cadastrosAux'

const props = defineProps<{ titulo: string; componente: string; categoria?: string }>()
defineEmits<{ fechar: [] }>()

const componentes: Record<string, any> = {
  TabelaUsuarios,
  RegistroAtividades,
  UsuariosIntegracao,
  Equipes: EquipesAdmin,
  Automacoes: AutomacoesAdmin,
  FilaProcessamento,
  Funis: FunisAdmin,
  Etiquetas: EtiquetasAdmin,
  Ast: AstAdmin,
  Integracoes: IntegracoesAdmin,
  IntegracoesProntas: IntegracoesProntasAdmin,
  DadosEmpresa,
  CamposFormularios,
  FormulariosExternos: FormulariosExternosAdmin,
  ImportadorPloomes,
  ImportacaoDados: ImportacaoAdmin,
  Duplicados: DuplicadosAdmin,
  ModelosDocumentos: ModelosDocumentoAdmin,
  Cargos: CargosAdmin,
  Departamentos: DepartamentosAdmin,
  Moedas: MoedasAdmin,
  Perfis: PerfisPermissoes,
  FluxosAprovacao: FluxosAprovacaoAdmin,
  ListasPreco: ListasPrecoPainel,
  NumeracaoPropostas: NumeracaoPropostasAdmin,
  Seguranca: SegurancaAdmin,
  ModulosSistema: ModulosSistemaAdmin,
  Aparencia: AparenciaAdmin,
  EmailsEnviados: EmailsEnviadosAdmin,
  Suporte: SuporteAdmin,
  Origens: OrigensAdmin,
  Ramos: RamosAdmin,
  Portes: PortesAdmin,
  StatusCliente: StatusClienteAdmin,
  MotivosPerda: MotivosPerdaAdmin,
  TiposAtividade: TiposAtividadeAdmin,
  TiposInteracao: TiposInteracaoAdmin,
  StatusNegocio: StatusNegocioAdmin,
  FamiliasProduto: FamiliasProdutoAdmin,
  GruposProduto: GruposProdutoAdmin,
}
</script>

<template>
  <div class="admin-painel">
    <div class="painel-header">
      <button class="btn-voltar" type="button" aria-label="Voltar para Configurações" title="Voltar para Configurações" @click="$emit('fechar')">
        <i class="mdi mdi-arrow-left" aria-hidden="true"></i>
      </button>
      <div>
        <nav class="painel-trilha" aria-label="Navegação">
          <button type="button" @click="$emit('fechar')">Configurações</button>
          <template v-if="categoria"><i class="mdi mdi-chevron-right" aria-hidden="true"></i><span>{{ categoria }}</span></template>
        </nav>
        <h2 class="painel-titulo">{{ titulo }}</h2>
      </div>
    </div>
    <div class="painel-content">
      <component v-if="componentes[props.componente]" :is="componentes[props.componente]" />
      <p v-else class="placeholder">Conteúdo de "{{ titulo }}" em construção</p>
    </div>
  </div>
</template>

<style scoped>
.admin-painel {
  position: relative;
  height: 100%;
  min-height: 0;
  background: var(--bg-primary);
  display: flex;
  flex-direction: column;
  animation: slideIn 0.2s ease;
}

@keyframes slideIn {
  from { opacity: 0; }
  to { opacity: 1; }
}

.painel-header {
  display: flex;
  align-items: center;
  gap: 12px;
  padding: 16px 24px;
  border-bottom: 1px solid var(--border);
}

.btn-voltar {
  width: 36px;
  height: 36px;
  border-radius: 8px;
  border: 1px solid var(--border);
  background: var(--bg-surface);
  color: var(--text-secondary);
  cursor: pointer;
  display: flex;
  align-items: center;
  justify-content: center;
  transition: background 0.15s;
}

.btn-voltar:hover {
  background: var(--bg-elevated);
  color: var(--text-primary);
}

.btn-voltar .mdi { font-size: 18px; }

.painel-trilha { display: flex; align-items: center; gap: 2px; font-size: 12px; color: var(--text-muted); }
.painel-trilha button { border: 0; background: none; padding: 0; color: var(--text-muted); font: inherit; cursor: pointer; }
.painel-trilha button:hover { color: var(--accent); text-decoration: underline; }
.painel-trilha .mdi { font-size: 14px; }

.painel-titulo {
  margin: 0;
  font-size: 18px;
  font-weight: 600;
  color: var(--text-primary);
}

.painel-content {
  flex: 1;
  padding: 16px;
  overflow-y: auto;
  overflow-y: auto;
}

.placeholder {
  color: var(--text-muted);
  font-size: 14px;
}
</style>
