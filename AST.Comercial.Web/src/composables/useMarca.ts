// Marca da empresa no app (e nas páginas públicas): variáveis CSS, nome, logo, título e favicon.
// Sem marca configurada nada é aplicado e a aparência padrão do sistema continua como está.
import { computed, onBeforeUnmount, onMounted, ref, type Ref } from 'vue'
import { NOME_PADRAO, normalizarCor, variaveisDaMarca, type MarcaConta } from './marca'

const marca = ref<MarcaConta | null>(null)
let aplicadas: string[] = []
const FAVICON_PADRAO = '/favicon.png'

function definirFavicon(url: string | null): void {
  let link = document.querySelector<HTMLLinkElement>('link[rel~="icon"]')
  if (!link) {
    link = document.createElement('link')
    link.rel = 'icon'
    document.head.appendChild(link)
  }
  link.removeAttribute('type')
  link.href = url ?? FAVICON_PADRAO
}

/** Aplica a marca da conta ao documento. Nulo ou sem nada configurado: volta ao padrão. */
export function aplicarMarca(m: MarcaConta | null | undefined): void {
  limparVariaveis()
  marca.value = m ?? null
  const raiz = document.documentElement
  const vars = variaveisDaMarca(m?.corPrincipal, m?.corDestaque)
  for (const [nome, valor] of Object.entries(vars)) raiz.style.setProperty(nome, valor)
  aplicadas = Object.keys(vars)
  document.title = m?.nomeSistemaPersonalizado ? m.nomeSistemaPersonalizado : NOME_PADRAO
  definirFavicon(m?.faviconUrl ?? null)
}

function limparVariaveis(): void {
  for (const nome of aplicadas) document.documentElement.style.removeProperty(nome)
  aplicadas = []
}

export function limparMarca(): void {
  aplicarMarca(null)
}

/** Marca em uso no app: nome exibido, logo e se há personalização. */
export function useMarca() {
  return {
    marca,
    nomeSistema: computed(() => marca.value?.nomeSistemaPersonalizado || NOME_PADRAO),
    personalizado: computed(() => !!marca.value?.nomeSistemaPersonalizado),
    logoUrl: computed(() => marca.value?.logoUrl ?? null),
  }
}

interface MarcaPublica {
  nomeSistema: string
  nomeEmpresa: string | null
  corPrincipal: string | null
  corDestaque: string | null
  logoUrl: string | null
  faviconUrl: string | null
}

/**
 * Marca para as páginas públicas (proposta e formulário externo), pelo token da própria página.
 * Devolve o estilo (variáveis CSS) para o elemento raiz da página e a logo. Falha ou sem marca: página como sempre.
 */
export function useMarcaPublica(tipo: 'proposta' | 'formulario', token: Ref<string>) {
  const dados = ref<MarcaPublica | null>(null)
  onMounted(async () => {
    if (!token.value) return
    try {
      const res = await fetch(`/api/publico/marca/${tipo}/${encodeURIComponent(token.value)}`)
      if (!res.ok) return
      dados.value = (await res.json()) as MarcaPublica
      const d = dados.value
      if (d.faviconUrl) definirFavicon(d.faviconUrl)
    } catch { /* sem marca: a página fica no padrão */ }
  })
  onBeforeUnmount(() => {
    if (dados.value?.faviconUrl) definirFavicon(null)
  })
  const estilo = computed<Record<string, string>>((): Record<string, string> => {
    const destaque = normalizarCor(dados.value?.corDestaque)
    const vars: Record<string, string> = {}
    if (destaque) { vars['--p-acento'] = destaque; vars['--accent'] = destaque }
    return vars
  })
  return { dados, estilo, logoUrl: computed(() => dados.value?.logoUrl ?? null) }
}
