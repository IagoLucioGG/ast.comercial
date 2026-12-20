// Marca da empresa (white label): cores, contraste e variáveis CSS. Mesmo cálculo do servidor (CoresMarca.cs).
// A cor principal é a do menu lateral; a de destaque é a dos botões, links e itens ativos.

export const NOME_PADRAO = 'AST Comercial'
export const CONTRASTE_MINIMO_TEXTO = 4.5

export interface MarcaConta {
  nomeSistema: string
  nomeSistemaPersonalizado: string | null
  corPrincipal: string | null
  corDestaque: string | null
  logoUrl: string | null
  faviconUrl: string | null
  avisos?: string[]
}

/** #rrggbb minúsculo a partir de #RGB, #RRGGBB (com ou sem #); null se não for cor hexadecimal. */
export function normalizarCor(cor: string | null | undefined): string | null {
  let v = (cor ?? '').trim()
  if (v.startsWith('#')) v = v.slice(1)
  if (v.length === 3) v = [...v].map((c) => c + c).join('')
  return /^[0-9a-fA-F]{6}$/.test(v) ? `#${v.toLowerCase()}` : null
}

function rgb(hex: string): [number, number, number] {
  return [parseInt(hex.slice(1, 3), 16), parseInt(hex.slice(3, 5), 16), parseInt(hex.slice(5, 7), 16)]
}

function paraHex(r: number, g: number, b: number): string {
  const c = (n: number) => Math.min(255, Math.max(0, Math.round(n))).toString(16).padStart(2, '0')
  return `#${c(r)}${c(g)}${c(b)}`
}

export function luminancia(hex: string): number {
  const canal = (c: number) => {
    const s = c / 255
    return s <= 0.03928 ? s / 12.92 : Math.pow((s + 0.055) / 1.055, 2.4)
  }
  const [r, g, b] = rgb(hex)
  return 0.2126 * canal(r) + 0.7152 * canal(g) + 0.0722 * canal(b)
}

/** Razão de contraste WCAG entre duas cores (1 a 21). */
export function contraste(a: string, b: string): number {
  const la = luminancia(a)
  const lb = luminancia(b)
  return (Math.max(la, lb) + 0.05) / (Math.min(la, lb) + 0.05)
}

/** Texto (branco ou grafite) mais legível sobre a cor. */
export function corTexto(fundo: string): string {
  return contraste(fundo, '#ffffff') >= contraste(fundo, '#111827') ? '#ffffff' : '#111827'
}

/** Mistura com branco (fração 0..1 de branco): variações claras. */
export function clarear(hex: string, fracao: number): string {
  const [r, g, b] = rgb(hex)
  return paraHex(r + (255 - r) * fracao, g + (255 - g) * fracao, b + (255 - b) * fracao)
}

/** Mistura com preto (fração 0..1 de preto). */
export function escurecer(hex: string, fracao: number): string {
  const [r, g, b] = rgb(hex)
  return paraHex(r * (1 - fracao), g * (1 - fracao), b * (1 - fracao))
}

/** Avisos de legibilidade (não impedem salvar). */
export function avisosDeCores(principal: string | null | undefined, destaque: string | null | undefined): string[] {
  const avisos: string[] = []
  const p = normalizarCor(principal)
  const d = normalizarCor(destaque)
  if (d) {
    const c = contraste(d, '#ffffff')
    if (c < CONTRASTE_MINIMO_TEXTO) {
      avisos.push(`A cor de destaque tem contraste ${c.toFixed(1).replace('.', ',')}:1 com o fundo branco. Links e textos coloridos podem ficar ilegíveis (o mínimo recomendado é 4,5:1). Use um tom mais escuro.`)
    }
  }
  if (p && d && contraste(p, d) < 1.5) {
    avisos.push('A cor principal e a de destaque são muito parecidas. O item ativo do menu quase não se distingue do fundo.')
  }
  return avisos
}

/**
 * Variáveis CSS da marca. Só inclui o que foi configurado: sem marca, nada muda na aparência padrão.
 * Destaque → família --accent (botões, links, item ativo). Principal → menu lateral.
 */
export function variaveisDaMarca(principal: string | null | undefined, destaque: string | null | undefined): Record<string, string> {
  const vars: Record<string, string> = {}
  const d = normalizarCor(destaque)
  if (d) {
    vars['--accent'] = d
    vars['--accent-hover'] = escurecer(d, 0.12)
    vars['--accent-soft'] = clarear(d, 0.9)
    vars['--accent-contrast'] = corTexto(d)
    vars['--sidebar-ativo'] = d
  }
  const p = normalizarCor(principal)
  if (p) {
    const texto = corTexto(p)
    const escuro = texto === '#ffffff'
    vars['--sidebar-bg'] = p
    vars['--sidebar-borda'] = escuro ? clarear(p, 0.1) : escurecer(p, 0.12)
    vars['--sidebar-card'] = escuro ? clarear(p, 0.06) : escurecer(p, 0.06)
    vars['--sidebar-text'] = escuro ? clarear(p, 0.78) : escurecer(p, 0.7)
    vars['--sidebar-muted'] = escuro ? clarear(p, 0.5) : escurecer(p, 0.45)
  }
  return vars
}
