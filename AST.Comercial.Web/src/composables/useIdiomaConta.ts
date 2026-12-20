// Idioma da conta e título do campo nesse idioma. Ponto único: o servidor devolve o idioma em GET api/idioma-conta
// (hoje sempre pt-BR; quando o idioma da conta existir em Empresa, é só ligar lá). O pt-BR (Nome) é sempre a reserva.
import { ref } from 'vue'
import { apiRequest } from '@/services/api'

export type IdiomaConta = 'pt-BR' | 'en-US' | 'es'

const idioma = ref<IdiomaConta>('pt-BR')
let carregado: Promise<void> | null = null

/** Idioma lido da conta (uma consulta por sessão; falha = pt-BR). */
export function carregarIdiomaConta(): Promise<void> {
  carregado ??= apiRequest<{ idioma?: string }>('GET', '/api/idioma-conta')
    .then((r) => { idioma.value = r?.idioma === 'en-US' || r?.idioma === 'es' ? r.idioma : 'pt-BR' })
    .catch(() => { idioma.value = 'pt-BR' })
  return carregado
}

/** Título no idioma pedido; sem tradução cadastrada, o nome em pt-BR. */
export function rotuloNoIdioma(c: { Nome: string; RotuloEnUs?: string | null; RotuloEs?: string | null } | null | undefined, lang: IdiomaConta): string {
  if (!c) return ''
  const traduzido = lang === 'en-US' ? c.RotuloEnUs : lang === 'es' ? c.RotuloEs : null
  return traduzido?.trim() || c.Nome
}

export function useIdiomaConta() {
  void carregarIdiomaConta()
  return { idioma, rotuloDoCampo: (c: Parameters<typeof rotuloNoIdioma>[0]) => rotuloNoIdioma(c, idioma.value) }
}

/** Só para testes: volta ao estado inicial. */
export function reiniciarIdiomaConta(valor: IdiomaConta = 'pt-BR') { idioma.value = valor; carregado = null }
