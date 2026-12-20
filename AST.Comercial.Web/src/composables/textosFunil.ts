/**
 * Textos de tela que dependem do funil: nome da unidade ("Negócio", "Oportunidade", "Projeto"...), artigo conforme o gênero
 * e verbos dos botões de ganhar e perder. Padrão (funil sem configuração): "Negócio"/"Negócios", masculino, "Ganhar"/"Perder".
 * As telas que mostram negócios de um funil usam este helper em vez de escrever o texto.
 */

/** Ícones oferecidos para o funil. Deve ser igual a AparenciaFunil.Icones no servidor. */
export const ICONES_FUNIL: [string, string][] = [
  ['mdi-filter-variant', 'Funil'], ['mdi-handshake-outline', 'Acordo'], ['mdi-briefcase-outline', 'Pasta'],
  ['mdi-rocket-launch-outline', 'Lançamento'], ['mdi-target', 'Meta'], ['mdi-cart-outline', 'Carrinho'],
  ['mdi-checkbox-marked-circle-outline', 'Tarefa'], ['mdi-phone-outline', 'Telefone'], ['mdi-email-outline', 'E-mail'],
  ['mdi-account-group-outline', 'Reunião'], ['mdi-note-text-outline', 'Nota'], ['mdi-whatsapp', 'WhatsApp'],
  ['mdi-video-outline', 'Videochamada'], ['mdi-car-outline', 'Visita'], ['mdi-map-marker-outline', 'Local'],
  ['mdi-presentation', 'Apresentação'], ['mdi-file-document-outline', 'Documento'], ['mdi-file-sign', 'Contrato'],
  ['mdi-currency-usd', 'Financeiro'], ['mdi-truck-outline', 'Entrega'], ['mdi-tools', 'Suporte técnico'],
  ['mdi-school-outline', 'Treinamento'], ['mdi-coffee-outline', 'Café'], ['mdi-silverware-fork-knife', 'Almoço'],
  ['mdi-calendar-outline', 'Agenda'], ['mdi-bell-outline', 'Lembrete'], ['mdi-message-text-outline', 'Mensagem'],
  ['mdi-linkedin', 'LinkedIn'], ['mdi-star-outline', 'Destaque'], ['mdi-flag-outline', 'Marco'],
]

/** Campos de aparência e textos do funil (o que `FunilItem` e o editor carregam). */
export interface AparenciaFunil {
  nomeSingular?: string | null
  nomePlural?: string | null
  unidadeFeminina?: boolean | null
  icone?: string | null
  cor?: string | null
  textoGanhar?: string | null
  textoPerder?: string | null
  corGanhar?: string | null
  corPerder?: string | null
}

export interface TextosFunil {
  /** "Negócio" / "Oportunidade" (inicial maiúscula). */
  singular: string
  plural: string
  /** Para o meio da frase: "negócio" / "oportunidades". */
  singularMin: string
  pluralMin: string
  feminino: boolean
  /** "o" ou "a". */
  artigo: 'o' | 'a'
  /** "este" ou "esta". */
  este: 'este' | 'esta'
  /** "Novo negócio" / "Nova oportunidade". */
  novo: string
  /** "Nenhum negócio" / "Nenhuma oportunidade". */
  nenhum: string
  /** "Meus" / "Minhas" + plural em minúsculas: "Meus negócios". */
  meus: string
  /** "1 negócio" / "3 negócios". */
  contagem: (n: number) => string
  /** Flexiona um adjetivo regular em "o" para o gênero: "aberto" → "aberta". */
  flexionar: (adjetivo: string) => string
  /** Texto dos botões ("Ganhar", "Fechar") e cor própria do botão (nulo = cor padrão). */
  ganhar: string
  perder: string
  /** O funil trocou o texto do botão (os diálogos então usam o verbo no lugar de "Marcar como ganho/perdido"). */
  verboGanharProprio: boolean
  verboPerderProprio: boolean
  corGanhar: string | null
  corPerder: string | null
  /** Títulos dos diálogos: "Ganhar negócio", "Fechar projeto". */
  tituloGanhar: string
  tituloPerder: string
  /** Pergunta de confirmação: "Fechar este projeto?". */
  confirmarGanhar: string
  confirmarPerder: string
  /** Texto do ícone e da cor do funil (nulos = sem aparência própria). */
  icone: string | null
  cor: string | null
}

