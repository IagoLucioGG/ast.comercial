import { describe, expect, it } from 'vitest'
import { NOMES_ENTIDADE, NOMES_GATILHO, NOMES_STATUS_FILA, nomeEnum } from '../filaEnums'

// Os números abaixo são os do servidor (TipoGatilho, EntidadeAlvo, StatusFila). AceiteAutomacoesTests
// (Numeros_dos_enums_que_a_tela_da_fila_decodifica_nao_mudam) confere a mesma lista do lado C#.
describe('nomeEnum da fila de automações', () => {
  it('decodifica o gatilho pelo número do servidor', () => {
    expect(nomeEnum(0, NOMES_GATILHO)).toBe('Criado')
    expect(nomeEnum(12, NOMES_GATILHO)).toBe('EtiquetaAdicionada')
    expect(nomeEnum(13, NOMES_GATILHO)).toBe('Periodicamente')
    expect(nomeEnum(14, NOMES_GATILHO)).toBe('PropostaVisualizada')
    expect(nomeEnum(15, NOMES_GATILHO)).toBe('PropostaVencendo')
    expect(nomeEnum(16, NOMES_GATILHO)).toBe('EtiquetaRemovida')
  })

  it('decodifica entidade e status', () => {
    expect(nomeEnum(1, NOMES_ENTIDADE)).toBe('Negocio')
    expect(nomeEnum(11, NOMES_ENTIDADE)).toBe('Proposta')
    expect(nomeEnum(15, NOMES_ENTIDADE)).toBe('PessoaContato')
    expect(nomeEnum(4, NOMES_STATUS_FILA)).toBe('FalhaDefinitiva')
    expect(nomeEnum(5, NOMES_STATUS_FILA)).toBe('Cancelado')
  })

  it('aceita o nome quando o servidor já manda texto e devolve o número desconhecido como texto', () => {
    expect(nomeEnum('EtapaMudou', NOMES_GATILHO)).toBe('EtapaMudou')
    expect(nomeEnum(99, NOMES_GATILHO)).toBe('99')
    expect(nomeEnum(null, NOMES_GATILHO)).toBe('')
  })

  it('tem 17 gatilhos, 16 entidades e 6 status, na ordem do servidor', () => {
    expect(NOMES_GATILHO).toHaveLength(17)
    expect(NOMES_ENTIDADE).toHaveLength(16)
    expect(NOMES_STATUS_FILA).toEqual(['Pendente', 'EmExecucao', 'Concluido', 'Falha', 'FalhaDefinitiva', 'Cancelado'])
  })
})
