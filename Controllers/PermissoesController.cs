using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Autorizacao;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using AST.Comercial.Infrastructure.Fusos;
using AST.Comercial.Infrastructure.Middleware;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Controllers;

public record PermissaoItemDto(
    long PerfilId, string Entidade, bool PodeVer, bool PodeCriar, bool PodeEditar, bool PodeExcluir,
    string Escopo, string? EscopoEditar = null, string? EscopoExcluir = null, bool? PodeGanharPerder = null, bool? PodeReabrir = null, bool? PodeRemanejar = null, bool? PodeMesclar = null);

public record SalvarPermissoesRequest(List<PermissaoItemDto>? Permissoes);

/// <summary>Permissões gerais do perfil (valem em qualquer entidade). Todas ligadas por padrão.</summary>
public record PermissoesGeraisDto(bool Exportar, bool Importar, bool VerAtividadesDeTodos, bool ConfigurarEtiquetas, bool ConfigurarGrades,
    bool? ClientesDeNegociosDaEquipe = null);

public record PerfilAcessoDto(long Id, string Nome, string? Descricao, bool Administrador, bool Padrao, string Base, int Ordem, int Usuarios,
    PermissoesGeraisDto Gerais, string[] ModulosDesativados);

public record SalvarPerfilRequest(string? Nome, string? Descricao, long? CopiarDeId);

/// <summary>Módulos desligados (chaves de <c>ModulosSistema</c>); o que não estiver na lista fica ligado.</summary>
public record SalvarModulosRequest(string[]? Desativados);

/// <summary>
/// Perfis de acesso e matriz de permissões (perfil × entidade). Catálogo e "minhas" servem a qualquer usuário
/// autenticado (o front precisa para montar menus); perfis, matriz e alterações são só do Administrador.
/// </summary>
[ApiController]
[Route("api/permissoes")]
public class PermissoesController(AppDbContext db, IPermissaoServico servico, IModulosEmpresaServico modulosEmpresa) : ControllerBase
{
    private const int MaximoPerfis = 50;

    private ObjectResult Erro(int status, string mensagem) => StatusCode(status, new { erro = mensagem, status });

    private bool EhAdministrador => db.PerfilAtual == PerfilUsuario.Administrador;

    [HttpGet("catalogo")]
    public ActionResult Catalogo() => Ok(CatalogoEntidades.Todas.Select(e => new
    {
        chave = e.Chave,
        rotulo = e.Rotulo,
        grupo = e.Grupo,
        suportaEscopo = TenantMiddleware.EntidadesComEscopo.Contains(e.Chave),
        acoesNegocio = e.Chave == CatalogoEntidades.Negocio,
        acaoMesclar = CatalogoEntidades.PodeMesclar(e.Chave),
    }));

    // ------------------------------------------------------------------ perfis

    [HttpGet("perfis")]
    public async Task<ActionResult> Perfis(CancellationToken ct)
    {
        if (!EhAdministrador) return Erro(403, "Somente o Administrador gerencia perfis.");
        return Ok(await ListarPerfisAsync(ct));
    }

