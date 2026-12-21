// Aceite de Segurança e Administração: chamadas de perfis e permissões (mensagem do servidor chega à tela) e ordem dos escopos.
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { ApiError } from '@/services/api'
import { ESCOPOS, amplitude, atualizarPerfil, carregarMatriz, criarPerfil, excluirPerfil, salvarMatriz } from '../permissoesApi'

function resposta(status: number, corpo: unknown) {
  return { ok: status >= 200 && status < 300, status, text: async () => (corpo === undefined ? '' : JSON.stringify(corpo)) } as Response
}

describe('escopos de permissão', () => {
  it('ordena Todos > Da equipe > Próprios e oferece só esses três', () => {
    expect(ESCOPOS.map((e) => e.chave)).toEqual(['Todos', 'Equipe', 'Proprios'])
    expect(ESCOPOS.map((e) => e.rotulo)).toEqual(['Todos', 'Da equipe', 'Próprios'])
    expect(amplitude('Todos')).toBeGreaterThan(amplitude('Equipe'))
    expect(amplitude('Equipe')).toBeGreaterThan(amplitude('Proprios'))
  })
})

describe('chamadas de perfis', () => {
  const fetchFalso = vi.fn()
  beforeEach(() => {
    fetchFalso.mockReset()
    vi.stubGlobal('fetch', fetchFalso)
    localStorage.setItem('token', 'tok')
  })
  afterEach(() => {
    vi.unstubAllGlobals()
    localStorage.clear()
  })

  it('duplicar manda o perfil de origem; renomear usa PUT no perfil', async () => {
    fetchFalso.mockResolvedValue(resposta(200, { id: 9, nome: 'Cópia' }))
    await criarPerfil('Cópia', null, 3)
    await atualizarPerfil(9, 'Novo nome', 'desc')
    const chamadas = fetchFalso.mock.calls as [string, RequestInit][]
    const [urlCriar, optCriar] = chamadas[0]!
    const [urlRenomear, optRenomear] = chamadas[1]!
    expect(urlCriar).toBe('/api/permissoes/perfis')
    expect(optCriar.method).toBe('POST')
    expect(JSON.parse(optCriar.body as string)).toEqual({ nome: 'Cópia', descricao: null, copiarDeId: 3 })
    expect(urlRenomear).toBe('/api/permissoes/perfis/9')
    expect(optRenomear.method).toBe('PUT')
    expect((optRenomear.headers as Record<string, string>).Authorization).toBe('Bearer tok')
  })

  it('excluir perfil com usuários leva o perfil de destino; sem destino, não leva', async () => {
    fetchFalso.mockResolvedValue(resposta(204, undefined))
    await excluirPerfil(5, 2)
    await excluirPerfil(6, null)
    expect(fetchFalso.mock.calls[0]![0]).toBe('/api/permissoes/perfis/5?transferirPara=2')
    expect(fetchFalso.mock.calls[1]![0]).toBe('/api/permissoes/perfis/6')
  })

  it('a mensagem de recusa do servidor chega inteira, com o status', async () => {
    fetchFalso.mockResolvedValue(resposta(422, { erro: 'Já existe um perfil com esse nome.' }))
    const falha = await criarPerfil('Repetido', null, null).catch((e) => e)
    expect(falha).toBeInstanceOf(ApiError)
    expect((falha as ApiError).status).toBe(422)
    expect((falha as ApiError).message).toBe('Já existe um perfil com esse nome.')
  })

  it('sem corpo de erro legível usa a mensagem padrão com o status', async () => {
    fetchFalso.mockResolvedValue(resposta(403, undefined))
    const falha = await carregarMatriz(1).catch((e) => e)
    expect((falha as ApiError).message).toBe('Erro 403 ao acessar as permissões.')
  })

  it('carregar e salvar a matriz devolvem as linhas de permissão', async () => {
    const linhas = [{ perfilId: 1, entidade: 'Negocio', podeVer: true }]
    fetchFalso.mockResolvedValue(resposta(200, { permissoes: linhas }))
    expect(await carregarMatriz(1)).toEqual(linhas)
    expect(fetchFalso.mock.calls[0]![0]).toBe('/api/permissoes?perfilId=1')
    expect(await salvarMatriz(linhas as never)).toEqual(linhas)
    expect((fetchFalso.mock.calls[1]![1] as RequestInit).method).toBe('PUT')
  })
})