const PADRAO = { singular: 'Negócio', plural: 'Negócios' }

function limpar(v: string | null | undefined): string {
  return (v ?? '').trim()
}

function minusculo(v: string): string {
  return v.toLocaleLowerCase('pt-BR')
}

function capitalizar(v: string): string {
  return v ? v.charAt(0).toLocaleUpperCase('pt-BR') + v.slice(1) : v
}

function corValida(v: string | null | undefined): string | null {
  const c = limpar(v)
  return /^#[0-9a-f]{6}$/i.test(c) ? c : null
}

/** Textos do funil. Sem funil (ou com singular e plural incompletos) vale o padrão "Negócio"/"Negócios". */
export function textosFunil(funil?: AparenciaFunil | null): TextosFunil {
  const sing = limpar(funil?.nomeSingular)
  const plur = limpar(funil?.nomePlural)
  // O servidor exige os dois juntos; sozinho, um nome não vale (evita plural inventado).
  const proprio = sing !== '' && plur !== ''
  const singular = proprio ? capitalizar(sing) : PADRAO.singular
  const plural = proprio ? capitalizar(plur) : PADRAO.plural
  const feminino = proprio && funil?.unidadeFeminina === true
  const singularMin = minusculo(singular)
  const pluralMin = minusculo(plural)
  const este = feminino ? 'esta' : 'este'
  const ganhar = limpar(funil?.textoGanhar) || 'Ganhar'
  const perder = limpar(funil?.textoPerder) || 'Perder'
  return {
    singular, plural, singularMin, pluralMin, feminino,
    artigo: feminino ? 'a' : 'o',
    este,
    novo: `${feminino ? 'Nova' : 'Novo'} ${singularMin}`,
    nenhum: `${feminino ? 'Nenhuma' : 'Nenhum'} ${singularMin}`,
    meus: `${feminino ? 'Minhas' : 'Meus'} ${pluralMin}`,
    contagem: (n) => `${n} ${n === 1 ? singularMin : pluralMin}`,
    flexionar: (adjetivo) => (feminino && adjetivo.endsWith('o') ? `${adjetivo.slice(0, -1)}a` : adjetivo),
    ganhar, perder,
    verboGanharProprio: limpar(funil?.textoGanhar) !== '',
    verboPerderProprio: limpar(funil?.textoPerder) !== '',
    corGanhar: corValida(funil?.corGanhar),
    corPerder: corValida(funil?.corPerder),
    tituloGanhar: `${ganhar} ${singularMin}`,
    tituloPerder: `${perder} ${singularMin}`,
    confirmarGanhar: `${ganhar} ${este} ${singularMin}?`,
    confirmarPerder: `${perder} ${este} ${singularMin}?`,
    icone: ICONES_FUNIL.some(([i]) => i === funil?.icone) ? (funil?.icone ?? null) : null,
    cor: corValida(funil?.cor),
  }
}

/** Cor do texto (preto ou branco) que contrasta com um fundo #RRGGBB. */
export function corDoTextoSobre(fundo: string): '#000000' | '#ffffff' {
  const n = parseInt(fundo.slice(1), 16)
  const lum = (0.299 * ((n >> 16) & 255) + 0.587 * ((n >> 8) & 255) + 0.114 * (n & 255)) / 255
  return lum > 0.6 ? '#000000' : '#ffffff'
}

/**
 * Estilo inline de um botão de ação com cor própria do funil; sem cor própria devolve `undefined` e vale a classe atual.
 * `contorno`: borda e texto na cor. `cheio`: fundo na cor. `texto`: só o texto na cor.
 */
export function estiloAcao(cor: string | null | undefined, forma: 'contorno' | 'cheio' | 'texto'): Record<string, string> | undefined {
  if (!cor) return undefined
  if (forma === 'cheio') return { background: cor, borderColor: cor, color: corDoTextoSobre(cor) }
  if (forma === 'contorno') return { borderColor: `${cor}80`, color: cor }
  return { color: cor }
}