    [HttpPost("perfis")]
    public async Task<ActionResult> CriarPerfil([FromBody] SalvarPerfilRequest corpo, CancellationToken ct)
    {
        if (!EhAdministrador) return Erro(403, "Somente o Administrador gerencia perfis.");
        var (nome, descricao, erro) = Validar(corpo);
        if (erro is not null) return Erro(422, erro);
        if (await db.PerfisAcesso.CountAsync(ct) >= MaximoPerfis) return Erro(422, $"Limite de {MaximoPerfis} perfis atingido.");
        if (await NomeEmUsoAsync(nome, null, ct)) return Erro(422, "Já existe um perfil com esse nome.");

        PerfilAcesso? modelo = null;
        if (corpo.CopiarDeId is { } copiarDe)
        {
            modelo = await db.PerfisAcesso.AsNoTracking().FirstOrDefaultAsync(p => p.Id == copiarDe, ct);
            if (modelo is null) return Erro(422, "Perfil a copiar não encontrado.");
        }

        var perfil = new PerfilAcesso
        {
            EmpresaId = db.EmpresaIdAtual,
            Nome = nome,
            Descricao = descricao,
            Ordem = (await db.PerfisAcesso.MaxAsync(p => (int?)p.Ordem, ct) ?? 0) + 1,
            // A cópia leva também as permissões gerais (o Administrador tem todas).
            PodeExportar = modelo?.PodeExportar ?? true,
            PodeImportar = modelo?.PodeImportar ?? true,
            VerAtividadesDeTodos = modelo?.VerAtividadesDeTodos ?? true,
            PodeConfigurarEtiquetas = modelo?.PodeConfigurarEtiquetas ?? true,
            PodeConfigurarGrades = modelo?.PodeConfigurarGrades ?? true,
            ClientesDeNegociosDaEquipe = modelo?.ClientesDeNegociosDaEquipe ?? false,
            ModulosDesativados = modelo?.ModulosDesativados ?? string.Empty,
            // Cópia do Administrador vira um perfil comum com a matriz completa (editável).
            Base = modelo is null ? PerfilUsuario.Vendedor
                : modelo.Administrador || modelo.Base == PerfilUsuario.Administrador ? PerfilUsuario.Gerente : modelo.Base,
        };
        db.PerfisAcesso.Add(perfil);
        await db.SaveChangesAsync(ct);

        var linhasModelo = modelo is null || modelo.Administrador
            ? []
            : await db.PermissoesPerfil.AsNoTracking().Where(p => p.PerfilAcessoId == modelo.Id).ToListAsync(ct);
        foreach (var e in CatalogoEntidades.Todas)
        {
            var origem = linhasModelo.FirstOrDefault(l => l.Entidade == e.Chave);
            var linha = SeedPermissoes.Nova(db.EmpresaIdAtual, perfil, e);
            if (modelo?.Administrador == true)
            {
                (linha.PodeVer, linha.PodeCriar, linha.PodeEditar, linha.PodeExcluir) = (true, true, true, true);
                (linha.Escopo, linha.EscopoEditar, linha.EscopoExcluir) = (EscopoVisibilidade.Todos, EscopoVisibilidade.Todos, EscopoVisibilidade.Todos);
                (linha.PodeGanharPerder, linha.PodeReabrir, linha.PodeRemanejar, linha.PodeMesclar) = (true, true, true, true);
            }
            else if (origem is not null)
            {
                (linha.PodeVer, linha.PodeCriar, linha.PodeEditar, linha.PodeExcluir) = (origem.PodeVer, origem.PodeCriar, origem.PodeEditar, origem.PodeExcluir);
                (linha.Escopo, linha.EscopoEditar, linha.EscopoExcluir) = (origem.Escopo, origem.EscopoEditar, origem.EscopoExcluir);
                (linha.PodeGanharPerder, linha.PodeReabrir, linha.PodeRemanejar, linha.PodeMesclar) = (origem.PodeGanharPerder, origem.PodeReabrir, origem.PodeRemanejar, origem.PodeMesclar);
            }
            db.PermissoesPerfil.Add(linha);
        }
        await db.SaveChangesAsync(ct);
        servico.InvalidarEmpresa(db.EmpresaIdAtual);

        return Ok((await ListarPerfisAsync(ct)).First(p => p.Id == perfil.Id));
    }

    [HttpPut("perfis/{id:long}")]
    public async Task<ActionResult> AtualizarPerfil(long id, [FromBody] SalvarPerfilRequest corpo, CancellationToken ct)
    {
        if (!EhAdministrador) return Erro(403, "Somente o Administrador gerencia perfis.");
        var perfil = await db.PerfisAcesso.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (perfil is null) return Erro(404, "Perfil não encontrado.");
        var (nome, descricao, erro) = Validar(corpo);
        if (erro is not null) return Erro(422, erro);
        if (await NomeEmUsoAsync(nome, id, ct)) return Erro(422, "Já existe um perfil com esse nome.");

        perfil.Nome = nome;
        perfil.Descricao = descricao;
        await db.SaveChangesAsync(ct);
        servico.InvalidarEmpresa(db.EmpresaIdAtual);
        return Ok((await ListarPerfisAsync(ct)).First(p => p.Id == id));
    }

