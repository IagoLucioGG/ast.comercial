/**
 * Ajusta a altura de um iframe srcdoc à do conteúdo, para a página rolar uma vez só (sem rolagem dentro do quadro).
 * Precisa de sandbox="allow-same-origin" (sem allow-scripts: o documento continua sem executar nada).
 * Sem acesso ao conteúdo, mantém a altura do CSS.
 */
export function ajustarAlturaIframe(el: HTMLIFrameElement | null | undefined, minimo = 240): void {
  let doc: Document | null = null
  try { doc = el?.contentDocument ?? null } catch { doc = null }
  if (!el || !doc?.documentElement) return
  // offsetHeight do <html> é a altura do conteúdo (scrollHeight nunca fica menor que o próprio quadro).
  const altura = Math.max(doc.documentElement.offsetHeight, doc.body?.scrollHeight ?? 0)
  if (altura > 0) el.style.height = `${Math.max(minimo, Math.ceil(altura) + 2)}px`
}

/** Para @load: ajusta agora e de novo quando o conteúdo mudar de tamanho (imagens, largura da janela). */
export function aoCarregarIframe(e: Event, minimo = 240): void {
  const el = e.target as HTMLIFrameElement
  ajustarAlturaIframe(el, minimo)
  const raiz = el.contentDocument?.documentElement
  if (!raiz || typeof ResizeObserver === 'undefined') return
  const anterior = (el as HTMLIFrameElement & { _observador?: ResizeObserver })._observador
  anterior?.disconnect()
  const obs = new ResizeObserver(() => ajustarAlturaIframe(el, minimo))
  obs.observe(raiz)
  ;(el as HTMLIFrameElement & { _observador?: ResizeObserver })._observador = obs
}
