import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { ApiError, apiRequest, montarQuery, odataAction, odataGet, odataRequest, odataTodos } from '../api'

function resposta(status: number, corpo?: unknown): Response {
  return new Response(corpo === undefined ? null : JSON.stringify(corpo), { status })
}

describe('montarQuery', () => {
  it('ignora vazios e codifica valores', () => {
    expect(montarQuery({ $filter: "Nome eq 'A&B'", $top: 10, $skip: undefined, busca: '', x: null })).toBe("?$filter=Nome%20eq%20'A%26B'&$top=10")
    expect(montarQuery({})).toBe('')
  })
})

describe('requisições', () => {
  let original: Location
  beforeEach(() => {
    localStorage.clear()
    localStorage.setItem('token', 'tk')
    original = window.location
    // window.location.href é atribuído no 401: troca por um objeto simples para não navegar no jsdom.
    Object.defineProperty(window, 'location', { configurable: true, value: { href: '/' } })
  })
  afterEach(() => {
    Object.defineProperty(window, 'location', { configurable: true, value: original })
  })

  it('odataGet monta a query e envia o token', async () => {
    const fetch = vi.fn().mockResolvedValue(resposta(200, { value: [] }))
    vi.stubGlobal('fetch', fetch)
    await odataGet('Negocios', { top: 5, filter: "Titulo eq 'a b'", orderby: 'Id', count: true })

    const [url, opcoes] = fetch.mock.calls[0]!
    expect(url).toBe("/odata/Negocios?$top=5&$filter=Titulo%20eq%20'a%20b'&$orderby=Id&$count=true")
    expect(opcoes.headers.Authorization).toBe('Bearer tk')
  })

  it('toda requisição sai com prazo (não fica pendente para sempre)', async () => {
    const fetch = vi.fn().mockResolvedValue(resposta(200, {}))
    vi.stubGlobal('fetch', fetch)
    await apiRequest('GET', '/api/x')
    expect(fetch.mock.calls[0]![1].signal).toBeInstanceOf(AbortSignal)
  })

  it('requisição que estoura o prazo vira erro', async () => {
    vi.stubGlobal('fetch', vi.fn().mockRejectedValue(new DOMException('The operation timed out.', 'TimeoutError')))
    await expect(apiRequest('GET', '/api/x')).rejects.toMatchObject({ name: 'TimeoutError' })
  })

  it('erro do servidor vira ApiError com a mensagem dele', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(resposta(422, { erro: 'Preencha o campo "Título".', status: 422 })))
    const erro = (await odataRequest('POST', 'Negocios', {}).catch((e: unknown) => e)) as ApiError
    expect(erro).toBeInstanceOf(ApiError)
    expect(erro.status).toBe(422)
    expect(erro.message).toBe('Preencha o campo "Título".')
  })

  it('sem mensagem legível usa "status em url"', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(new Response('<html>', { status: 500 })))
    await expect(apiRequest('GET', '/api/x')).rejects.toThrow('500 em /api/x')
  })

  it('aceita mensagem no formato OData { error: { message } }', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(resposta(400, { error: { message: 'The query specified in the URI is not valid.' } })))
    await expect(odataRequest('GET', 'Negocios')).rejects.toThrow('The query specified')
  })

  it('corpo vazio (204) não quebra', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(resposta(204)))
    await expect(odataAction('Negocios', 1, 'Ganhar')).resolves.toBeNull()
  })

  it('401 renova o token e repete a requisição', async () => {
    localStorage.setItem('refreshToken', 'rt')
    const fetch = vi.fn()
      .mockResolvedValueOnce(resposta(401))
      .mockResolvedValueOnce(resposta(200, { token: 'novo' }))
      .mockResolvedValueOnce(resposta(200, { ok: true }))
    vi.stubGlobal('fetch', fetch)

    await expect(apiRequest('GET', '/api/metas/progresso')).resolves.toEqual({ ok: true })
    expect(fetch.mock.calls[2]?.[1].headers.Authorization).toBe('Bearer novo')
  })

  it('401 sem conseguir renovar encerra a sessão', async () => {
    localStorage.setItem('refreshToken', 'rt')
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(resposta(401)))

    await expect(apiRequest('GET', '/api/x')).rejects.toMatchObject({ status: 401 })
    expect(localStorage.getItem('token')).toBeNull()
    expect(window.location.href).toBe('/login')
  })

  it('odataTodos pagina de 100 em 100 até a última página', async () => {
    const pagina = (n: number) => Array.from({ length: n }, (_, i) => ({ Id: i }))
    const fetch = vi.fn()
      .mockResolvedValueOnce(resposta(200, { value: pagina(100) }))
      .mockResolvedValueOnce(resposta(200, pagina(30))) // rota "@" devolve array puro
    vi.stubGlobal('fetch', fetch)

    const itens = await odataTodos('Clientes?$orderby=Id')
    expect(itens).toHaveLength(130)
    expect(fetch.mock.calls.map((c) => c[0])).toEqual([
      '/odata/Clientes?$orderby=Id&$top=100&$skip=0',
      '/odata/Clientes?$orderby=Id&$top=100&$skip=100',
    ])
  })
})
