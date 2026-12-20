// Máscara de preenchimento de campo de texto. Mesma regra do servidor (MascaraCampo.cs):
// 9 (ou #) = dígito, A = letra, * = qualquer caractere; o resto é literal. Ex.: AAA-9999.

const ehPosicao = (m: string) => m === '9' || m === '#' || m === 'A' || m === '*'

function cabe(m: string, c: string): boolean {
  if (m === '9' || m === '#') return c >= '0' && c <= '9'
  if (m === 'A') return /\p{L}/u.test(c)
  return !/\p{Cc}/u.test(c)
}

/**
 * Formata o que o usuário digitou segundo a máscara: descarta o que não cabe e insere os literais.
 * Com `apagando`, tira os literais soltos no fim (senão o Backspace voltaria a escrevê-los).
 */
export function aplicarMascara(mascara: string, entrada: string, apagando = false): string {
  const m = [...mascara]
  let saida = ''
  let p = 0
  for (const c of entrada) {
    let usado = false
    while (!usado && p < m.length) {
      const alvo = m[p]!
      if (!ehPosicao(alvo)) {
        saida += alvo
        p++
        if (alvo === c) usado = true // o usuário digitou o próprio literal
      } else {
        if (cabe(alvo, c)) { saida += c; p++ }
        usado = true // não coube: descarta o caractere
      }
    }
    if (p >= m.length && !usado) break
  }
  if (apagando) while (saida.length && !ehPosicao(m[[...saida].length - 1]!)) saida = [...saida].slice(0, -1).join('')
  return saida
}

/** O valor completo bate com a máscara (mesmo tamanho, cada caractere na sua posição)? */
export function confereMascara(mascara: string, valor: string): boolean {
  const m = [...mascara], v = [...valor]
  if (m.length !== v.length) return false
  return m.every((alvo, i) => (ehPosicao(alvo) ? cabe(alvo, v[i]!) : alvo === v[i]))
}

/** Exemplo do formato: 9 vira 0, A vira A, * vira X (AAA-9999 → AAA-0000). */
export function exemploMascara(mascara: string): string {
  return [...mascara].map((m) => (m === '9' || m === '#' ? '0' : m === '*' ? 'X' : m)).join('')
}
