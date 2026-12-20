// Lógica pura dos tipos de campo Duração, Cor, Data relativa, Consentimento e Assinatura (sem tela nem rede).
// As regras espelham as do servidor (TiposRarosCampo.cs); o servidor sempre confere de novo.

export const TIPOS_RAROS = ['Duracao', 'Cor', 'DataRelativa', 'Consentimento', 'Assinatura'] as const
export const ehTipoRaro = (tipo: string | undefined | null): boolean => !!tipo && (TIPOS_RAROS as readonly string[]).includes(tipo)

/** Teto de 99.999 horas, como no servidor. */
export const MAXIMO_MINUTOS = 99_999 * 60 + 59

/**
 * Minutos de uma duração digitada: "90", "1:30", "1h30", "1h 30min", "45min", "2h". Nulo se não for válida
 * (minutos acima de 59 depois de "h" ou ":", negativa, texto solto ou acima do teto).
 */
export function lerDuracao(texto: string | number | null | undefined): number | null {
  if (texto === null || texto === undefined) return null
  if (typeof texto === 'number') return Number.isInteger(texto) && texto >= 0 && texto <= MAXIMO_MINUTOS ? texto : null
  const t = texto.trim()
  if (!t) return null
  if (/^\d+$/.test(t)) { const n = Number(t); return n <= MAXIMO_MINUTOS ? n : null }
  const m = /^(?:(\d+)\s*(?::|h|hs|hr|hrs|horas?)\s*(?:(\d{1,2})\s*(?:m|min|mins|minutos?)?)?|(\d+)\s*(?:m|min|mins|minutos?))$/i.exec(t)
  if (!m) return null
  let total: number
  if (m[3] !== undefined) total = Number(m[3])
  else {
    const minutos = m[2] !== undefined ? Number(m[2]) : 0
    if (minutos > 59) return null
    total = Number(m[1]) * 60 + minutos
  }
  return total <= MAXIMO_MINUTOS ? total : null
}

/** "1h30", "2h", "45min", "0min". */
export function formatarDuracao(minutos: number | null | undefined): string {
  if (minutos === null || minutos === undefined || !Number.isFinite(minutos)) return ''
  const h = Math.floor(minutos / 60)
  const m = minutos % 60
  return h === 0 ? `${m}min` : m === 0 ? `${h}h` : `${h}h${String(m).padStart(2, '0')}`
}

/** Soma de durações (campos vazios contam zero). */
export function somarDuracoes(valores: (number | null | undefined)[]): number {
  return valores.reduce<number>((total, v) => total + (typeof v === 'number' ? v : 0), 0)
}

/** "#abc" e "#AABBCC" viram "#AABBCC"; qualquer outra coisa, nulo. */
export function normalizarCor(texto: string | null | undefined): string | null {
  const t = (texto ?? '').trim()
  if (!/^#(?:[0-9a-fA-F]{3}|[0-9a-fA-F]{6})$/.test(t)) return null
  let hex = t.slice(1).toUpperCase()
  if (hex.length === 3) hex = [...hex].map((c) => c + c).join('')
  return `#${hex}`
}

/** Cor do texto (preto ou branco) que lê bem sobre a cor de fundo. */
export function corDoTextoSobre(fundo: string): '#000000' | '#FFFFFF' {
  const cor = normalizarCor(fundo)
  if (!cor) return '#000000'
  const [r, g, b] = [1, 3, 5].map((i) => parseInt(cor.slice(i, i + 2), 16)) as [number, number, number]
  // Luminância percebida (ITU-R BT.601).
  return (r * 299 + g * 587 + b * 114) / 1000 >= 140 ? '#000000' : '#FFFFFF'
}

export type UnidadeRelativa = 'dias' | 'semanas' | 'meses'
export const UNIDADES_RELATIVAS: { valor: UnidadeRelativa; rotulo: string }[] = [
  { valor: 'dias', rotulo: 'dias' }, { valor: 'semanas', rotulo: 'semanas' }, { valor: 'meses', rotulo: 'meses' },
]
export const BASE_CRIACAO = 'criacao'

/** Soma dias, semanas ou meses (mês curto: o dia 31 vira o último dia do mês). Usa o calendário local da data recebida. */
export function calcularDataRelativa(base: Date, quantidade: number, unidade: UnidadeRelativa): Date {
  const r = new Date(base.getTime())
  if (unidade === 'meses') {
    const dia = r.getDate()
    r.setDate(1)
    r.setMonth(r.getMonth() + quantidade)
    r.setDate(Math.min(dia, new Date(r.getFullYear(), r.getMonth() + 1, 0).getDate()))
  } else {
    r.setDate(r.getDate() + quantidade * (unidade === 'semanas' ? 7 : 1))
  }
  return r
}

/** "30 dias depois da criação do registro", "2 semanas antes de Data do contrato". */
export function descreverDataRelativa(cfg: { base: string; quantidade: number | null; unidade: string }, nomeBase?: string): string {
  const q = cfg.quantidade ?? 0
  const n = Math.abs(q)
  const unidade = cfg.unidade === 'meses' ? (n === 1 ? 'mês' : 'meses') : cfg.unidade === 'semanas' ? (n === 1 ? 'semana' : 'semanas') : (n === 1 ? 'dia' : 'dias')
  const criacao = cfg.base === BASE_CRIACAO
  if (q === 0) return criacao ? 'Igual à criação do registro' : `Igual a ${nomeBase ?? cfg.base}`
  const de = criacao ? 'da criação do registro' : `de ${nomeBase ?? cfg.base}`
  return `${n} ${unidade} ${q > 0 ? 'depois' : 'antes'} ${de}`
}
/** Valor de um campo Consentimento como o servidor devolve. */
export interface ConsentimentoValor {
  aceito: boolean; revogado: boolean; em: string | null; versao: number | null; origem: string | null
  usuarioId: number | null; usuarioNome: string | null
}
export function ehConsentimento(v: unknown): v is ConsentimentoValor {
  return !!v && typeof v === 'object' && !Array.isArray(v) && typeof (v as ConsentimentoValor).aceito === 'boolean'
}

/** Valor de um campo Assinatura como o servidor devolve. */
export interface AssinaturaValor { arquivoId: number; assinadaEm: string; usuarioId: number | null; usuarioNome: string | null }
export function ehAssinatura(v: unknown): v is AssinaturaValor {
  return !!v && typeof v === 'object' && !Array.isArray(v) && typeof (v as AssinaturaValor).arquivoId === 'number'
}
/** Assinatura desenhada de um registro novo: sobe depois que o registro for criado. */
export interface AssinaturaPendente { pendente: string }
export function ehAssinaturaPendente(v: unknown): v is AssinaturaPendente {
  return !!v && typeof v === 'object' && typeof (v as AssinaturaPendente).pendente === 'string'
}

/** Resumo em uma linha do consentimento, para listas e leitura. */
export function resumirConsentimento(v: ConsentimentoValor | null | undefined, formatar: (iso: string) => string): string {
  if (!v || (!v.aceito && !v.revogado)) return 'Não aceito'
  const quando = v.em ? formatar(v.em) : ''
  const quem = v.usuarioNome ? ` por ${v.usuarioNome}` : ''
  if (v.aceito) return `Aceito em ${quando}${quem}${v.versao ? ` (termo v${v.versao})` : ''}`
  return `Revogado em ${quando}${quem}`
}
