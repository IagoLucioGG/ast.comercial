import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { usePermissoes } from '../usePermissoes'

function resposta(status: number, corpo: unknown): Response {
  return new Response(JSON.stringify(corpo), { status, headers: { 'Content-Type': 'application/json' } })
}

const vendedor = {
  usuarioId: 7,
  perfil: 'Vendedor',
  perfilNome: 'Vendedor externo',
  administrador: false,
  equipe: [7, 8],
  modulos: { pedidos: false, vendasIntegradasErp: true, nomeErp: 'Bimer' },
  permissoes: [
    { entidade: 'Negocio', podeVer: true, podeCriar: true, podeEditar: true, podeExcluir: false, escopo: 'Equipe', escopoEditar: 'Proprios', podeGanharPerder: true, podeReabrir: false },
    { entidade: 'Cliente', podeVer: true, podeCriar: false, podeEditar: true, podeExcluir: false, escopo: 'Todos' },
  ],
}

describe('usePermissoes', () => {
  beforeEach(() => {
    localStorage.clear()
    localStorage.setItem('token', 'tk')
    usePermissoes().limpar()
  })
  afterEach(() => usePermissoes().limpar())

  it('antes de carregar não esconde nada (o servidor é quem barra)', () => {
    const p = usePermissoes()
    expect(p.pode('Negocio', 'excluir')).toBe(true)
    expect(p.escopo('Negocio')).toBe('Todos')
  })

  it('aplica a matriz do perfil', async () => {
    const fetch = vi.fn().mockResolvedValue(resposta(200, vendedor))
    vi.stubGlobal('fetch', fetch)
    const p = usePermissoes()
    await p.carregar()

    expect(fetch).toHaveBeenCalledWith('/api/permissoes/minhas', { headers: { Authorization: 'Bearer tk' } })
    expect(p.pode('Negocio')).toBe(true)
    expect(p.pode('Negocio', 'excluir')).toBe(false)
    expect(p.pode('Negocio', 'ganharPerder')).toBe(true)
    expect(p.pode('Negocio', 'reabrir')).toBe(false)
    expect(p.pode('Cliente', 'criar')).toBe(false)
    expect(p.pode('Automacao')).toBe(false) // sem linha: sem acesso
    expect(p.escopo('Negocio')).toBe('Equipe')
    expect(p.escopo('Negocio', 'editar')).toBe('Proprios')
    expect(p.escopo('Negocio', 'excluir')).toBe('Equipe') // sem escopo próprio: o de ver
    expect(p.perfilNome.value).toBe('Vendedor externo')
    expect(p.equipe.value).toEqual([7, 8])
    expect(p.vendasIntegradas.value).toBe(true)
    expect(p.nomeErp.value).toBe('Bimer')
  })

  it('ganhar/perder e reabrir sem flag seguem o editar', async () => {
    const semFlags = { ...vendedor, permissoes: [{ entidade: 'Negocio', podeVer: true, podeCriar: false, podeEditar: false, podeExcluir: false, escopo: 'Todos' }] }
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(resposta(200, semFlags)))
    const p = usePermissoes()
    await p.carregar()
    expect(p.pode('Negocio', 'ganharPerder')).toBe(false)
    expect(p.pode('Negocio', 'reabrir')).toBe(false)
  })

  it('mesclar só vale com a flag do perfil e com permissão de editar', async () => {
    const perfil = {
      ...vendedor,
      permissoes: [
        { entidade: 'Cliente', podeVer: true, podeCriar: false, podeEditar: true, podeExcluir: false, escopo: 'Todos', podeMesclar: true },
        { entidade: 'Negocio', podeVer: true, podeCriar: false, podeEditar: false, podeExcluir: false, escopo: 'Todos', podeMesclar: true },
        { entidade: 'PessoaContato', podeVer: true, podeCriar: false, podeEditar: true, podeExcluir: false, escopo: 'Todos' },
      ],
    }
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(resposta(200, perfil)))
    const p = usePermissoes()
    await p.carregar()
    expect(p.pode('Cliente', 'mesclar')).toBe(true)
    expect(p.pode('Negocio', 'mesclar')).toBe(false) // sem editar
    expect(p.pode('PessoaContato', 'mesclar')).toBe(false) // sem a flag
  })
  it('administrador pode tudo, menos módulo desligado', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(resposta(200, { ...vendedor, administrador: true, permissoes: [] })))
    const p = usePermissoes()
    await p.carregar()
    expect(p.pode('Automacao', 'excluir')).toBe(true)
    expect(p.escopo('Negocio')).toBe('Todos')
    expect(p.pode('Pedido')).toBe(false)
  })

  it('módulo desligado esconde as entidades dele, inclusive para o administrador', async () => {
    const modulos = { pedidos: true, vendasIntegradasErp: false, nomeErp: null, atividades: false, propostas: false, ast: false }
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(resposta(200, { ...vendedor, administrador: true, permissoes: [], modulos })))
    const p = usePermissoes()
    await p.carregar()
    expect(p.moduloAtivo('atividades')).toBe(false)
    expect(p.moduloAtivo('ast')).toBe(false)
    expect(p.moduloAtivo('metas')).toBe(true) // ausente = ligado
    expect(p.pode('Atividade', 'ver')).toBe(false)
    expect(p.pode('Proposta', 'criar')).toBe(false)
    expect(p.pode('Meta', 'ver')).toBe(true)
  })

  it('chamadas simultâneas fazem uma requisição só', async () => {
    const fetch = vi.fn().mockResolvedValue(resposta(200, vendedor))
    vi.stubGlobal('fetch', fetch)
    const p = usePermissoes()
    await Promise.all([p.carregar(), p.carregar(), p.carregar()])
    await p.carregar() // já carregado: não busca de novo
    expect(fetch).toHaveBeenCalledTimes(1)
    await p.carregar(true)
    expect(fetch).toHaveBeenCalledTimes(2)
  })

  it('401 renova o token uma vez e repete', async () => {
    localStorage.setItem('refreshToken', 'rt')
    const fetch = vi.fn()
      .mockResolvedValueOnce(resposta(401, {}))
      .mockResolvedValueOnce(resposta(200, { token: 'novo', refreshToken: 'rt2' }))
      .mockResolvedValueOnce(resposta(200, vendedor))
    vi.stubGlobal('fetch', fetch)
    const p = usePermissoes()
    await p.carregar()

    expect(localStorage.getItem('token')).toBe('novo')
    expect(localStorage.getItem('refreshToken')).toBe('rt2')
    expect(fetch.mock.calls[2]?.[1]).toEqual({ headers: { Authorization: 'Bearer novo' } })
    expect(p.carregado.value).toBe(true)
  })

  it('falha ao carregar não lança e marca falhou', async () => {
    vi.stubGlobal('fetch', vi.fn().mockRejectedValue(new Error('rede')))
    const p = usePermissoes()
    await expect(p.carregar()).resolves.toBeUndefined()
    expect(p.falhou.value).toBe(true)
    expect(p.pode('Negocio', 'excluir')).toBe(true)
  })
})