    /// <summary>Liga ou desliga as permissões gerais do perfil. O perfil Administrador sempre tem todas.</summary>
    [HttpPut("perfis/{id:long}/gerais")]
    public async Task<ActionResult> SalvarGerais(long id, [FromBody] PermissoesGeraisDto? corpo, CancellationToken ct)
    {
        if (!EhAdministrador) return Erro(403, "Somente o Administrador gerencia perfis.");
        if (corpo is null) return Erro(400, "Informe as permissões gerais.");
        var perfil = await db.PerfisAcesso.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (perfil is null) return Erro(404, "Perfil não encontrado.");
        if (perfil.Administrador) return Erro(422, "O perfil Administrador sempre tem todas as permissões e não pode ser restringido.");

        perfil.PodeExportar = corpo.Exportar;
        perfil.PodeImportar = corpo.Importar;
        perfil.VerAtividadesDeTodos = corpo.VerAtividadesDeTodos;
        perfil.PodeConfigurarEtiquetas = corpo.ConfigurarEtiquetas;
        perfil.PodeConfigurarGrades = corpo.ConfigurarGrades;
        if (corpo.ClientesDeNegociosDaEquipe is { } ampliar) perfil.ClientesDeNegociosDaEquipe = ampliar;
        await db.SaveChangesAsync(ct);
        servico.InvalidarEmpresa(db.EmpresaIdAtual);
        return Ok((await ListarPerfisAsync(ct)).First(p => p.Id == id));
    }

    /// <summary>Liga ou desliga módulos inteiros para o perfil. O perfil Administrador sempre tem todos.</summary>
    [HttpPut("perfis/{id:long}/modulos")]
    public async Task<ActionResult> SalvarModulosDoPerfil(long id, [FromBody] SalvarModulosRequest? corpo, CancellationToken ct)
    {
        if (!EhAdministrador) return Erro(403, "Somente o Administrador gerencia perfis.");
        if (corpo is null) return Erro(400, "Informe os módulos desativados.");
        var invalido = corpo.Desativados?.FirstOrDefault(c => !ModulosSistema.Existe(c?.Trim().ToLowerInvariant()));
        if (invalido is not null) return Erro(400, $"Módulo inválido: {invalido}.");
        var perfil = await db.PerfisAcesso.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (perfil is null) return Erro(404, "Perfil não encontrado.");
        if (perfil.Administrador) return Erro(422, "O perfil Administrador sempre tem todos os módulos e não pode ser restringido.");

        perfil.ModulosDesativados = ModulosSistema.Gravar(corpo.Desativados);
        await db.SaveChangesAsync(ct);
        servico.InvalidarEmpresa(db.EmpresaIdAtual);
        return Ok((await ListarPerfisAsync(ct)).First(p => p.Id == id));
    }

    // ------------------------------------------------------------------ módulos da empresa

    /// <summary>Módulos do sistema e se estão ligados para a empresa (Pedidos também respeita o ERP).</summary>
    [HttpGet("modulos")]
    public async Task<ActionResult> Modulos(CancellationToken ct)
    {
        if (!EhAdministrador) return Erro(403, "Somente o Administrador gerencia os módulos.");
        return Ok(await ListarModulosAsync(ct));
    }

    /// <summary>Liga ou desliga módulos para a empresa toda, inclusive o Administrador.</summary>
    [HttpPut("modulos")]
    public async Task<ActionResult> SalvarModulos([FromBody] SalvarModulosRequest? corpo, CancellationToken ct)
    {
        if (!EhAdministrador) return Erro(403, "Somente o Administrador gerencia os módulos.");
        if (corpo is null) return Erro(400, "Informe os módulos desativados.");
        var invalido = corpo.Desativados?.FirstOrDefault(c => !ModulosSistema.Existe(c?.Trim().ToLowerInvariant()));
        if (invalido is not null) return Erro(400, $"Módulo inválido: {invalido}.");

        var empresa = await db.Empresas.FirstOrDefaultAsync(e => e.Id == db.EmpresaIdAtual, ct);
        if (empresa is null) return Erro(404, "Empresa não encontrada.");
        empresa.ModulosDesativados = ModulosSistema.Gravar(corpo.Desativados);
        await db.SaveChangesAsync(ct);
        modulosEmpresa.Invalidar(empresa.Id);
        servico.InvalidarEmpresa(empresa.Id);
        return Ok(await ListarModulosAsync(ct));
    }

