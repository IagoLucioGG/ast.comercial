// Fuso horário da conta (empresa). Vem de /api/permissoes/minhas e vale para datas e horários mostrados na tela.
export const FUSO_PADRAO = 'America/Sao_Paulo'

let fuso = FUSO_PADRAO

/** Define o fuso da conta. Id desconhecido pelo navegador volta para Brasília. */
export function definirFusoConta(id: string | null | undefined): void {
  if (!id) { fuso = FUSO_PADRAO; return }
  try {
    new Intl.DateTimeFormat('pt-BR', { timeZone: id })
    fuso = id
  } catch {
    fuso = FUSO_PADRAO
  }
}

/** Id IANA do fuso da conta (padrão America/Sao_Paulo). */
export const fusoDaConta = (): string => fuso
