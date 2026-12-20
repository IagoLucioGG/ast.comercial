export type Metrica = 'ValorGanho' | 'QuantidadeGanhos' | 'NegociosCriados' | 'AtividadesConcluidas' | 'PropostasAprovadas' | 'Personalizada'

export const METRICAS: { valor: Metrica; rotulo: string; monetaria: boolean; unidade: string }[] = [
  { valor: 'ValorGanho', rotulo: 'Valor ganho', monetaria: true, unidade: '' },
  { valor: 'QuantidadeGanhos', rotulo: 'Negócios ganhos', monetaria: false, unidade: 'negócios' },
  { valor: 'NegociosCriados', rotulo: 'Negócios criados', monetaria: false, unidade: 'negócios' },
  { valor: 'AtividadesConcluidas', rotulo: 'Atividades concluídas', monetaria: false, unidade: 'atividades' },
  { valor: 'PropostasAprovadas', rotulo: 'Propostas aprovadas', monetaria: false, unidade: 'propostas' },
  { valor: 'Personalizada', rotulo: 'Personalizada', monetaria: false, unidade: '' },
]

export interface PontoMeta { data: string; acumulado: number | null; alvoLinear: number }
export interface RankingMeta { usuarioId: number; nome: string; realizado: number }

export interface ProgressoMeta {
  id: number
  nome: string
  metrica: Metrica
  escopo: 'usuario' | 'equipe' | 'empresa'
  alvo: number
  realizado: number
  percentual: number
  projecao: number | null
  percentualProjetado: number | null
  noRitmo: boolean
  moedaId: number | null
  moedaSimbolo: string | null
  moedaCodigo: string | null
  usuarioId: number | null
  usuarioNome: string | null
  equipeId: number | null
  equipeNome: string | null
  funilId: number | null
  funilNome: string | null
  inicio: string
  fim: string
  diasTotais: number
  diasDecorridos: number
  serie: PontoMeta[]
  ranking: RankingMeta[]
  /** Cor da meta (#rrggbb) e, nas personalizadas, a definição: entidade, agregação, campos e filtros (JSON). */
  cor?: string | null
  entidade?: string | null
  agregacao?: string | null
  campoValor?: string | null
  campoData?: string | null
  filtrosJson?: string | null
}

export function infoMetrica(m: Metrica) {
  return METRICAS.find((x) => x.valor === m) ?? METRICAS[0]!
}

/** Formata um número da meta: com símbolo da moeda quando monetária, inteiro/decimal simples nas demais. */
export function formatarValor(valor: number, p: Pick<ProgressoMeta, 'metrica' | 'moedaSimbolo' | 'moedaCodigo'> & { moedaId?: number | null }): string {
  // Personalizada é monetária quando tem moeda (soma ou média de um campo de valor).
  if (infoMetrica(p.metrica).monetaria || (p.metrica === 'Personalizada' && p.moedaId != null)) {
    const n = valor.toLocaleString('pt-BR', { minimumFractionDigits: 2, maximumFractionDigits: 2 })
    return `${p.moedaSimbolo ?? p.moedaCodigo ?? ''} ${n}`.trim()
  }
  return valor.toLocaleString('pt-BR', { maximumFractionDigits: 1 })
}

/** Iniciais pela primeira letra do nome, ignorando prefixo entre colchetes. */
export function iniciais(nome: string): string {
  const limpo = nome.replace(/^\s*\[[^\]]*\]\s*/, '').trim()
  const partes = limpo.split(/\s+/).filter(Boolean)
  if (!partes.length) return '?'
  const a = partes[0]![0] ?? ''
  const b = partes.length > 1 ? (partes[partes.length - 1]![0] ?? '') : ''
  return (a + b).toUpperCase()
}

export interface OpcaoCatalogo { valor: string; rotulo: string }
export interface CampoCatalogo {
  chave: string; rotulo: string; tipo: string; monetario: boolean; referencia: string | null
  operadores: string[]; opcoes: OpcaoCatalogo[] | null
}
/** Campos que uma meta personalizada pode usar numa entidade (GET api/metas/catalogo). */
export interface EntidadeCatalogoMeta {
  chave: string; rotulo: string; agregacoes: string[]; aceitaFunil: boolean; periodoCampoPadrao: string | null
  camposValor: CampoCatalogo[]; camposFiltro: CampoCatalogo[]; camposPeriodo: CampoCatalogo[]
}
export interface FiltroMeta { campo: string; operador: string; valor: string | number | boolean | null }

export const ROTULOS_AGREGACAO: Record<string, string> = { Contagem: 'Contagem', Soma: 'Soma', Media: 'Média' }
export const ROTULOS_OPERADOR: Record<string, string> = {
  eq: 'é igual a', ne: 'é diferente de', gt: 'maior que', gte: 'maior ou igual a', lt: 'menor que', lte: 'menor ou igual a',
  contem: 'contém', nulo: 'está vazio', naonulo: 'está preenchido',
}
const ROTULOS_ENTIDADE: Record<string, string> = { Negocio: 'negócios', Atividade: 'atividades', Proposta: 'propostas', Cliente: 'clientes' }

/** Resumo de uma meta personalizada, ex.: "Soma de negócios". Nas demais, o nome da métrica. */
export function descreverMeta(m: Pick<ProgressoMeta, 'metrica' | 'entidade' | 'agregacao'>): string {
  if (m.metrica !== 'Personalizada') return infoMetrica(m.metrica).rotulo
  const ent = ROTULOS_ENTIDADE[m.entidade ?? ''] ?? 'registros'
  return `${ROTULOS_AGREGACAO[m.agregacao ?? ''] ?? 'Contagem'} de ${ent}`
}

/** Lê os filtros gravados na meta (JSON); valores inválidos viram lista vazia. */
export function lerFiltrosMeta(json: string | null | undefined): FiltroMeta[] {
  if (!json) return []
  try {
    const l = JSON.parse(json) as unknown
    return Array.isArray(l) ? (l as FiltroMeta[]).filter((f) => f && typeof f.campo === 'string') : []
  } catch { return [] }
}
