import { montarQuery, odataRequest } from '@/services/api'
import { campo, lista, type Registro } from '@/composables/useEntidadeDetalhe'
import { EXPAND_OPCOES } from '@/composables/useValoresCampo'

/** Campo personalizado de produto marcado "Usar como filtro de produto". */
export interface FiltroProduto {
  id: number
  nome: string
  /** Lista e lista múltipla: as opções ("valor" é o id da opção). Os outros tipos usam texto livre. */
  opcoes: { valor: string; rotulo: string }[] | null
  numerico: boolean
}

const NUMERICOS = new Set(['Numero', 'Decimal', 'Moeda', 'Percentagem'])

export async function carregarFiltrosProduto(): Promise<FiltroProduto[]> {
  const q = montarQuery({
    $filter: "EntidadeAlvo eq 'Produto' and UsarComoFiltroProduto eq true and Nativo eq false",
    $select: 'Id,Nome,Tipo', $expand: EXPAND_OPCOES, $orderby: 'Ordem,Id', $top: 20,
  })
  const campos = lista<Registro>(await odataRequest<unknown>('GET', `Campos${q}`))
  return campos.map((c) => {
    const tipo = String(campo(c, 'Tipo') ?? '')
    const opcoes = lista<Registro>(campo(c, 'Opcoes'))
      .filter((o) => campo(o, 'Inativa') !== true)
      .map((o) => ({ valor: String(campo(o, 'Id')), rotulo: String(campo(o, 'Rotulo') ?? '') }))
    return {
      id: Number(campo(c, 'Id')),
      nome: String(campo(c, 'Nome') ?? ''),
      opcoes: tipo === 'Lista' || tipo === 'MultiLista' ? opcoes : tipo === 'Booleano' ? [{ valor: 'true', rotulo: 'Sim' }, { valor: 'false', rotulo: 'Não' }] : null,
      numerico: NUMERICOS.has(tipo),
    }
  })
}

/** Parâmetros `campo=id:valor` para a consulta de produtos (ver ProdutosController). Vazio se não houver filtros. */
export function parametrosDeFiltros(filtros: string[]): string {
  return filtros.map((f) => `campo=${encodeURIComponent(f)}`).join('&')
}
