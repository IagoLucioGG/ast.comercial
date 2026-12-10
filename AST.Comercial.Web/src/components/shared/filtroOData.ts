// Conversão entre as condições da tela de filtros (visualizações salvas) e o $filter do OData.
// Lógica pura, separada do componente para ser testada.

export interface Condicao {
  id: number
  caminho: string
  label: string
  operador: string
  valor: string
  tipoValor: string
}

/** Literal de texto do OData: aspas simples dobradas ("D'Ávila" vira 'D''Ávila'). */
export function literal(valor: string): string {
  return `'${valor.replace(/'/g, "''")}'`
}

/** Monta o $filter (condições unidas por "and"); null quando não há condição preenchida. */
export function montarFiltroOData(filtros: Condicao[]): string | null {
  const partes = filtros
    .filter((f) => f.caminho && f.valor)
    .map((f) => {
      if (f.operador === 'contains') return `contains(${f.caminho},${literal(f.valor)})`
      if (f.operador === 'in') {
        const vals = f.valor.split(',').filter((v) => v)
        if (vals.length === 0) return ''
        if (vals.length === 1) return `${f.caminho} eq ${literal(vals[0]!)}`
        return '(' + vals.map((v) => `${f.caminho} eq ${literal(v)}`).join(' or ') + ')'
      }
      return `${f.caminho} ${f.operador} ${literal(f.valor)}`
    })
    .filter((p) => p)
  return partes.length > 0 ? partes.join(' and ') : null
}

/** Divide por " and " fora de aspas e de parênteses (um valor pode conter " and "). */
function dividirPorAnd(filtro: string): string[] {
  const partes: string[] = []
  let atual = ''
  let emTexto = false
  let nivel = 0
  for (let i = 0; i < filtro.length; i++) {
    const c = filtro[i]!
    if (c === "'") {
      // '' dentro do texto é uma aspa escapada
      if (emTexto && filtro[i + 1] === "'") { atual += "''"; i++; continue }
      emTexto = !emTexto
    } else if (!emTexto && c === '(') nivel++
    else if (!emTexto && c === ')') nivel--
    if (!emTexto && nivel === 0 && filtro.startsWith(' and ', i)) {
      partes.push(atual)
      atual = ''
      i += 4
      continue
    }
    atual += c
  }
  if (atual.trim()) partes.push(atual)
  return partes.map((p) => p.trim())
}

const TEXTO = "'((?:[^']|'')*)'"
const desescapar = (s: string) => s.replace(/''/g, "'")

/**
 * Lê um $filter montado por montarFiltroOData de volta em condições (para editar uma visualização).
 * Partes que não reconhece são ignoradas.
 */
export function parsearFiltroParaCondicoes(filtro: string, novoId: () => number = () => Date.now() + Math.random()): Condicao[] {
  if (!filtro) return []
  const condicoes: Condicao[] = []
  for (const parte of dividirPorAnd(filtro)) {
    const contem = parte.match(new RegExp(`^contains\\(([^,]+),${TEXTO}\\)$`))
    if (contem) {
      condicoes.push({ id: novoId(), caminho: contem[1]!, label: contem[1]!, operador: 'contains', valor: desescapar(contem[2]!), tipoValor: 'string' })
      continue
    }
    // Grupo "(Campo eq 'a' or Campo eq 'b')" gerado pelo operador "in"
    if (parte.startsWith('(') && parte.endsWith(')')) {
      const itens = [...parte.slice(1, -1).matchAll(new RegExp(`([^\\s()]+)\\s+eq\\s+${TEXTO}`, 'g'))]
      const caminhos = new Set(itens.map((m) => m[1]))
      if (itens.length > 1 && caminhos.size === 1) {
        const caminho = itens[0]![1]!
        condicoes.push({ id: novoId(), caminho, label: caminho, operador: 'in', valor: itens.map((m) => desescapar(m[2]!)).join(','), tipoValor: 'string' })
      }
      continue
    }
    const simples = parte.match(new RegExp(`^([^\\s]+)\\s+(eq|ne|gt|lt|ge|le)\\s+${TEXTO}$`))
    if (simples) {
      condicoes.push({ id: novoId(), caminho: simples[1]!, label: simples[1]!, operador: simples[2]!, valor: desescapar(simples[3]!), tipoValor: 'string' })
    }
  }
  return condicoes
}
