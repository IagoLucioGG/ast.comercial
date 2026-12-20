/** Política de senha da empresa, como o servidor devolve em /api/autenticacao/sessao. */
export interface PoliticaSenha {
  tamanhoMinimo: number
  exigeMaiuscula: boolean
  exigeMinuscula: boolean
  exigeNumero: boolean
  exigeSimbolo: boolean
  expiracaoDias: number
  avisoDias: number
  historicoQtd: number
}

/** Regras em texto curto, na ordem em que o servidor confere. */
export function descreverPolitica(p: PoliticaSenha): string[] {
  const r = [`Ao menos ${p.tamanhoMinimo} caracteres`]
  if (p.exigeMaiuscula) r.push('Uma letra maiúscula')
  if (p.exigeMinuscula) r.push('Uma letra minúscula')
  if (p.exigeNumero) r.push('Um número')
  if (p.exigeSimbolo) r.push('Um símbolo (como ! @ # $)')
  if (p.historicoQtd > 0) r.push(`Diferente das últimas ${p.historicoQtd} senhas`)
  return r
}

/** Chave Base32 em grupos de 4 para facilitar a digitação no aplicativo. */
export function formatarChave(chave: string): string {
  return chave.replace(/\s+/g, '').match(/.{1,4}/g)?.join(' ') ?? chave
}
