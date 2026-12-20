import { describe, expect, it } from 'vitest'
import { corDoTextoSobre, estiloAcao, textosFunil } from '../textosFunil'

describe('textosFunil', () => {
  it('sem configuração mantém os textos de sempre', () => {
    for (const f of [undefined, null, {}, { nomeSingular: '', nomePlural: '  ', unidadeFeminina: false }]) {
      const t = textosFunil(f)
      expect(t.singular).toBe('Negócio')
      expect(t.plural).toBe('Negócios')
      expect(t.novo).toBe('Novo negócio')
      expect(t.nenhum).toBe('Nenhum negócio')
      expect(t.meus).toBe('Meus negócios')
      expect(t.artigo).toBe('o')
      expect(t.ganhar).toBe('Ganhar')
      expect(t.perder).toBe('Perder')
      expect(t.tituloGanhar).toBe('Ganhar negócio')
      expect(t.tituloPerder).toBe('Perder negócio')
      expect(t.corGanhar).toBeNull()
      expect(t.corPerder).toBeNull()
      expect(t.icone).toBeNull()
      expect(t.cor).toBeNull()
    }
  })

  it('nome feminino usa artigo e flexão no feminino', () => {
    const t = textosFunil({ nomeSingular: 'Oportunidade', nomePlural: 'Oportunidades', unidadeFeminina: true })
    expect(t.artigo).toBe('a')
    expect(t.este).toBe('esta')
    expect(t.novo).toBe('Nova oportunidade')
    expect(t.nenhum).toBe('Nenhuma oportunidade')
    expect(t.meus).toBe('Minhas oportunidades')
    expect(t.flexionar('aberto')).toBe('aberta')
    expect(t.flexionar('perdido')).toBe('perdida')
    expect(`${t.nenhum} ${t.flexionar('ganho')} nesta etapa.`).toBe('Nenhuma oportunidade ganha nesta etapa.')
  })

  it('nome masculino usa o masculino', () => {
    const t = textosFunil({ nomeSingular: 'Projeto', nomePlural: 'Projetos', unidadeFeminina: false })
    expect(t.novo).toBe('Novo projeto')
    expect(t.nenhum).toBe('Nenhum projeto')
    expect(t.flexionar('aberto')).toBe('aberto')
    expect(t.plural).toBe('Projetos')
  })

  it('conta no singular e no plural', () => {
    const t = textosFunil({ nomeSingular: 'Projeto', nomePlural: 'Projetos' })
    expect(t.contagem(0)).toBe('0 projetos')
    expect(t.contagem(1)).toBe('1 projeto')
    expect(t.contagem(5)).toBe('5 projetos')
    expect(textosFunil().contagem(1)).toBe('1 negócio')
  })

  it('normaliza maiúsculas e espaços', () => {
    const t = textosFunil({ nomeSingular: ' oportunidade ', nomePlural: 'OPORTUNIDADES', unidadeFeminina: true })
    expect(t.singular).toBe('Oportunidade')
    expect(t.singularMin).toBe('oportunidade')
    expect(t.pluralMin).toBe('oportunidades')
  })

  it('só singular ou só plural não vale: volta ao padrão', () => {
    expect(textosFunil({ nomeSingular: 'Projeto' }).novo).toBe('Novo negócio')
    expect(textosFunil({ nomePlural: 'Projetos', unidadeFeminina: true }).novo).toBe('Novo negócio')
    expect(textosFunil({ nomePlural: 'Projetos', unidadeFeminina: true }).feminino).toBe(false)
  })

  it('verbos dos botões entram nos títulos e nas confirmações', () => {
    const t = textosFunil({ nomeSingular: 'Projeto', nomePlural: 'Projetos', textoGanhar: 'Fechar', textoPerder: 'Cancelar' })
    expect(t.ganhar).toBe('Fechar')
    expect(t.perder).toBe('Cancelar')
    expect(t.tituloGanhar).toBe('Fechar projeto')
    expect(t.confirmarGanhar).toBe('Fechar este projeto?')
    expect(t.confirmarPerder).toBe('Cancelar este projeto?')
    const f = textosFunil({ nomeSingular: 'Oportunidade', nomePlural: 'Oportunidades', unidadeFeminina: true, textoGanhar: 'Fechar' })
    expect(f.confirmarGanhar).toBe('Fechar esta oportunidade?')
    expect(f.perder).toBe('Perder')
    expect(f.verboGanharProprio).toBe(true)
    expect(f.verboPerderProprio).toBe(false)
    expect(textosFunil().verboGanharProprio).toBe(false)
  })

  it('aceita só cor #RRGGBB e ícone da lista', () => {
    const t = textosFunil({ cor: '#3B82F6', corGanhar: 'verde', corPerder: '#B91C1C', icone: 'mdi-target' })
    expect(t.cor).toBe('#3B82F6')
    expect(t.corGanhar).toBeNull()
    expect(t.corPerder).toBe('#B91C1C')
    expect(t.icone).toBe('mdi-target')
    expect(textosFunil({ icone: 'mdi-qualquer-coisa' }).icone).toBeNull()
  })
})

describe('estiloAcao', () => {
  it('sem cor não mexe no estilo', () => {
    expect(estiloAcao(null, 'cheio')).toBeUndefined()
    expect(estiloAcao(undefined, 'contorno')).toBeUndefined()
  })
  it('aplica a cor conforme a forma do botão', () => {
    expect(estiloAcao('#22C55E', 'texto')).toEqual({ color: '#22C55E' })
    expect(estiloAcao('#22C55E', 'contorno')).toEqual({ borderColor: '#22C55E80', color: '#22C55E' })
    expect(estiloAcao('#000000', 'cheio')).toEqual({ background: '#000000', borderColor: '#000000', color: '#ffffff' })
  })
  it('escolhe texto legível sobre o fundo', () => {
    expect(corDoTextoSobre('#FFFF00')).toBe('#000000')
    expect(corDoTextoSobre('#1E3A8A')).toBe('#ffffff')
  })
})
