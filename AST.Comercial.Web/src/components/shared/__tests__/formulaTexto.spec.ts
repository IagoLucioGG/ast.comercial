import { describe, expect, it } from 'vitest'
import { acesso, nomeTipo, normalizar, separarPalavras, variaveisDe } from '../formulaTexto'

describe('variaveisDe', () => {
  it('encontra as variáveis da fórmula sem repetir', () => {
    expect(variaveisDe('$registro.Valor > 10000 ? $registro.Valor * 0.05 : $campos.Desconto'))
      .toEqual(['$registro.Valor', '$campos.Desconto'])
  })

  it('aceita navegação e nomes entre colchetes', () => {
    expect(variaveisDe('$registro.Cliente.Nome + $campos["Nome com espaço"]'))
      .toEqual(['$registro.Cliente.Nome', '$campos["Nome com espaço"]'])
  })

  it('texto sem variável', () => {
    expect(variaveisDe("'R$ ' + 10")).toEqual([])
  })
})

describe('acesso', () => {
  it('usa ponto para identificadores e colchetes para o resto', () => {
    expect(acesso('$registro', 'Valor')).toBe('$registro.Valor')
    expect(acesso('$campos', 'Código ERP')).toBe('$campos["Código ERP"]')
    expect(acesso('$campos', '2Via')).toBe('$campos["2Via"]')
  })
})

describe('textos', () => {
  it('separa palavras do nome técnico', () => {
    expect(separarPalavras('PrevisaoFechamento')).toBe('Previsao Fechamento')
    expect(separarPalavras('$cliente')).toBe('Cliente')
  })

  it('normaliza para a busca', () => {
    expect(normalizar('Previsão de Fechamento')).toBe('previsao de fechamento')
  })

  it('nome amigável do tipo', () => {
    expect(nomeTipo('Moeda')).toBe('Moeda')
    expect(nomeTipo('Booleano')).toBe('Sim/Não')
    expect(nomeTipo('enum:TipoAtividade')).toBe('Lista')
    expect(nomeTipo('Desconhecido')).toBe('Desconhecido')
  })
})
