// Enums que "Automacoes@Fila" devolve como número (OData). A posição na lista é o valor do enum no servidor:
// TipoGatilho (Domain/Entidades/Automacoes/Automacao.cs), EntidadeAlvo (Domain/Entidades/Campos/Campo.cs) e
// StatusFila (Domain/Entidades/Automacoes/FilaAutomacao.cs). Ao acrescentar um valor no servidor, acrescente aqui na mesma posição
// (há testes nos dois lados: filaEnums.spec.ts e AceiteAutomacoesTests).

export const NOMES_STATUS_FILA = ['Pendente', 'EmExecucao', 'Concluido', 'Falha', 'FalhaDefinitiva', 'Cancelado']

export const NOMES_GATILHO = [
  'Criado', 'Editado', 'CampoAlterado', 'Removido', 'EtapaMudou', 'StatusMudou', 'Concluido', 'Vencido',
  'PropostaCriada', 'PropostaAprovada', 'PropostaEnviada', 'PropostaExpirada', 'EtiquetaAdicionada', 'Periodicamente',
  'PropostaVisualizada', 'PropostaVencendo', 'EtiquetaRemovida',
]

export const NOMES_ENTIDADE = [
  'Cliente', 'Negocio', 'Funil', 'EtapaFunil', 'Atividade', 'Produto', 'Empresa', 'Usuario', 'Equipe',
  'Departamento', 'Cargo', 'Proposta', 'ItemProposta', 'SecaoProposta', 'ParcelaProposta', 'PessoaContato',
]

/** Nome do enum a partir do número (ou do texto, se o servidor já mandar o nome). Número desconhecido volta como texto. */
export function nomeEnum(valor: unknown, lista: string[]): string {
  return typeof valor === 'number' ? (lista[valor] ?? String(valor)) : String(valor ?? '')
}