    private async Task<object> ListarModulosAsync(CancellationToken ct)
    {
        var estado = await modulosEmpresa.ObterAsync(db.EmpresaIdAtual, ct);
        return new
        {
            modulos = ModulosSistema.Todos.Select(m => new
            {
                chave = m.Chave,
                rotulo = m.Rotulo,
                ativo = estado.Ativo(m.Chave),
                // Pedidos desligado pelo ERP não é escolha da tela: a integração manda.
                bloqueadoPeloErp = m.Chave == ModulosSistema.Pedidos && estado.VendasIntegradasErp,
            }),
            nomeErp = estado.NomeErp,
        };
    }

    /// <summary>Módulo ligado para este usuário: ligado na empresa e no perfil.</summary>
    private bool ModuloLigado(ModulosEmpresa empresa, string modulo)
        => empresa.Ativo(modulo) && !db.ModulosDesativadosAtual.Contains(modulo);

    /// <summary>Exclui o perfil transferindo os usuários dele para outro perfil.</summary>
    [HttpDelete("perfis/{id:long}")]
    public async Task<ActionResult> ExcluirPerfil(long id, [FromQuery] long? transferirPara, CancellationToken ct)
    {
        if (!EhAdministrador) return Erro(403, "Somente o Administrador gerencia perfis.");
        var perfil = await db.PerfisAcesso.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (perfil is null) return Erro(404, "Perfil não encontrado.");
        if (perfil.Administrador) return Erro(422, "O perfil Administrador não pode ser excluído.");

        var usuarios = await db.Usuarios.IgnoreQueryFilters()
            .Where(u => u.EmpresaId == db.EmpresaIdAtual && u.PerfilAcessoId == id)
            .ToListAsync(ct);
        if (usuarios.Count > 0)
        {
            if (transferirPara is null || transferirPara == id)
                return Erro(422, $"O perfil tem {usuarios.Count} usuário(s). Escolha para qual perfil transferi-los.");
            var destino = await db.PerfisAcesso.FirstOrDefaultAsync(p => p.Id == transferirPara, ct);
            if (destino is null) return Erro(422, "Perfil de destino não encontrado.");
            var tipo = destino.Administrador ? PerfilUsuario.Administrador
                : destino.Base == PerfilUsuario.Administrador ? PerfilUsuario.Gerente : destino.Base;
            foreach (var u in usuarios) { u.PerfilAcessoId = destino.Id; u.Perfil = tipo; }
        }

        perfil.Ativo = false;
        foreach (var l in await db.PermissoesPerfil.Where(p => p.PerfilAcessoId == id).ToListAsync(ct)) l.Ativo = false;
        await db.SaveChangesAsync(ct);
        servico.InvalidarEmpresa(db.EmpresaIdAtual);
        return NoContent();
    }

    // ------------------------------------------------------------------ matriz

    [HttpGet]
    public async Task<ActionResult> Matriz([FromQuery] long? perfilId, CancellationToken ct)
    {
        if (!EhAdministrador) return Erro(403, "Somente o Administrador pode ver a matriz de permissões.");

        var perfis = await db.PerfisAcesso.AsNoTracking()
            .Where(p => perfilId == null || p.Id == perfilId)
            .ToListAsync(ct);
        var ids = perfis.Select(p => p.Id).ToList();
        var linhas = await db.PermissoesPerfil.AsNoTracking()
            .Where(p => p.PerfilAcessoId != null && ids.Contains(p.PerfilAcessoId.Value))
            .ToListAsync(ct);
        var porChave = linhas.GroupBy(p => (p.PerfilAcessoId!.Value, p.Entidade)).ToDictionary(g => g.Key, g => g.First());

        // Completa com "sem acesso" o que ainda não existe no banco, para a tela sempre receber a grade inteira.
        var itens = new List<PermissaoItemDto>();
        foreach (var perfil in perfis)
            foreach (var entidade in CatalogoEntidades.Todas)
            {
                if (perfil.Administrador)
                    itens.Add(new(perfil.Id, entidade.Chave, true, true, true, true, "Todos", "Todos", "Todos", true, true, true, true));
                else if (porChave.TryGetValue((perfil.Id, entidade.Chave), out var p))
                    itens.Add(new(perfil.Id, entidade.Chave, p.PodeVer, p.PodeCriar, p.PodeEditar, p.PodeExcluir,
                        p.Escopo.ToString(), p.EscopoEditar.ToString(), p.EscopoExcluir.ToString(), p.PodeGanharPerder, p.PodeReabrir, p.PodeRemanejar, p.PodeMesclar));
                else
                    itens.Add(new(perfil.Id, entidade.Chave, false, false, false, false, "Todos", "Todos", "Todos", false, false, false, false));
            }

        return Ok(new { permissoes = itens });
    }

