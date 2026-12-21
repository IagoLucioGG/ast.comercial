// Utilitários de texto do editor de fórmulas (sem Monaco nem rede), separados para teste.

const IDENTIFICADOR = /^[A-Za-z_$][\w$]*$/

/** "PrevisaoFechamento" → "Previsao Fechamento"; tira o "$" inicial. */
export const separarPalavras = (s: string) =>
  s.replace(/^\$/, '').replace(/([a-z0-9])([A-Z])/g, '$1 $2').replace(/^./, (c) => c.toUpperCase())

/** Acesso a uma propriedade no código: `raiz.nome`, ou `raiz["nome"]` quando o nome não é identificador. */
export const acesso = (raiz: string, nome: string) => (IDENTIFICADOR.test(nome) ? `${raiz}.${nome}` : `${raiz}["${nome}"]`)

/** Minúsculas e sem acento, para a busca de campos. */
export const normalizar = (s: string) => s.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase()

const REGEX_VARIAVEL = /\$[A-Za-z]\w*(?:\.[A-Za-z_]\w*|\["[^"]+"\])+/g

/** Variáveis usadas na fórmula ($registro.Valor, $campos["Nome com espaço"]...), sem repetição, na ordem em que aparecem. */
export const variaveisDe = (codigo: string) => [...new Set(codigo.match(REGEX_VARIAVEL) ?? [])]

const NOMES_TIPO: Record<string, string> = {
  string: 'Texto', number: 'Número', boolean: 'Sim/Não', datetime: 'Data',
  Texto: 'Texto', TextoLongo: 'Texto longo', Numero: 'Número', Decimal: 'Número', Moeda: 'Moeda', Percentagem: '%',
  Data: 'Data', DataHora: 'Data e hora', Booleano: 'Sim/Não', Lista: 'Lista', MultiLista: 'Lista', Email: 'E-mail',
  Telefone: 'Telefone', Cpf: 'CPF', Cnpj: 'CNPJ', Cep: 'CEP', Endereco: 'Endereço', Html: 'Texto longo', Imagem: 'Imagem',
}

/** Nome amigável do tipo do campo ("enum:..." vira Lista; tipo desconhecido fica como veio). */
export const nomeTipo = (t: string) => (t.startsWith('enum:') ? 'Lista' : NOMES_TIPO[t] ?? t)
