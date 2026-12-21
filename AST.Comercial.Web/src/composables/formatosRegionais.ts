// Idioma/região da conta: formatos de número, moeda, data e telefone. NÃO traduz a interface (os textos seguem em português).
// Mesma lista de países e idiomas do servidor (FormatosRegionais.cs).
import { aplicarMascara } from './mascaraCampo'

export type IdiomaConta = 'pt-BR' | 'en-US' | 'es'

export interface PaisConta { codigo: string; nome: string; ddi: string; mascara: string }

export const IDIOMAS: { valor: IdiomaConta; rotulo: string }[] = [
  { valor: 'pt-BR', rotulo: 'Português (Brasil)' },
  { valor: 'en-US', rotulo: 'English (United States)' },
  { valor: 'es', rotulo: 'Español' },
]

/** Máscara do número nacional (sem o DDI), no padrão do sistema: 9 = dígito. */
export const PAISES: PaisConta[] = [
  { codigo: 'BR', nome: 'Brasil', ddi: '55', mascara: '(99) 99999-9999' },
  { codigo: 'PT', nome: 'Portugal', ddi: '351', mascara: '999 999 999' },
  { codigo: 'US', nome: 'Estados Unidos', ddi: '1', mascara: '(999) 999-9999' },
  { codigo: 'AR', nome: 'Argentina', ddi: '54', mascara: '(99) 9999-9999' },
  { codigo: 'MX', nome: 'México', ddi: '52', mascara: '(99) 9999 9999' },
  { codigo: 'ES', nome: 'Espanha', ddi: '34', mascara: '999 99 99 99' },
  { codigo: 'CL', nome: 'Chile', ddi: '56', mascara: '9 9999 9999' },
  { codigo: 'CO', nome: 'Colômbia', ddi: '57', mascara: '999 999 9999' },
  { codigo: 'UY', nome: 'Uruguai', ddi: '598', mascara: '9999 9999' },
  { codigo: 'PY', nome: 'Paraguai', ddi: '595', mascara: '(999) 999-999' },
  { codigo: 'PE', nome: 'Peru', ddi: '51', mascara: '999 999 999' },
  { codigo: 'GB', nome: 'Reino Unido', ddi: '44', mascara: '9999 999999' },
]

const LOCALES: Record<IdiomaConta, string> = { 'pt-BR': 'pt-BR', 'en-US': 'en-US', es: 'es-ES' }

let idioma: IdiomaConta = 'pt-BR'
let pais = 'BR'

/** Define o idioma e o país da conta. Valor desconhecido volta ao padrão (pt-BR, BR). */
export function definirRegiaoConta(novoIdioma: string | null | undefined, novoPais: string | null | undefined): void {
  idioma = (IDIOMAS.find((i) => i.valor === novoIdioma)?.valor) ?? 'pt-BR'
  pais = PAISES.find((p) => p.codigo === (novoPais ?? '').toUpperCase())?.codigo ?? 'BR'
}

export const idiomaDaConta = (): IdiomaConta => idioma
export const paisDaConta = (): string => pais
/** Locale para Intl / toLocaleString (pt-BR, en-US ou es-ES). */
export const localeConta = (): string => LOCALES[idioma]

export const formatarNumero = (n: number, opcoes?: Intl.NumberFormatOptions): string => n.toLocaleString(localeConta(), opcoes)

/** Número com 2 casas, antes do símbolo da moeda (ex.: "R$ 1.200,00" / "R$ 1,200.00"). */
export function formatarMoeda(n: number, simbolo = 'R$'): string {
  return `${simbolo} ${formatarNumero(n, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`
}

export function formatarData(d: Date | string, comHora = false, fuso?: string): string {
  const data = typeof d === 'string' ? new Date(d) : d
  if (Number.isNaN(data.getTime())) return '-'
  return comHora
    ? data.toLocaleString(localeConta(), { dateStyle: 'short', timeStyle: 'short', timeZone: fuso })
    : data.toLocaleDateString(localeConta(), { timeZone: fuso })
}

export function paisPorCodigo(codigo: string | null | undefined): PaisConta | undefined {
  return PAISES.find((p) => p.codigo === (codigo ?? '').trim().toUpperCase())
}

const semAcento = (s: string) => s.normalize('NFD').replace(/\p{M}/gu, '').toLowerCase().trim()
const SINONIMOS: Record<string, string> = {
  brazil: 'BR', 'estados unidos da america': 'US', eua: 'US', usa: 'US', 'united states': 'US', 'reino unido': 'GB', inglaterra: 'GB',
  mexico: 'MX', spain: 'ES', espana: 'ES',
}

/** País a partir do texto livre do cadastro do cliente (código ISO ou nome em português). */
export function paisDoTexto(texto: string | null | undefined): PaisConta | undefined {
  const t = semAcento(texto ?? '')
  if (!t) return undefined
  return paisPorCodigo(t) ?? PAISES.find((p) => semAcento(p.nome) === t) ?? paisPorCodigo(SINONIMOS[t])
}

/** Máscara do telefone do país (o da conta se não informado). */
export const mascaraTelefone = (codigoPais?: string | null): string => (paisPorCodigo(codigoPais) ?? paisPorCodigo(pais)!).mascara

/** Aplica a máscara do país ao que o usuário digita (descarta o que não é dígito). */
export function aplicarMascaraTelefone(entrada: string, codigoPais?: string | null, apagando = false): string {
  const digitos = entrada.replace(/\D/g, '')
  const codigo = (paisPorCodigo(codigoPais) ?? paisPorCodigo(pais)!).codigo
  // Brasil: fixo tem 10 dígitos (9999-9999) e celular 11 (99999-9999).
  const mascara = codigo === 'BR' && digitos.length <= 10 ? '(99) 9999-9999' : mascaraTelefone(codigo)
  return aplicarMascara(mascara, digitos, apagando)
}

/**
 * Telefone para exibir. Do país da conta: só o número com a máscara. De outro país: com o DDI (+351 912 345 678),
 * para que quem liga de fora saiba o código. Número que já vem com "+" é mantido.
 */
export function telefoneComDdi(telefone: string | null | undefined, paisDoCliente?: string | null, paisDaContaCodigo: string = pais): string {
  const bruto = (telefone ?? '').trim()
  if (!bruto) return ''
  if (bruto.startsWith('+')) return bruto
  const doCliente = paisDoTexto(paisDoCliente) ?? paisPorCodigo(paisDaContaCodigo)
  const daConta = paisPorCodigo(paisDaContaCodigo)
  if (!doCliente || !daConta || doCliente.codigo === daConta.codigo) return bruto
  const digitos = bruto.replace(/\D/g, '')
  if (digitos.startsWith(doCliente.ddi) && digitos.length > doCliente.ddi.length + 6) return `+${digitos.slice(0, doCliente.ddi.length)} ${digitos.slice(doCliente.ddi.length)}`
  return `+${doCliente.ddi} ${bruto}`
}