    [HttpPut]
    public async Task<ActionResult> Salvar([FromBody] SalvarPermissoesRequest? corpo, CancellationToken ct)
    {
        if (!EhAdministrador) return Erro(403, "Somente o Administrador pode alterar permissões.");
        if (corpo?.Permissoes is null || corpo.Permissoes.Count == 0)
            return Erro(400, "Informe a lista de permissões.");

        var perfis = await db.PerfisAcesso.AsNoTracking().ToDictionaryAsync(p => p.Id, ct);
        var recebidos = new Dictionary<(long, string), (PermissaoItemDto Item, EscopoVisibilidade Ver, EscopoVisibilidade Editar, EscopoVisibilidade Excluir)>();
        foreach (var item in corpo.Permissoes)
        {
            if (!perfis.TryGetValue(item.PerfilId, out var perfil)) return Erro(400, $"Perfil inválido: {item.PerfilId}.");
            if (!CatalogoEntidades.Existe(item.Entidade)) return Erro(400, $"Entidade inválida: {item.Entidade}.");
            if (!TryEscopo(item.Escopo, out var ver) || !TryEscopo(item.EscopoEditar ?? item.Escopo, out var editar)
                || !TryEscopo(item.EscopoExcluir ?? item.Escopo, out var excluir))
                return Erro(400, $"Escopo inválido em {item.Entidade}.");
            if (perfil.Administrador) return Erro(422, "O perfil Administrador sempre tem todas as permissões e não pode ser restringido.");

            // Editar/excluir não podem ir além do que o perfil enxerga.
            if (Amplitude(editar) > Amplitude(ver) || Amplitude(excluir) > Amplitude(ver))
                return Erro(422, $"Em {item.Entidade}, o escopo de editar ou excluir não pode ser maior que o de ver.");

            recebidos[(item.PerfilId, item.Entidade)] = (item, ver, editar, excluir); // última ocorrência vence
        }

        var existentes = await db.PermissoesPerfil.IgnoreQueryFilters()
            .Where(p => p.EmpresaId == db.EmpresaIdAtual && p.PerfilAcessoId != null)
            .ToListAsync(ct);
        var porChave = existentes.GroupBy(p => (p.PerfilAcessoId!.Value, p.Entidade)).ToDictionary(g => g.Key, g => g.First());

        foreach (var ((perfilId, entidade), (item, ver, editar, excluir)) in recebidos)
        {
            // Criar/Editar/Excluir sem Ver não faz sentido: Ver passa a ser implícito.
            var podeVer = item.PodeVer || item.PodeCriar || item.PodeEditar || item.PodeExcluir;

            if (!porChave.TryGetValue((perfilId, entidade), out var linha))
            {
                linha = new PermissaoPerfil { EmpresaId = db.EmpresaIdAtual, PerfilAcessoId = perfilId, Perfil = perfis[perfilId].Base, Entidade = entidade };
                db.PermissoesPerfil.Add(linha);
            }

            linha.Ativo = true;
            linha.PodeVer = podeVer;
            linha.PodeCriar = item.PodeCriar;
            linha.PodeEditar = item.PodeEditar;
            linha.PodeExcluir = item.PodeExcluir;
            linha.Escopo = ver;
            linha.EscopoEditar = editar;
            linha.EscopoExcluir = excluir;
            linha.PodeGanharPerder = item.PodeGanharPerder ?? linha.PodeGanharPerder;
            linha.PodeReabrir = item.PodeReabrir ?? linha.PodeReabrir;
            linha.PodeRemanejar = item.PodeRemanejar ?? linha.PodeRemanejar;
            linha.PodeMesclar = item.PodeMesclar ?? linha.PodeMesclar;
        }

        await db.SaveChangesAsync(ct);
        servico.InvalidarEmpresa(db.EmpresaIdAtual);

        var perfilUnico = recebidos.Keys.Select(k => k.Item1).Distinct().ToList();
        return await Matriz(perfilUnico.Count == 1 ? perfilUnico[0] : null, ct);
    }

