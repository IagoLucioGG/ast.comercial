import { describe, expect, it } from 'vitest'
import {
  escaparCampo, formatarCelulaCsv, gerarCsv, humanizarEnum, montarTabelaCsv, nomeArquivoCsv, protegerFormula, valorDoCampo,
} from '../csv'

describe('protegerFormula (injeção de fórmula em planilha)', () => {
  it.each(['=HYPERLINK("http://mal")', '+1', '-2+3', '@SUM(A1)', '\tx'])('prefixa %s', (texto) => {
    expect(protegerFormula(texto)).toBe(`'${texto}`)
  })
  it('não mexe em texto comum', () => {
    expect(protegerFormula('Mercado Central')).toBe('Mercado Central')
  })
})

describe('formatarCelulaCsv', () => {
  it('número com vírgula e sem milhar', () => {
    expect(formatarCelulaCsv(1234.5, { tipo: 'moeda' })).toBe('1234,5')
    expect(formatarCelulaCsv(10, {})).toBe('10')
  })
  it('datas em dd/mm/aaaa', () => {
    expect(formatarCelulaCsv(new Date(2026, 0, 9), { tipo: 'data' })).toBe('09/01/2026')
  })
  it('booleanos, status e enums', () => {
    expect(formatarCelulaCsv(true, { tipo: 'booleano' })).toBe('Sim')
    expect(formatarCelulaCsv(false, { tipo: 'status' })).toBe('Inativo')
    expect(formatarCelulaCsv('EmRevisao', { tipo: 'enum' })).toBe('Em revisao')
    expect(formatarCelulaCsv('Ganho', { tipo: 'enum', rotulos: { Ganho: 'Venda ganha' } })).toBe('Venda ganha')
  })
  it('vazio e texto perigoso', () => {
    expect(formatarCelulaCsv(null, {})).toBe('')
    expect(formatarCelulaCsv('=1+1', {})).toBe("'=1+1")
  })
})

describe('escaparCampo e gerarCsv', () => {
  it('coloca aspas quando precisa', () => {
    expect(escaparCampo('a;b')).toBe('"a;b"')
    expect(escaparCampo('diz "oi"')).toBe('"diz ""oi"""')
    expect(escaparCampo('linha\nnova')).toBe('"linha\nnova"')
    expect(escaparCampo('simples')).toBe('simples')
  })
  it('arquivo com BOM, ponto e vírgula e CRLF', () => {
    expect(gerarCsv(['Nome', 'Valor'], [['A;B', '1,5']])).toBe('\uFEFFNome;Valor\r\n"A;B";1,5\r\n')
  })
})

describe('montarTabelaCsv', () => {
  const moedas = [{ Id: 1, Codigo: 'BRL', Padrao: true }, { Id: 2, Codigo: 'USD' }]
  it('adiciona a coluna de moeda e lê navegação', () => {
    const { cabecalho, linhas } = montarTabelaCsv(
      [{ campo: 'Titulo', label: 'Título' }, { campo: 'Cliente/Nome', label: 'Cliente' }, { campo: 'Valor', label: 'Valor', tipo: 'moeda' }],
      [{ Titulo: 'Licença', Cliente: { Nome: 'ACME' }, Valor: 100, MoedaId: 2 }, { Titulo: 'Sem moeda', Cliente: null, Valor: 50 }, { Titulo: 'Vazio', Valor: null }],
      { moedas, campoMoeda: 'MoedaId' },
    )
    expect(cabecalho).toEqual(['Título', 'Cliente', 'Valor', 'Moeda'])
    expect(linhas).toEqual([['Licença', 'ACME', '100', 'USD'], ['Sem moeda', '', '50', 'BRL'], ['Vazio', '', '', '']])
  })
})

describe('auxiliares', () => {
  it('valorDoCampo para caminho inexistente', () => {
    expect(valorDoCampo({ a: { b: 1 } }, 'a/b')).toBe(1)
    expect(valorDoCampo({ a: null }, 'a/b')).toBeNull()
  })
  it('humanizarEnum', () => {
    expect(humanizarEnum('PessoaContato')).toBe('Pessoa contato')
  })
  it('nome do arquivo sem acento', () => {
    expect(nomeArquivoCsv('Negócios ganhos', new Date(2026, 11, 4))).toBe('negocios-ganhos-2026-12-04.csv')
    expect(nomeArquivoCsv('***', new Date(2026, 0, 1))).toBe('dados-2026-01-01.csv')
  })
})
