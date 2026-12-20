import { describe, expect, it } from 'vitest'
import { PAPEL_ASSINATURA, statusAssinatura } from '../useAssinaturaApi'

describe('statusAssinatura', () => {
  it('traduz o status do signatário e do envio', () => {
    expect(statusAssinatura('Aguardando')).toEqual({ rotulo: 'Aguardando', tom: 'info' })
    expect(statusAssinatura('Assinado')).toEqual({ rotulo: 'Assinado', tom: 'sucesso' })
    expect(statusAssinatura('Concluido')).toEqual({ rotulo: 'Assinada por todos', tom: 'sucesso' })
    expect(statusAssinatura('Recusado').tom).toBe('perigo')
    expect(statusAssinatura('Expirado').tom).toBe('aviso')
    expect(statusAssinatura('Cancelado').rotulo).toBe('Cancelado')
  })

  it('status desconhecido cai em aguardando', () => {
    expect(statusAssinatura('Qualquer').rotulo).toBe('Aguardando')
  })

  it('nomeia os papéis dos signatários', () => {
    expect(PAPEL_ASSINATURA.Contato).toBe('Contato do cliente')
    expect(PAPEL_ASSINATURA.Responsavel).toBe('Responsável da empresa')
  })
})