    [HttpGet("minhas")]
    public async Task<ActionResult> Minhas(CancellationToken ct)
    {
        if (db.PerfilAtual is not { } perfil) return Erro(401, "Usuário não identificado.");
        var admin = perfil == PerfilUsuario.Administrador;

        IReadOnlyDictionary<string, PermissaoEfetiva> matriz = admin || db.PerfilAcessoIdAtual is not { } perfilId
            ? new Dictionary<string, PermissaoEfetiva>()
            : await servico.ObterMatrizAsync(db.EmpresaIdAtual, perfilId, ct);

        var itens = CatalogoEntidades.Todas.Select(e =>
        {
            var p = admin ? PermissaoEfetiva.Total : matriz.GetValueOrDefault(e.Chave, PermissaoEfetiva.Nenhuma);
            // Sem "ver atividades de todos", o escopo de atividades nunca passa de Equipe (igual ao servidor).
            if (e.Chave == CatalogoEntidades.Atividade && !db.PermissoesGeraisAtual.VerAtividadesDeTodos)
                p = p with
                {
                    Escopo = PermissoesGerais.LimitarEscopoAtividade(p.Escopo),
                    EscopoEditar = PermissoesGerais.LimitarEscopoAtividade(p.EscopoEditar),
                    EscopoExcluir = PermissoesGerais.LimitarEscopoAtividade(p.EscopoExcluir),
                };
            // Criar/Editar/Excluir só valem com Ver (mesma regra do servidor).
            return new
            {
                entidade = e.Chave,
                podeVer = p.Ver,
                podeCriar = p.Ver && p.Criar,
                podeEditar = p.Ver && p.Editar,
                podeExcluir = p.Ver && p.Excluir,
                escopo = p.Escopo.ToString(),
                escopoEditar = p.EscopoEditar.ToString(),
                escopoExcluir = p.EscopoExcluir.ToString(),
                podeGanharPerder = p.Ver && p.GanharPerder,
                podeReabrir = p.Ver && p.Reabrir,
                podeRemanejar = p.Ver && p.Remanejar,
                podeMesclar = p.Ver && p.Editar && p.Mesclar,
            };
        });

        var nomePerfil = db.PerfilAcessoIdAtual is { } pid
            ? await db.PerfisAcesso.AsNoTracking().Where(x => x.Id == pid).Select(x => x.Nome).FirstOrDefaultAsync(ct)
            : null;
        var modulos = await modulosEmpresa.ObterAsync(db.EmpresaIdAtual, ct);
        var equipe = await AST.Comercial.Application.Ast.ContextoAst.CompanheirosDeEquipeAsync(db, ct);
        var empresaAtual = await db.Empresas.AsNoTracking().FirstOrDefaultAsync(e => e.Id == db.EmpresaIdAtual, ct);
        var fusoSalvo = empresaAtual?.FusoHorario;
        var modoSuporte = User.FindFirst("suporte_modo")?.Value;
        return Ok(new
        {
            usuarioId = db.UsuarioIdAtual,
            perfil = perfil.ToString(),
            perfilId = db.PerfilAcessoIdAtual,
            perfilNome = nomePerfil ?? perfil.ToString(),
            administrador = admin,
            permissoes = itens,
            // Fuso da conta (id IANA): datas e horários da tela seguem este fuso.
            fusoHorario = FusoHorarioEmpresa.ParaIana(string.IsNullOrWhiteSpace(fusoSalvo) ? FusoHorarioEmpresa.Padrao : fusoSalvo),
            // Idioma/região (formatos de número, moeda, data e telefone) e a marca da empresa (o app se veste com ela).
            idioma = empresaAtual?.Idioma ?? "pt-BR",
            pais = empresaAtual?.PaisPadrao ?? "BR",
            marca = empresaAtual is null ? null : AST.Comercial.Application.Servicos.AparenciaServico.Montar(empresaAtual),
            // Sessão do suporte da plataforma: o app mostra a faixa de aviso (modo e validade do token).
            suporte = modoSuporte is null ? null : new { modo = modoSuporte, expiraEm = long.TryParse(User.FindFirst("exp")?.Value, out var exp) ? DateTimeOffset.FromUnixTimeSeconds(exp).UtcDateTime : (DateTime?)null },
            // Permissões gerais do perfil: o front esconde exportar, importar, etiquetas e abas/colunas quando desligadas.
            gerais = new
            {
                exportar = db.PermissoesGeraisAtual.Exportar,
                importar = db.PermissoesGeraisAtual.Importar,
                verAtividadesDeTodos = db.PermissoesGeraisAtual.VerAtividadesDeTodos,
                configurarEtiquetas = db.PermissoesGeraisAtual.ConfigurarEtiquetas,
                configurarGrades = db.PermissoesGeraisAtual.ConfigurarGrades,
                clientesDeNegociosDaEquipe = db.PermissoesGeraisAtual.ClientesDeNegociosDaEquipe,
            },
            // Quem divide alguma equipe com o usuário (inclui ele): base do filtro "Minha equipe".
            equipe,
            // Módulos da empresa: com as vendas integradas ao ERP, Pedidos fica desativado para todos os perfis.
            modulos = new
            {
                pedidos = ModuloLigado(modulos, ModulosSistema.Pedidos),
                vendasIntegradasErp = modulos.VendasIntegradasErp,
                nomeErp = modulos.NomeErp,
                atividades = ModuloLigado(modulos, ModulosSistema.Atividades),
                propostas = ModuloLigado(modulos, ModulosSistema.Propostas),
                produtos = ModuloLigado(modulos, ModulosSistema.Produtos),
                metas = ModuloLigado(modulos, ModulosSistema.Metas),
                relatorios = ModuloLigado(modulos, ModulosSistema.Relatorios),
                aprovacoes = ModuloLigado(modulos, ModulosSistema.Aprovacoes),
                ast = ModuloLigado(modulos, ModulosSistema.Ast),
            }
        });
    }

