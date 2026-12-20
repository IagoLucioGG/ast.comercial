import { apiRequest, montarQuery } from '@/services/api'

/** Recursos de api/mesclagem: clientes, contatos e negócios. */
export type TipoMesclagem = 'clientes' | 'contatos' | 'negocios'

export interface RegistroMesclagem { id: number; titulo: string; detalhe: string | null }

export interface CampoMesclagem {
  /** Nome do campo do sistema ("Email") ou "campo:{id}" para campo personalizado. */
  chave: string
  rotulo: string
  grupo: 'Sistema' | 'Personalizado'
  valorMantem: string | null
  valorRemove: string | null
  diferente: boolean
  /** Sugestão do servidor: o valor do que sai quando o que fica está vazio. */
  padrao: 'mantem' | 'remove'
}

export interface VinculoMesclagem { rotulo: string; quantidade: number }

export interface ComparacaoMesclagem {
  tipo: string
  mantem: RegistroMesclagem
  remove: RegistroMesclagem
  campos: CampoMesclagem[]
  vinculos: VinculoMesclagem[]
}

export interface ResultadoMesclagem { mantemId: number; removeId: number; movidos: VinculoMesclagem[] }

export interface GrupoDuplicado { criterio: string; chave: string; registros: RegistroMesclagem[] }

export interface PaginaDuplicados { criterio: string; total: number; pagina: number; tamanho: number; grupos: GrupoDuplicado[] }

export type Escolhas = Record<string, 'mantem' | 'remove'>

export const compararRegistros = (tipo: TipoMesclagem, mantemId: number, removeId: number) =>
  apiRequest<ComparacaoMesclagem>('GET', `/api/mesclagem/${tipo}/comparar${montarQuery({ mantemId, removeId })}`)

export const mesclarRegistros = (tipo: TipoMesclagem, mantemId: number, removeId: number, escolhas: Escolhas) =>
  apiRequest<ResultadoMesclagem>('POST', `/api/mesclagem/${tipo}`, { mantemId, removeId, escolhas })

export const listarDuplicados = (tipo: TipoMesclagem, criterio: string, pagina: number, tamanho = 20) =>
  apiRequest<PaginaDuplicados>('GET', `/api/mesclagem/${tipo}/duplicados${montarQuery({ criterio, pagina, tamanho })}`)

/** Chave da entidade na matriz de permissões (para o botão "Mesclar com…"). */
export const ENTIDADE_PERMISSAO: Record<TipoMesclagem, string> = {
  clientes: 'Cliente', contatos: 'PessoaContato', negocios: 'Negocio',
}

export const ROTULO_SINGULAR: Record<TipoMesclagem, string> = {
  clientes: 'cliente', contatos: 'contato', negocios: 'negócio',
}

/** Critérios da varredura de duplicados por tipo (a ordem é a das abas). */
export const CRITERIOS: Record<'clientes' | 'contatos', { chave: string; rotulo: string }[]> = {
  clientes: [
    { chave: 'documento', rotulo: 'Mesmo CNPJ/CPF' },
    { chave: 'nome', rotulo: 'Mesmo nome' },
    { chave: 'email', rotulo: 'Mesmo e-mail' },
    { chave: 'telefone', rotulo: 'Mesmo telefone' },
  ],
  contatos: [
    { chave: 'email', rotulo: 'Mesmo e-mail' },
    { chave: 'nome', rotulo: 'Mesmo nome no cliente' },
  ],
}
