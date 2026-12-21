import type { ItemProposta, ParcelaProposta, Proposta } from '@/composables/usePropostaApi'

/** Uma revisão completa: cabeçalho, itens e parcelas. */
export interface LadoRevisao {
  proposta: Proposta
  itens: ItemProposta[]
  parcelas: ParcelaProposta[]
}

export interface DiferencaCampo { rotulo: string; antes: string; depois: string }
export interface DiferencaItem {
  situacao: 'incluido' | 'removido' | 'alterado'
  descricao: string
  /** Para alterados: "Quantidade: 2 → 3". */
  mudancas: string[]
}
export interface DiferencaParcela { numero: number; antes: string; depois: string }

export interface ComparacaoRevisoes {
  campos: DiferencaCampo[]
  itens: DiferencaItem[]
  parcelas: DiferencaParcela[]
  iguais: boolean
}

type Formatar = (v: number | null | undefined) => string

const vazio = '—'
const texto = (v: unknown) => (v === null || v === undefined || String(v).trim() === '' ? vazio : String(v).trim())
const numero = (v: number | null | undefined) => (v === null || v === undefined ? vazio : String(Number(v)).replace('.', ','))
const data = (v: string | null | undefined) => {
  if (!v) return vazio
  const [a, m, d] = v.slice(0, 10).split('-')
  return d && m && a ? `${d}/${m}/${a}` : v
}
const moedaPadrao: Formatar = (v) => (v === null || v === undefined ? vazio : Number(v).toFixed(2).replace('.', ','))

/** Itens casam pelo produto (ou pela descrição, sem produto); repetidos casam na ordem. */
function chaveItem(i: ItemProposta): string {
  if (i.ProdutoId) return `p${i.ProdutoId}`
  return `n${(i.ProdutoNome ?? '').trim().toLowerCase()}`
}

function indexarItens(itens: ItemProposta[]): Map<string, ItemProposta> {
  const ordenados = [...itens].sort((x, y) => (x.Ordem ?? 0) - (y.Ordem ?? 0) || x.Id - y.Id)
  const contagem = new Map<string, number>()
  const mapa = new Map<string, ItemProposta>()
  for (const i of ordenados) {
    const base = chaveItem(i)
    const n = contagem.get(base) ?? 0
    contagem.set(base, n + 1)
    mapa.set(`${base}#${n}`, i)
  }
  return mapa
}

const nomeItem = (i: ItemProposta) => i.ProdutoNome?.trim() || (i.ProdutoCodigo ? `Produto ${i.ProdutoCodigo}` : 'Item sem descrição')

/**
 * Diferenças entre duas revisões (de <paramref>antes</paramref> para <paramref>depois</paramref>):
 * condições e totais, itens incluídos, removidos e alterados, e parcelas.
 */
export function compararRevisoes(antes: LadoRevisao, depois: LadoRevisao, moeda: Formatar = moedaPadrao): ComparacaoRevisoes {
  const a = antes.proposta
  const b = depois.proposta
  const regras: [string, string, string][] = [
    ['Título', texto(a.Titulo), texto(b.Titulo)],
    ['Valor total', moeda(a.Valor), moeda(b.Valor)],
    ['Desconto geral', moeda(a.Desconto ?? 0), moeda(b.Desconto ?? 0)],
    ['Frete', moeda(a.CustoFrete ?? 0), moeda(b.CustoFrete ?? 0)],
    ['Modalidade do frete', texto(a.ModalFrete), texto(b.ModalFrete)],
    ['Forma de pagamento', texto(a.FormaPagamento), texto(b.FormaPagamento)],
    ['Nº de parcelas', numero(a.NumeroParcelas), numero(b.NumeroParcelas)],
    ['Prazo de entrega', texto(a.PrazoEntrega), texto(b.PrazoEntrega)],
    ['Validade', data(a.DataExpiracao), data(b.DataExpiracao)],
    ['Observações', texto(a.Observacoes), texto(b.Observacoes)],
  ]
  const campos = regras.filter(([, x, y]) => x !== y).map(([rotulo, x, y]) => ({ rotulo, antes: x, depois: y }))

  const ia = indexarItens(antes.itens)
  const ib = indexarItens(depois.itens)
  const itens: DiferencaItem[] = []
  for (const [k, x] of ia) {
    const y = ib.get(k)
    if (!y) { itens.push({ situacao: 'removido', descricao: nomeItem(x), mudancas: [] }); continue }
    const mudancas: string[] = []
    if (Number(x.Quantidade ?? 0) !== Number(y.Quantidade ?? 0)) mudancas.push(`Quantidade: ${numero(x.Quantidade ?? 0)} → ${numero(y.Quantidade ?? 0)}`)
    if (Number(x.PrecoUnitario ?? 0) !== Number(y.PrecoUnitario ?? 0)) mudancas.push(`Preço unitário: ${moeda(x.PrecoUnitario ?? 0)} → ${moeda(y.PrecoUnitario ?? 0)}`)
    if (Number(x.Desconto ?? 0) !== Number(y.Desconto ?? 0)) mudancas.push(`Desconto: ${numero(x.Desconto ?? 0)}% → ${numero(y.Desconto ?? 0)}%`)
    if (mudancas.length > 0) {
      if (Number(x.Total ?? 0) !== Number(y.Total ?? 0)) mudancas.push(`Total: ${moeda(x.Total ?? 0)} → ${moeda(y.Total ?? 0)}`)
      itens.push({ situacao: 'alterado', descricao: nomeItem(y), mudancas })
    }
  }
  for (const [k, y] of ib) if (!ia.has(k)) itens.push({ situacao: 'incluido', descricao: nomeItem(y), mudancas: [] })

  const pa = new Map(antes.parcelas.map((p) => [p.Numero, p]))
  const pb = new Map(depois.parcelas.map((p) => [p.Numero, p]))
  const descreverParcela = (p?: ParcelaProposta) => (p ? `${moeda(p.Valor)} em ${data(p.DataVencimento)}` : vazio)
  const numeros = [...new Set([...pa.keys(), ...pb.keys()])].sort((x, y) => x - y)
  const parcelas = numeros
    .map((n) => ({ numero: n, antes: descreverParcela(pa.get(n)), depois: descreverParcela(pb.get(n)) }))
    .filter((d) => d.antes !== d.depois)

  return { campos, itens, parcelas, iguais: campos.length === 0 && itens.length === 0 && parcelas.length === 0 }
}
