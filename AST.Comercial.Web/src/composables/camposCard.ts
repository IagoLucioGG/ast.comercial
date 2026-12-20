/**
 * Campos exibidos no card do kanban (por funil). Chaves do sistema ou "campo:{id}" de campo personalizado de negócio.
 * Deve ser igual a CamposCardFunil no servidor. Funil sem configuração (lista vazia) usa o card padrão.
 */
export const MAX_CAMPOS_CARD = 6
export const PREFIXO_CAMPO_CARD = 'campo:'

/** Campos do sistema que o card sabe mostrar, com o rótulo da tela de configuração. */
export const CAMPOS_CARD_SISTEMA: { chave: string; rotulo: string }[] = [
  { chave: 'cliente', rotulo: 'Cliente' },
  { chave: 'responsavel', rotulo: 'Responsável' },
  { chave: 'saude', rotulo: 'Saúde' },
  { chave: 'valor', rotulo: 'Valor' },
  { chave: 'diasEtapa', rotulo: 'Dias na etapa' },
  { chave: 'etiquetas', rotulo: 'Etiquetas' },
  { chave: 'previsao', rotulo: 'Previsão de fechamento' },
  { chave: 'proximaAtividade', rotulo: 'Próxima atividade' },
  { chave: 'criadoEm', rotulo: 'Criado em' },
]

/** O card de antes da configuração: é o que vale com a lista vazia. */
export const CAMPOS_CARD_PADRAO = ['cliente', 'responsavel', 'saude', 'valor', 'diasEtapa', 'etiquetas']

export function idDoCampoCard(chave: string): number | null {
  if (!chave.startsWith(PREFIXO_CAMPO_CARD)) return null
  const n = Number(chave.slice(PREFIXO_CAMPO_CARD.length))
  return Number.isInteger(n) && n > 0 ? n : null
}

/** Ids dos campos personalizados escolhidos, na ordem do card. */
export function idsCamposPersonalizados(chaves: string[]): number[] {
  return chaves.map(idDoCampoCard).filter((n): n is number => n !== null)
}

/** Sem configuração própria? Então o card usa o desenho padrão. */
export const cardPadrao = (chaves: string[] | undefined | null): boolean => !chaves || chaves.length === 0

/** Os campos vão para o servidor como estão, sem repetidos nem em branco. */
export function normalizarCamposCard(chaves: string[]): string[] {
  return [...new Set(chaves.map((c) => c.trim()).filter(Boolean))].slice(0, MAX_CAMPOS_CARD)
}

export const mesmosCamposCard = (a: string[], b: string[]) => a.length === b.length && a.every((c, i) => c === b[i])
