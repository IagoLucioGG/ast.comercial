import { apiRequest, odataRequest } from '@/services/api'

/** Assinatura eletrônica: configuração (admin) e envio/status na proposta. As credenciais nunca vêm do servidor. */
export interface ConfiguracaoAssinatura {
  habilitado: boolean
  provedor: string
  producao: boolean
  cofre: string | null
  tokenConfigurado: boolean
  chaveSecretaConfigurada: boolean
  segredoWebhookConfigurado: boolean
  urlWebhook: string
  provedores: string[]
}

export interface SalvarConfiguracaoAssinatura {
  habilitado: boolean
  provedor: string
  producao: boolean
  cofre?: string | null
  token?: string | null
  chaveSecreta?: string | null
  segredoWebhook?: string | null
  removerCredenciais?: boolean
}

export interface SignatarioAssinatura { id: number; nome: string; email: string; papel: string; status: string; assinadoEm: string | null }

export interface EnvelopeAssinatura {
  id: number; provedor: string; status: string; criadoEm: string; enviadoPor: string | null; concluidoEm: string | null
  motivoRecusa: string | null; temPdfAssinado: boolean; ultimaConsultaEm: string | null; signatarios: SignatarioAssinatura[]
}

export interface SugestaoSignatario { nome: string; email: string }

export interface AssinaturaProposta {
  disponivel: boolean
  provedor: string | null
  sugestoes: { contato: SugestaoSignatario | null; responsavel: SugestaoSignatario | null }
  atual: EnvelopeAssinatura | null
  anteriores: EnvelopeAssinatura[]
}

export const PROVEDORES_ASSINATURA = ['Clicksign', 'D4Sign']

export const obterConfiguracaoAssinatura = () => apiRequest<ConfiguracaoAssinatura>('GET', '/api/assinatura-eletronica/configuracao')
export const salvarConfiguracaoAssinatura = (c: SalvarConfiguracaoAssinatura) =>
  apiRequest<ConfiguracaoAssinatura>('PUT', '/api/assinatura-eletronica/configuracao', c)
export const testarConexaoAssinatura = () => apiRequest<{ ok: boolean; mensagem: string }>('POST', '/api/assinatura-eletronica/configuracao/testar')

export const obterAssinatura = (propostaId: number) => odataRequest<AssinaturaProposta>('GET', `Propostas(${propostaId})/Assinatura`)
export const enviarParaAssinatura = (propostaId: number, signatarios: { nome: string; email: string; papel: string }[], mensagem: string) =>
  odataRequest<AssinaturaProposta>('POST', `Propostas(${propostaId})/EnviarAssinatura`, { signatarios, mensagem })
export const cancelarAssinatura = (propostaId: number) => odataRequest<AssinaturaProposta>('POST', `Propostas(${propostaId})/CancelarAssinatura`, {})
export const atualizarAssinatura = (propostaId: number) => odataRequest<AssinaturaProposta>('POST', `Propostas(${propostaId})/AtualizarAssinatura`, {})

type Tom = 'neutro' | 'sucesso' | 'perigo' | 'aviso' | 'info'

/** Rótulo e cor do status do envio e de cada signatário. */
export function statusAssinatura(status: string): { rotulo: string; tom: Tom } {
  switch (status) {
    case 'Assinado': return { rotulo: 'Assinado', tom: 'sucesso' }
    case 'Concluido': return { rotulo: 'Assinada por todos', tom: 'sucesso' }
    case 'Recusado': return { rotulo: 'Recusado', tom: 'perigo' }
    case 'Expirado': return { rotulo: 'Expirado', tom: 'aviso' }
    case 'Cancelado': return { rotulo: 'Cancelado', tom: 'neutro' }
    default: return { rotulo: 'Aguardando', tom: 'info' }
  }
}

export const PAPEL_ASSINATURA: Record<string, string> = { Contato: 'Contato do cliente', Responsavel: 'Responsável da empresa', Outro: 'Outro' }