    // ------------------------------------------------------------------ apoio

    private async Task<List<PerfilAcessoDto>> ListarPerfisAsync(CancellationToken ct)
    {
        var contagem = await db.Usuarios.Where(u => u.PerfilAcessoId != null && u.Tipo == TipoUsuario.Normal)
            .GroupBy(u => u.PerfilAcessoId!.Value).Select(g => new { g.Key, Qtd = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Qtd, ct);
        return (await db.PerfisAcesso.AsNoTracking().OrderBy(p => p.Ordem).ThenBy(p => p.Id).ToListAsync(ct))
            .Select(p => new PerfilAcessoDto(p.Id, p.Nome, p.Descricao, p.Administrador, p.Padrao, p.Base.ToString(), p.Ordem,
                contagem.GetValueOrDefault(p.Id),
                p.Administrador
                    ? new PermissoesGeraisDto(true, true, true, true, true, false)
                    : new PermissoesGeraisDto(p.PodeExportar, p.PodeImportar, p.VerAtividadesDeTodos, p.PodeConfigurarEtiquetas, p.PodeConfigurarGrades,
                        p.ClientesDeNegociosDaEquipe),
                p.Administrador ? [] : ModulosSistema.Ler(p.ModulosDesativados)))
            .ToList();
    }

    private static (string Nome, string? Descricao, string? Erro) Validar(SalvarPerfilRequest corpo)
    {
        var nome = (corpo.Nome ?? "").Trim();
        var descricao = string.IsNullOrWhiteSpace(corpo.Descricao) ? null : corpo.Descricao.Trim();
        if (nome.Length == 0) return (nome, descricao, "Informe o nome do perfil.");
        if (nome.Length > 80) return (nome, descricao, "O nome do perfil pode ter até 80 caracteres.");
        if (descricao is { Length: > 300 }) return (nome, descricao, "A descrição pode ter até 300 caracteres.");
        return (nome, descricao, null);
    }

    private Task<bool> NomeEmUsoAsync(string nome, long? excetoId, CancellationToken ct)
    {
        var baixo = nome.ToLower();
        return db.PerfisAcesso.AnyAsync(p => p.Id != excetoId && p.Nome.ToLower() == baixo, ct);
    }

    private static bool TryEscopo(string? valor, out EscopoVisibilidade escopo)
        => Enum.TryParse(valor, ignoreCase: true, out escopo) && Enum.IsDefined(escopo);

    /// <summary>Todos (maior) &gt; Equipe &gt; Próprios (menor).</summary>
    public static int Amplitude(EscopoVisibilidade e) => e switch
    {
        EscopoVisibilidade.Todos => 3,
        EscopoVisibilidade.Equipe => 2,
        _ => 1,
    };
}
