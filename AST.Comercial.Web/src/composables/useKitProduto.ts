import { odataRequest } from '@/services/api'

/** Kits: produto composto por partes (outros produtos, com quantidade), em grupos comuns ou "escolha apenas um". */
export interface GrupoKit { id: number; nome: string; apenasUm: boolean; ordem: number }
export interface ParteKit {
  id: number
  grupoId: number | null
  produtoId: number
  nome: string
  codigo: string | null
  preco: number
  quantidade: number
  opcional: boolean
  ordem: number
}
export interface Kit {
  produtoId: number
  ehKit: boolean
  precoPelasPartes: boolean
  grupos: GrupoKit[]
  partes: ParteKit[]
}
/** Parte escolhida de um item do negócio ou da proposta. */
export interface ParteItem {
  id: number
  itemId: number
  /** Parte do kit de origem (para marcar a escolha atual ao editar). */
  parteKitId: number | null
  produtoId: number | null
  nome: string
  codigo: string | null
  grupo: string | null
  quantidade: number
  precoUnitario: number
}
/** Estrutura enviada ao gravar o kit (a chave liga a parte ao grupo). */
export interface KitEntrada {
  EhKit: boolean
  PrecoPelasPartes: boolean
  Grupos: { Chave: string; Nome: string; ApenasUm: boolean }[]
  Partes: { Grupo: string | null; ProdutoId: number; Quantidade: number; Opcional: boolean }[]
}

export const carregarKit = (produtoId: number) => odataRequest<Kit>('GET', `Produtos@Kit(${produtoId})`)
export const salvarKit = (produtoId: number, kit: KitEntrada) => odataRequest<Kit>('PUT', `Produtos@Kit(${produtoId})`, kit)

/** Partes escolhidas dos itens de um negócio / de uma proposta. */
export const partesDoNegocio = (negocioId: number) => odataRequest<ParteItem[]>('GET', `ItensNegocio@Partes?negocioId=${negocioId}`)
export const partesDaProposta = (propostaId: number) => odataRequest<ParteItem[]>('GET', `Propostas@ProdutosPartes?propostaId=${propostaId}`)

/** Agrupa as partes pelo item a que pertencem. */
export function partesPorItem(partes: ParteItem[]): Map<number, ParteItem[]> {
  const mapa = new Map<number, ParteItem[]>()
  for (const p of partes) mapa.set(p.itemId, [...(mapa.get(p.itemId) ?? []), p])
  return mapa
}

/** Texto curto de uma parte: "2× Monitor". */
export function rotuloParte(p: Pick<ParteItem, 'quantidade' | 'nome'>): string {
  return `${Number(p.quantidade).toLocaleString('pt-BR', { maximumFractionDigits: 4 })}× ${p.nome}`
}

/** Partes que entram sempre (fora de grupo "apenas um" e não opcionais). */
export function partesFixas(kit: Kit): ParteKit[] {
  const apenasUm = new Set(kit.grupos.filter((g) => g.apenasUm).map((g) => g.id))
  return kit.partes.filter((p) => !p.opcional && !(p.grupoId != null && apenasUm.has(p.grupoId)))
}

/** O vendedor precisa decidir algo? (grupo "apenas um" ou parte opcional) */
export function exigeEscolha(kit: Kit): boolean {
  return kit.grupos.some((g) => g.apenasUm) || kit.partes.some((p) => p.opcional && !(p.grupoId != null && kit.grupos.find((g) => g.id === p.grupoId)?.apenasUm))
}

/** Ids marcados por padrão: as partes fixas e a primeira parte de cada grupo "apenas um". */
export function escolhaInicial(kit: Kit): number[] {
  const ids = partesFixas(kit).map((p) => p.id)
  for (const g of kit.grupos.filter((x) => x.apenasUm)) {
    const primeira = kit.partes.find((p) => p.grupoId === g.id)
    if (primeira) ids.push(primeira.id)
  }
  return ids
}

/** Confere a escolha como o servidor: uma parte em cada grupo "apenas um". Devolve a mensagem do primeiro problema. */
export function validarEscolha(kit: Kit, escolhidas: number[]): string | null {
  const marcadas = new Set(escolhidas)
  for (const g of kit.grupos.filter((x) => x.apenasUm)) {
    const n = kit.partes.filter((p) => p.grupoId === g.id && marcadas.has(p.id)).length
    if (n === 0) return `Escolha uma parte do grupo "${g.nome}".`
    if (n > 1) return `O grupo "${g.nome}" aceita só uma parte.`
  }
  return null
}

/** Partes que o item guardará para a escolha (as fixas entram sempre), na ordem do kit. */
export function partesDaEscolha(kit: Kit, escolhidas: number[]): ParteKit[] {
  const marcadas = new Set([...escolhidas, ...partesFixas(kit).map((p) => p.id)])
  return kit.partes.filter((p) => marcadas.has(p.id)).sort((a, b) => a.ordem - b.ordem)
}
