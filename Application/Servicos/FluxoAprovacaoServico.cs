using System.Globalization;
using System.Text.Json;
using AST.Comercial.Application.Dtos;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.AspNetCore.OData.Deltas;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Servicos;

/// <summary>
/// Fluxos de aprovação (cadastro) e motor de aprovação de propostas.
///
/// Regras:
/// - Fluxos ativos da empresa são avaliados por Ordem (depois Id); o primeiro que se enquadra vale.
/// - Filtros do mesmo Grupo = E; grupos diferentes = OU; sem filtros = sempre se enquadra.
/// - Tipo Alerta nunca gera solicitação; Bloqueio e ControleAlcada geram, e precisam de ao menos 1 nível com aprovador.
/// - Solicitação em andamento = Status Pendente/AprovadoNivel e Ativo. Ativo=false numa solicitação em andamento = Cancelada.
/// - Cada decisão por nível é gravada em RegistrosAlteracao (Acao = "AprovacaoDecisao") porque a solicitação guarda só a última.
/// </summary>
public partial class FluxoAprovacaoServico(
    AppDbContext db, IFilaAutomacaoPublicador publicador, Infrastructure.Email.IEnvioEmail email,
    Microsoft.Extensions.Configuration.IConfiguration configuracao, Microsoft.Extensions.Logging.ILogger<FluxoAprovacaoServico> logger) : IFluxoAprovacaoServico
{
    private const string AcaoDecisao = "AprovacaoDecisao";

    // =====================================================================
    // OData (compatível)
    // =====================================================================

    public IQueryable<FluxoAprovacao> ObterTodos() => db.FluxosAprovacao.AsNoTracking();

    public async Task<FluxoAprovacao?> ObterPorIdAsync(long id, CancellationToken ct = default)
        => await db.FluxosAprovacao.AsNoTracking().FirstOrDefaultAsync(f => f.Id == id, ct);

    public async Task<FluxoAprovacao> CriarAsync(Delta<FluxoAprovacao> delta, CancellationToken ct = default)
    {
        var entidade = new FluxoAprovacao { EmpresaId = db.EmpresaIdAtual };
        delta.Patch(entidade);
        entidade.EmpresaId = db.EmpresaIdAtual;
        db.FluxosAprovacao.Add(entidade);
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    public async Task<FluxoAprovacao?> AtualizarAsync(long id, Delta<FluxoAprovacao> delta, CancellationToken ct = default)
    {
        var entidade = await db.FluxosAprovacao.FirstOrDefaultAsync(f => f.Id == id, ct);
        if (entidade is null) return null;
        var empresa = entidade.EmpresaId;
        delta.Patch(entidade);
        entidade.EmpresaId = empresa;
        if (!entidade.Ativo) await CancelarEmAndamentoDoFluxoAsync(id, ct);
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    public async Task<bool> RemoverAsync(long id, CancellationToken ct = default)
    {
        var entidade = await db.FluxosAprovacao.FirstOrDefaultAsync(f => f.Id == id, ct);
        if (entidade is null) return false;
        entidade.Ativo = false;
        await CancelarEmAndamentoDoFluxoAsync(id, ct);
        await db.SaveChangesAsync(ct);
        return true;
    }

    public IQueryable<NivelAprovacao> ObterNiveis() => db.NiveisAprovacao.AsNoTracking();

    public IQueryable<SolicitacaoAprovacao> ObterSolicitacoes() => db.SolicitacoesAprovacao.AsNoTracking();

    public async Task AprovarSolicitacaoAsync(long solicitacaoId, string? comentario, CancellationToken ct = default)
        => await DecidirSolicitacaoAsync(solicitacaoId, true, comentario, ct);

    public async Task RejeitarSolicitacaoAsync(long solicitacaoId, string? comentario, CancellationToken ct = default)
        => await DecidirSolicitacaoAsync(solicitacaoId, false, comentario, ct);

    // =====================================================================
    // CRUD completo (api/fluxos-aprovacao)
    // =====================================================================

    private static readonly string[] OpsNumericos = ["Igual", "Diferente", "Maior", "Menor", "MaiorOuIgual", "MenorOuIgual", "Vazio", "NaoVazio"];
    private static readonly string[] OpsId = ["Igual", "Diferente", "Vazio", "NaoVazio"];

    /// <summary>Cadastros com regra de aprovação.</summary>
    // List (e não array): o Contains de array vira span no C# 14 e o EF não consegue traduzir.
    private static readonly List<EntidadeAlvo> EntidadesComAprovacao = [EntidadeAlvo.Proposta, EntidadeAlvo.Negocio];

    private static readonly CampoFiltroAprovacaoDto[] CamposNegocio =
    [
        new("Valor", "Valor do negócio", "numero", OpsNumericos, "Valor do negócio (na moeda dele; combine com o filtro de moeda)."),
        new("ResponsavelId", "Responsável", "usuario", OpsId, "Id do usuário responsável; vários separados por vírgula."),
        new("ClienteId", "Cliente", "cliente", OpsId, "Id do cliente; vários separados por vírgula."),
        new("FunilId", "Funil", "funil", OpsId, "Id do funil; vários separados por vírgula."),
        new("ProdutoId", "Produto (em qualquer item)", "produto", OpsId, "Id do produto; vários separados por vírgula. Igual = algum item é de um deles."),
        new("MoedaId", "Moeda", "moeda", OpsId, "Id da moeda; vários separados por vírgula."),
    ];

    private static CampoFiltroAprovacaoDto[] CamposDe(EntidadeAlvo alvo) => alvo == EntidadeAlvo.Negocio ? CamposNegocio : Campos;

    /// <summary>"Proposta"/"Negocio" (sem acento ou com) → cadastro; nulo/vazio = Proposta (compatível).</summary>
    private static EntidadeAlvo EntidadeDe(string? entidade)
    {
        var e = (entidade ?? "").Trim();
        if (e.Length == 0) return EntidadeAlvo.Proposta;
        if (e.Equals("Negócio", StringComparison.OrdinalIgnoreCase)) return EntidadeAlvo.Negocio;
        if (Enum.TryParse<EntidadeAlvo>(e, true, out var alvo) && EntidadesComAprovacao.Contains(alvo)) return alvo;
        throw new RegraNegocioException("Regras de aprovação valem para propostas e negócios (entidade Proposta ou Negocio).");
    }

    private static readonly CampoFiltroAprovacaoDto[] Campos =
    [
        new("DescontoPercentual", "Desconto total (%)", "numero", OpsNumericos,
            "Soma dos descontos dos itens e do desconto da proposta, em % do valor bruto dos itens."),
        new("DescontoMaximoItem", "Maior desconto de um item (%)", "numero", OpsNumericos, "Maior desconto % entre os itens da proposta."),
        new("Valor", "Valor total", "numero", OpsNumericos, "Valor da proposta (na moeda dela; combine com o filtro de moeda)."),
        new("CustoFrete", "Frete", "numero", OpsNumericos, "Custo de frete da proposta."),
        new("NumeroParcelas", "Número de parcelas", "numero", OpsNumericos, "Quantidade de parcelas."),
        new("ResponsavelId", "Responsável", "usuario", OpsId, "Id do usuário responsável; vários separados por vírgula."),
        new("ClienteId", "Cliente", "cliente", OpsId, "Id do cliente; vários separados por vírgula."),
        new("ProdutoId", "Produto (em qualquer item)", "produto", OpsId, "Id do produto; vários separados por vírgula. Igual = algum item é de um deles."),
        new("MoedaId", "Moeda", "moeda", OpsId, "Id da moeda; vários separados por vírgula."),
    ];

    public IReadOnlyList<CampoFiltroAprovacaoDto> CamposFiltro() => Campos;

    public IReadOnlyList<CampoFiltroAprovacaoDto> CamposFiltro(string? entidade) => CamposDe(EntidadeDe(entidade));

    public async Task<List<FluxoAprovacaoDto>> ListarFluxosAsync(CancellationToken ct = default)
    {
        var t = db.EmpresaIdAtual;
        var ids = await db.FluxosAprovacao.IgnoreQueryFilters().AsNoTracking()
            .Where(f => f.EmpresaId == t && EntidadesComAprovacao.Contains(f.EntidadeAlvo))
            .OrderBy(f => f.Ordem).ThenBy(f => f.Id).Select(f => f.Id).ToListAsync(ct);
        var fluxos = await CarregarFluxosAsync(ids, ct);
        var nomes = await NomesUsuariosAsync(fluxos.Values.SelectMany(f => f.Niveis).SelectMany(n => n.Aprovadores)
            .Where(a => a.UsuarioId != null).Select(a => a.UsuarioId!.Value), ct);
        return ids.Where(fluxos.ContainsKey).Select(i => ParaDto(fluxos[i], nomes)).ToList();
    }

    public async Task<FluxoAprovacaoDto?> ObterFluxoAsync(long id, CancellationToken ct = default)
    {
        var fluxos = await CarregarFluxosAsync([id], ct);
        if (!fluxos.TryGetValue(id, out var f)) return null;
        var nomes = await NomesUsuariosAsync(f.Niveis.SelectMany(n => n.Aprovadores).Where(a => a.UsuarioId != null).Select(a => a.UsuarioId!.Value), ct);
        return ParaDto(f, nomes);
    }

    public async Task<FluxoAprovacaoDto> CriarFluxoAsync(FluxoAprovacaoDto entrada, CancellationToken ct = default)
    {
        var alvo = EntidadeDe(entrada.Entidade);
        var tipo = await ValidarFluxoAsync(entrada, alvo, ct);
        var fluxo = new FluxoAprovacao
        {
            EmpresaId = db.EmpresaIdAtual,
            EntidadeAlvo = alvo,
            Ativo = entrada.Ativo ?? true
        };
        AplicarEntrada(fluxo, entrada, tipo, alvo);
        db.FluxosAprovacao.Add(fluxo);
        await db.SaveChangesAsync(ct);
        return (await ObterFluxoAsync(fluxo.Id, ct))!;
    }

    public async Task<FluxoAprovacaoDto?> AtualizarFluxoAsync(long id, FluxoAprovacaoDto entrada, CancellationToken ct = default)
    {
        var t = db.EmpresaIdAtual;
        var fluxo = await db.FluxosAprovacao.IgnoreQueryFilters()
            .Include(f => f.Filtros).Include(f => f.Niveis).ThenInclude(n => n.Aprovadores)
            .FirstOrDefaultAsync(f => f.Id == id && f.EmpresaId == t && EntidadesComAprovacao.Contains(f.EntidadeAlvo), ct);
        if (fluxo is null) return null;

        // O cadastro da regra não muda (as solicitações já feitas apontam para registros dele).
        if (!string.IsNullOrWhiteSpace(entrada.Entidade) && EntidadeDe(entrada.Entidade) != fluxo.EntidadeAlvo)
            throw new RegraNegocioException("O cadastro de uma regra de aprovação não pode ser trocado. Crie uma regra nova.");
        var tipo = await ValidarFluxoAsync(entrada, fluxo.EntidadeAlvo, ct);

        db.RemoveRange(fluxo.Niveis.SelectMany(n => n.Aprovadores));
        db.RemoveRange(fluxo.Niveis);
        db.RemoveRange(fluxo.Filtros);
        fluxo.Niveis = [];
        fluxo.Filtros = [];

        AplicarEntrada(fluxo, entrada, tipo, fluxo.EntidadeAlvo);
        if (entrada.Ativo is { } ativo) fluxo.Ativo = ativo;
        if (!fluxo.Ativo) await CancelarEmAndamentoDoFluxoAsync(id, ct);
        await db.SaveChangesAsync(ct);
        return await ObterFluxoAsync(id, ct);
    }

    public async Task<bool> ExcluirFluxoAsync(long id, CancellationToken ct = default)
    {
        var t = db.EmpresaIdAtual;
        var fluxo = await db.FluxosAprovacao.IgnoreQueryFilters()
            .Include(f => f.Filtros).Include(f => f.Niveis).ThenInclude(n => n.Aprovadores)
            .FirstOrDefaultAsync(f => f.Id == id && f.EmpresaId == t && EntidadesComAprovacao.Contains(f.EntidadeAlvo), ct);
        if (fluxo is null) return false;

        var usado = await db.SolicitacoesAprovacao.IgnoreQueryFilters().AnyAsync(s => s.FluxoAprovacaoId == id, ct);
        if (usado)
            throw new RegraNegocioException("Este fluxo já tem solicitações no histórico e não pode ser excluído. Desative-o para que deixe de ser aplicado.");

        db.RemoveRange(fluxo.Niveis.SelectMany(n => n.Aprovadores));
        db.RemoveRange(fluxo.Niveis);
        db.RemoveRange(fluxo.Filtros);
        db.FluxosAprovacao.Remove(fluxo);
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<FluxoAprovacaoDto?> DuplicarFluxoAsync(long id, CancellationToken ct = default)
    {
        var fluxos = await CarregarFluxosAsync([id], ct);
        if (!fluxos.TryGetValue(id, out var origem) || !EntidadesComAprovacao.Contains(origem.EntidadeAlvo)) return null;
        var nomes = await NomesUsuariosAsync(origem.Niveis.SelectMany(n => n.Aprovadores).Where(a => a.UsuarioId != null).Select(a => a.UsuarioId!.Value), ct);

        // Copia o cadastro como está (sem revalidar: um aprovador que saiu da empresa não impede a cópia) e a deixa inativa.
        var dto = ParaDto(origem, nomes);
        var nome = $"Cópia de {origem.Nome}";
        dto.Nome = nome.Length > 300 ? nome[..300] : nome;
        var copia = new FluxoAprovacao { EmpresaId = db.EmpresaIdAtual, EntidadeAlvo = origem.EntidadeAlvo, Ativo = false };
        AplicarEntrada(copia, dto, origem.Tipo, origem.EntidadeAlvo);
        db.FluxosAprovacao.Add(copia);
        await db.SaveChangesAsync(ct);
        return await ObterFluxoAsync(copia.Id, ct);
    }

    private static void AplicarEntrada(FluxoAprovacao fluxo, FluxoAprovacaoDto e, TipoFluxoAprovacao tipo, EntidadeAlvo alvo)
    {
        var campos = CamposDe(alvo);
        fluxo.Nome = e.Nome.Trim();
        fluxo.Tipo = tipo;
        fluxo.Mensagem = string.IsNullOrWhiteSpace(e.Mensagem) ? null : e.Mensagem.Trim();
        fluxo.NotificarAprovadores = e.NotificarAprovadores;
        fluxo.NotificarSolicitante = e.NotificarSolicitante;
        fluxo.Ordem = e.Ordem;

        var ordem = 0;
        foreach (var f in e.Filtros)
        {
            fluxo.Filtros.Add(new FiltroFluxoAprovacao
            {
                EmpresaId = fluxo.EmpresaId,
                Grupo = f.Grupo,
                Ordem = ordem++,
                CampoReferencia = campos.First(c => c.Campo.Equals(f.CampoReferencia.Trim(), StringComparison.OrdinalIgnoreCase)).Campo,
                Operador = Enum.Parse<OperadorFiltro>(f.Operador.Trim(), true),
                Valor = string.IsNullOrWhiteSpace(f.Valor) ? null : f.Valor.Trim()
            });
        }

        var numero = 1;
        foreach (var n in e.Niveis)
        {
            var nivel = new NivelAprovacao
            {
                EmpresaId = fluxo.EmpresaId,
                Nivel = numero++,
                Descricao = string.IsNullOrWhiteSpace(n.Descricao) ? null : n.Descricao.Trim()
            };
            foreach (var a in n.Aprovadores)
                nivel.Aprovadores.Add(new AprovadorNivel
                {
                    EmpresaId = fluxo.EmpresaId,
                    UsuarioId = a.UsuarioId,
                    Perfil = a.UsuarioId is null && !string.IsNullOrWhiteSpace(a.Perfil) ? Enum.Parse<PerfilUsuario>(a.Perfil.Trim(), true) : null,
                    Notificar = a.Notificar
                });
            fluxo.Niveis.Add(nivel);
        }
    }

    private async Task<TipoFluxoAprovacao> ValidarFluxoAsync(FluxoAprovacaoDto e, EntidadeAlvo alvo, CancellationToken ct)
    {
        var campos = CamposDe(alvo);
        var erros = new List<string>();
        if (string.IsNullOrWhiteSpace(e.Nome)) erros.Add("Informe o nome do fluxo.");
        else if (e.Nome.Trim().Length > 300) erros.Add("O nome pode ter até 300 caracteres.");
        if (e.Mensagem is { Length: > 500 }) erros.Add("A mensagem pode ter até 500 caracteres.");
        if (e.Ordem is < 0 or > 100000) erros.Add("A ordem deve estar entre 0 e 100000.");

        if (!Enum.TryParse<TipoFluxoAprovacao>(e.Tipo?.Trim(), true, out var tipo) || !Enum.IsDefined(tipo))
        {
            erros.Add("Tipo inválido (use Alerta, Bloqueio ou ControleAlcada).");
            tipo = TipoFluxoAprovacao.ControleAlcada;
        }

        e.Filtros ??= [];
        e.Niveis ??= [];
        if (e.Filtros.Count > 30) erros.Add("Use no máximo 30 filtros.");
        for (var i = 0; i < Math.Min(e.Filtros.Count, 30); i++)
        {
            var f = e.Filtros[i];
            var p = $"Filtro {i + 1}";
            if (f.Grupo is < 0 or > 100) { erros.Add($"{p}: o grupo deve estar entre 0 e 100."); continue; }
            var campo = campos.FirstOrDefault(c => c.Campo.Equals(f.CampoReferencia?.Trim(), StringComparison.OrdinalIgnoreCase));
            if (campo is null) { erros.Add($"{p}: campo inválido para {(alvo == EntidadeAlvo.Negocio ? "negócio" : "proposta")}."); continue; }
            if (!Enum.TryParse<OperadorFiltro>(f.Operador?.Trim(), true, out var op) || !campo.Operadores.Contains(op.ToString()))
            { erros.Add($"{p}: operador inválido para '{campo.Rotulo}'."); continue; }
            if (op is OperadorFiltro.Vazio or OperadorFiltro.NaoVazio) continue;
            if (string.IsNullOrWhiteSpace(f.Valor)) { erros.Add($"{p}: informe o valor."); continue; }
            if (f.Valor.Length > 1000) { erros.Add($"{p}: valor muito longo."); continue; }
            if (campo.Tipo == "numero" ? !TentarDecimal(f.Valor, out _) : ParseIds(f.Valor) is null)
                erros.Add($"{p}: valor inválido para '{campo.Rotulo}'.");
        }

        if (e.Niveis.Count > 10) erros.Add("Use no máximo 10 níveis.");
        var usuarioIds = new HashSet<long>();
        for (var i = 0; i < Math.Min(e.Niveis.Count, 10); i++)
        {
            var n = e.Niveis[i];
            n.Aprovadores ??= [];
            var p = $"Nível {i + 1}";
            if (n.Descricao is { Length: > 200 }) erros.Add($"{p}: a descrição pode ter até 200 caracteres.");
            if (n.Aprovadores.Count == 0) erros.Add($"{p}: informe ao menos um aprovador.");
            if (n.Aprovadores.Count > 30) erros.Add($"{p}: use no máximo 30 aprovadores.");
            foreach (var a in n.Aprovadores.Take(30))
            {
                if (a.UsuarioId is { } uid) usuarioIds.Add(uid);
                else if (!Enum.TryParse<PerfilUsuario>(a.Perfil?.Trim(), true, out var pf) || !Enum.IsDefined(pf))
                    erros.Add($"{p}: cada aprovador deve ser um usuário ou um perfil válido.");
            }
        }
        if (tipo != TipoFluxoAprovacao.Alerta && e.Niveis.Count == 0)
            erros.Add("Fluxos de bloqueio ou controle de alçada precisam de ao menos um nível de aprovação.");

        if (usuarioIds.Count > 0)
        {
            var validos = await db.Usuarios.Where(u => usuarioIds.Contains(u.Id) && u.Tipo == TipoUsuario.Normal)
                .Select(u => u.Id).ToListAsync(ct);
            if (validos.Count != usuarioIds.Count) erros.Add("Há aprovador que não é um usuário ativo da empresa.");
        }

        if (erros.Count > 0) throw new RegraNegocioException(string.Join(" ", erros.Take(5)));
        return tipo;
    }

    private static FluxoAprovacaoDto ParaDto(FluxoAprovacao f, Dictionary<long, string> nomes) => new()
    {
        Id = f.Id,
        Nome = f.Nome,
        Tipo = f.Tipo.ToString(),
        Entidade = f.EntidadeAlvo.ToString(),
        Mensagem = f.Mensagem,
        NotificarAprovadores = f.NotificarAprovadores,
        NotificarSolicitante = f.NotificarSolicitante,
        Ordem = f.Ordem,
        Ativo = f.Ativo,
        Filtros = f.Filtros.OrderBy(x => x.Grupo).ThenBy(x => x.Ordem).Select(x => new FiltroFluxoAprovacaoDto
        {
            Grupo = x.Grupo,
            CampoReferencia = x.CampoReferencia,
            Operador = x.Operador.ToString(),
            Valor = x.Valor
        }).ToList(),
        Niveis = f.Niveis.OrderBy(n => n.Nivel).Select(n => new NivelFluxoAprovacaoDto
        {
            Nivel = n.Nivel,
            Descricao = n.Descricao,
            Aprovadores = n.Aprovadores.OrderBy(a => a.Id).Select(a => new AprovadorNivelDto
            {
                UsuarioId = a.UsuarioId,
                UsuarioNome = a.UsuarioId is { } u && nomes.TryGetValue(u, out var nome) ? nome : null,
                Perfil = a.Perfil?.ToString(),
                Notificar = a.Notificar
            }).ToList()
        }).ToList()
    };

    /// <summary>Carrega fluxos com filtros, níveis e aprovadores ativos, mesmo que o fluxo esteja inativo (tenant conferido na mão).</summary>
    private async Task<Dictionary<long, FluxoAprovacao>> CarregarFluxosAsync(IEnumerable<long> ids, CancellationToken ct, bool somenteAtivos = false)
    {
        var t = db.EmpresaIdAtual;
        var lista = ids.Distinct().ToList();
        if (lista.Count == 0) return [];

        var fluxos = await db.FluxosAprovacao.IgnoreQueryFilters().AsNoTracking()
            .Where(f => f.EmpresaId == t && lista.Contains(f.Id) && (!somenteAtivos || f.Ativo)).ToListAsync(ct);
        var filtros = await db.FiltrosFluxoAprovacao.IgnoreQueryFilters().AsNoTracking()
            .Where(x => x.EmpresaId == t && x.Ativo && lista.Contains(x.FluxoAprovacaoId)).ToListAsync(ct);
        var niveis = await db.NiveisAprovacao.IgnoreQueryFilters().AsNoTracking()
            .Where(n => n.EmpresaId == t && n.Ativo && lista.Contains(n.FluxoAprovacaoId)).ToListAsync(ct);
        var nivelIds = niveis.Select(n => n.Id).ToList();
        var aprovadores = nivelIds.Count == 0 ? [] : await db.AprovadoresNivel.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.EmpresaId == t && a.Ativo && nivelIds.Contains(a.NivelAprovacaoId)).ToListAsync(ct);

        foreach (var n in niveis) n.Aprovadores = aprovadores.Where(a => a.NivelAprovacaoId == n.Id).ToList();
        foreach (var f in fluxos)
        {
            f.Filtros = filtros.Where(x => x.FluxoAprovacaoId == f.Id).ToList();
            f.Niveis = niveis.Where(n => n.FluxoAprovacaoId == f.Id).OrderBy(n => n.Nivel).ToList();
        }
        return fluxos.ToDictionary(f => f.Id);
    }

    private async Task<Dictionary<long, string>> NomesUsuariosAsync(IEnumerable<long> ids, CancellationToken ct)
    {
        var t = db.EmpresaIdAtual;
        var lista = ids.Distinct().ToList();
        if (lista.Count == 0) return [];
        return await db.Usuarios.IgnoreQueryFilters().AsNoTracking()
            .Where(u => u.EmpresaId == t && lista.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.Nome, ct);
    }

    /// <summary>Cancela as solicitações em andamento do fluxo (desativado) e solta as propostas que aguardavam.</summary>
    private async Task CancelarEmAndamentoDoFluxoAsync(long fluxoId, CancellationToken ct)
    {
        var abertas = await db.SolicitacoesAprovacao
            .Where(s => s.FluxoAprovacaoId == fluxoId && (s.Status == StatusSolicitacaoAprovacao.Pendente || s.Status == StatusSolicitacaoAprovacao.AprovadoNivel))
            .ToListAsync(ct);
        if (abertas.Count == 0) return;
        var propostaIds = abertas.Where(s => s.EntidadeAlvo == EntidadeAlvo.Proposta).Select(s => s.RegistroId).ToList();
        var negocioIds = abertas.Where(s => s.EntidadeAlvo == EntidadeAlvo.Negocio).Select(s => s.RegistroId).ToList();
        var propostas = propostaIds.Count == 0 ? [] : await db.Propostas.Where(p => propostaIds.Contains(p.Id)).ToListAsync(ct);
        var negocios = negocioIds.Count == 0 ? [] : await db.Negocios.Where(n => negocioIds.Contains(n.Id)).ToListAsync(ct);
        foreach (var s in abertas)
        {
            Cancelar(s, "Cancelada: o fluxo foi desativado.");
            if (s.EntidadeAlvo == EntidadeAlvo.Negocio)
            {
                var n = negocios.FirstOrDefault(x => x.Id == s.RegistroId);
                if (n is { StatusAprovacao: StatusAprovacaoProposta.Pendente }) n.StatusAprovacao = null;
                continue;
            }
            var p = propostas.FirstOrDefault(x => x.Id == s.RegistroId);
            if (p is { StatusAprovacao: StatusAprovacaoProposta.Pendente }) p.StatusAprovacao = null;
        }
    }

    private static void Cancelar(SolicitacaoAprovacao s, string motivo)
    {
        s.Ativo = false;
        s.Observacao = Truncar(string.IsNullOrWhiteSpace(s.Observacao) ? motivo : $"{s.Observacao} | {motivo}", 1000);
    }

    // =====================================================================
    // Avaliação dos filtros
    // =====================================================================

    private sealed record DadosProposta(
        decimal? Valor, decimal DescontoPercentual, decimal DescontoMaximoItem, decimal? CustoFrete, int? NumeroParcelas,
        long? ResponsavelId, long? ClienteId, long? MoedaId, HashSet<long> Produtos);

    private static DadosProposta Metricas(Proposta p, IReadOnlyCollection<ItemProposta> itens)
    {
        decimal bruto = 0, liquidoItens = 0, maiorDesc = 0;
        foreach (var i in itens)
        {
            var b = (decimal)(i.Quantidade ?? 0) * (i.PrecoUnitario ?? 0m);
            var d = Math.Clamp((decimal)(i.Desconto ?? 0), 0m, 100m);
            bruto += b;
            liquidoItens += b * (1m - d / 100m);
            if (d > maiorDesc) maiorDesc = d;
        }
        var descProposta = p.Desconto ?? 0m;
        if (itens.Count == 0) bruto = Math.Max(0m, (p.Valor ?? 0m) - (p.CustoFrete ?? 0m) + descProposta);
        var descontoTotal = itens.Count == 0 ? descProposta : bruto - liquidoItens + descProposta;
        var pct = bruto > 0m ? Math.Round(descontoTotal / bruto * 100m, 2, MidpointRounding.AwayFromZero) : 0m;
        if (pct < 0m) pct = 0m;

        decimal? valor = p.Valor;
        if (valor is null && itens.Count > 0) valor = Math.Max(0m, liquidoItens - descProposta + (p.CustoFrete ?? 0m));
        return new DadosProposta(valor, pct, maiorDesc, p.CustoFrete, p.NumeroParcelas, p.ResponsavelId, p.ClienteId, p.MoedaId,
            itens.Where(i => i.ProdutoId != null).Select(i => i.ProdutoId!.Value).ToHashSet());
    }

    private static bool TentarDecimal(string? s, out decimal valor)
        => decimal.TryParse(s?.Trim().Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out valor);

    private static HashSet<long>? ParseIds(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var set = new HashSet<long>();
        foreach (var parte in s.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (!long.TryParse(parte, NumberStyles.None, CultureInfo.InvariantCulture, out var id)) return null;
            set.Add(id);
        }
        return set.Count == 0 ? null : set;
    }

    /// <summary>O que os filtros enxergam de um registro: números e ids pelo nome do campo, e os produtos dos itens.</summary>
    private sealed record DadosRegistro(Dictionary<string, decimal?> Numeros, Dictionary<string, long?> Ids, HashSet<long> Produtos);

    private static DadosRegistro ParaDados(DadosProposta d) => new(
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["DescontoPercentual"] = d.DescontoPercentual, ["DescontoMaximoItem"] = d.DescontoMaximoItem, ["Valor"] = d.Valor,
            ["CustoFrete"] = d.CustoFrete, ["NumeroParcelas"] = d.NumeroParcelas,
        },
        new(StringComparer.OrdinalIgnoreCase) { ["ResponsavelId"] = d.ResponsavelId, ["ClienteId"] = d.ClienteId, ["MoedaId"] = d.MoedaId },
        d.Produtos);

    private static DadosRegistro DadosDoNegocio(Negocio n, IEnumerable<long> produtos) => new(
        new(StringComparer.OrdinalIgnoreCase) { ["Valor"] = n.Valor },
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["ResponsavelId"] = n.ResponsavelId, ["ClienteId"] = n.ClienteId, ["FunilId"] = n.FunilId, ["MoedaId"] = n.MoedaId,
        },
        produtos.ToHashSet());

    private static bool AvaliarFiltro(FiltroFluxoAprovacao f, DadosRegistro d)
    {
        var op = f.Operador;
        if (f.CampoReferencia.Equals("ProdutoId", StringComparison.OrdinalIgnoreCase))
        {
            if (op == OperadorFiltro.Vazio) return d.Produtos.Count == 0;
            if (op == OperadorFiltro.NaoVazio) return d.Produtos.Count > 0;
            var alvo = ParseIds(f.Valor);
            if (alvo is null) return false;
            var algum = d.Produtos.Overlaps(alvo);
            return op switch { OperadorFiltro.Igual => algum, OperadorFiltro.Diferente => !algum, _ => false };
        }

        if (d.Ids.TryGetValue(f.CampoReferencia, out var id)) return AvaliarId(op, id, f.Valor);
        if (!d.Numeros.TryGetValue(f.CampoReferencia, out var atual)) return false; // campo de outro cadastro
        if (op == OperadorFiltro.Vazio) return atual is null;
        if (op == OperadorFiltro.NaoVazio) return atual is not null;
        if (!TentarDecimal(f.Valor, out var alvoNum)) return false;
        if (atual is null) return op == OperadorFiltro.Diferente;
        return op switch
        {
            OperadorFiltro.Igual => atual == alvoNum,
            OperadorFiltro.Diferente => atual != alvoNum,
            OperadorFiltro.Maior => atual > alvoNum,
            OperadorFiltro.Menor => atual < alvoNum,
            OperadorFiltro.MaiorOuIgual => atual >= alvoNum,
            OperadorFiltro.MenorOuIgual => atual <= alvoNum,
            _ => false
        };
    }

    private static bool AvaliarId(OperadorFiltro op, long? atual, string? valor)
    {
        if (op == OperadorFiltro.Vazio) return atual is null;
        if (op == OperadorFiltro.NaoVazio) return atual is not null;
        var alvo = ParseIds(valor);
        if (alvo is null) return false;
        var contem = atual is { } a && alvo.Contains(a);
        return op switch { OperadorFiltro.Igual => contem, OperadorFiltro.Diferente => !contem, _ => false };
    }

    private static bool Enquadra(FluxoAprovacao fluxo, DadosRegistro d)
    {
        var filtros = fluxo.Filtros.OrderBy(f => f.Grupo).ThenBy(f => f.Ordem).ToList();
        if (filtros.Count == 0) return true;
        return filtros.GroupBy(f => f.Grupo).Any(g => g.All(f => AvaliarFiltro(f, d)));
    }

    private static bool FluxoUtil(FluxoAprovacao f)
        => f.Tipo != TipoFluxoAprovacao.Alerta && f.Niveis.Any(n => n.Aprovadores.Count > 0);

    private async Task<(FluxoAprovacao? Fluxo, DadosProposta Dados)> EncontrarFluxoAsync(Proposta p, CancellationToken ct)
    {
        var itens = await db.ItensProposta.AsNoTracking().Where(i => i.PropostaId == p.Id).ToListAsync(ct);
        var dados = Metricas(p, itens);
        return (await PrimeiroFluxoAsync(EntidadeAlvo.Proposta, ParaDados(dados), ct), dados);
    }

    private async Task<FluxoAprovacao?> EncontrarFluxoAsync(Negocio n, CancellationToken ct)
    {
        var produtos = await db.ItensNegocio.AsNoTracking()
            .Where(i => i.NegocioId == n.Id && i.ProdutoId != null).Select(i => i.ProdutoId!.Value).ToListAsync(ct);
        return await PrimeiroFluxoAsync(EntidadeAlvo.Negocio, DadosDoNegocio(n, produtos), ct);
    }

    /// <summary>Primeira regra ativa do cadastro (por Ordem, depois Id) que gera solicitação e se enquadra.</summary>
    private async Task<FluxoAprovacao?> PrimeiroFluxoAsync(EntidadeAlvo alvo, DadosRegistro dados, CancellationToken ct)
    {
        var ids = await db.FluxosAprovacao.AsNoTracking()
            .Where(f => f.EntidadeAlvo == alvo && f.Tipo != TipoFluxoAprovacao.Alerta)
            .OrderBy(f => f.Ordem).ThenBy(f => f.Id).Select(f => f.Id).ToListAsync(ct);
        var fluxos = await CarregarFluxosAsync(ids, ct, somenteAtivos: true);
        foreach (var id in ids)
            if (fluxos.TryGetValue(id, out var f) && FluxoUtil(f) && Enquadra(f, dados))
                return f;
        return null;
    }

    // =====================================================================
    // Motor
    // =====================================================================

    private Task<SolicitacaoAprovacao?> EmAndamentoAsync(long propostaId, CancellationToken ct)
        => EmAndamentoAsync(EntidadeAlvo.Proposta, propostaId, ct);

    private Task<SolicitacaoAprovacao?> EmAndamentoAsync(EntidadeAlvo alvo, long registroId, CancellationToken ct)
        => db.SolicitacoesAprovacao
            .Where(s => s.EntidadeAlvo == alvo && s.RegistroId == registroId
                && (s.Status == StatusSolicitacaoAprovacao.Pendente || s.Status == StatusSolicitacaoAprovacao.AprovadoNivel))
            .OrderByDescending(s => s.Id).FirstOrDefaultAsync(ct);

    public async Task<bool> PropostaGovernadaPorFluxoAsync(long propostaId, CancellationToken ct = default)
    {
        if (await EmAndamentoAsync(propostaId, ct) is not null) return true;
        var p = await db.Propostas.AsNoTracking().FirstOrDefaultAsync(x => x.Id == propostaId, ct);
        if (p is null || p.IsTemplate) return false;
        return (await EncontrarFluxoAsync(p, ct)).Fluxo is not null;
    }

    public async Task AvaliarPropostaAsync(long propostaId, CancellationToken ct = default)
    {
        var p = await db.Propostas.FirstOrDefaultAsync(x => x.Id == propostaId, ct);
        if (p is null) return;
        await AvaliarInternoAsync(p, explicito: false, null, ct);
    }

    public async Task CancelarAprovacaoPorRevisaoAsync(long propostaId, string codigoNovaRevisao, CancellationToken ct = default)
    {
        var ativa = await EmAndamentoAsync(propostaId, ct);
        if (ativa is null) return;
        Cancelar(ativa, $"Cancelada: a proposta foi revisada ({codigoNovaRevisao}).");
        var p = await db.Propostas.FirstOrDefaultAsync(x => x.Id == propostaId, ct);
        if (p is { StatusAprovacao: StatusAprovacaoProposta.Pendente }) p.StatusAprovacao = null;
        await db.SaveChangesAsync(ct);
    }

    public async Task<SolicitacaoAprovacaoDto> SolicitarAprovacaoPropostaAsync(long propostaId, string? observacao, CancellationToken ct = default)
    {
        var p = await db.Propostas.FirstOrDefaultAsync(x => x.Id == propostaId, ct)
            ?? throw new KeyNotFoundException($"Proposta {propostaId} não encontrada.");
        var sol = await AvaliarInternoAsync(p, explicito: true, observacao, ct)
            ?? throw new RegraNegocioException("Nenhum fluxo de aprovação ativo se aplica a esta proposta.");
        return (await MontarAsync([sol], ct))[0];
    }

    private async Task<SolicitacaoAprovacao?> AvaliarInternoAsync(Proposta p, bool explicito, string? observacao, CancellationToken ct)
    {
        if (p.IsTemplate)
        {
            if (explicito) throw new RegraNegocioException("Modelos de proposta não passam por aprovação.");
            return null;
        }
        if (!p.UltimaRevisao)
        {
            // Revisão antiga não entra mais em aprovação: só a revisão atual vale.
            if (explicito) await Propostas.RevisoesProposta.ExigirUltimaAsync(db, p, ct);
            return null;
        }
        if (observacao is { Length: > 1000 }) throw new RegraNegocioException("A observação pode ter até 1000 caracteres.");

        var (fluxo, _) = await EncontrarFluxoAsync(p, ct);
        var ativa = await EmAndamentoAsync(p.Id, ct);
        var ultima = await db.SolicitacoesAprovacao
            .Where(s => s.EntidadeAlvo == EntidadeAlvo.Proposta && s.RegistroId == p.Id)
            .OrderByDescending(s => s.Id).FirstOrDefaultAsync(ct);

        if (ativa is not null)
        {
            var semDecisao = ativa.Status == StatusSolicitacaoAprovacao.Pendente && ativa.NivelAtual == 1;
            if (fluxo is not null && fluxo.Id == ativa.FluxoAprovacaoId)
            {
                if (explicito)
                    throw new RegraNegocioException($"Esta proposta já aguarda aprovação (nível {ativa.NivelAtual} de {fluxo.Niveis.Count}).");
                if (semDecisao) return ativa; // nada decidido ainda: a mesma solicitação segue valendo
            }
            if (fluxo is null && explicito)
                throw new RegraNegocioException("Nenhum fluxo de aprovação ativo se aplica a esta proposta.");
            Cancelar(ativa, fluxo is null
                ? "Cancelada: a proposta deixou de se enquadrar em fluxo de aprovação."
                : "Reiniciada: a proposta foi alterada durante a aprovação.");
            if (p.StatusAprovacao == StatusAprovacaoProposta.Pendente) p.StatusAprovacao = null;
        }
        else if (explicito && fluxo is not null && p.StatusAprovacao == StatusAprovacaoProposta.Aprovada
                 && ultima is { Status: StatusSolicitacaoAprovacao.Aprovado })
            throw new RegraNegocioException("A proposta já está aprovada. Altere valores, descontos ou itens para reabrir a avaliação.");

        if (fluxo is null)
        {
            if (explicito) throw new RegraNegocioException("Nenhum fluxo de aprovação ativo se aplica a esta proposta.");
            // Rejeitada por fluxo e que não exige mais aprovação: libera (sem confundir com recusa do cliente).
            if (p.StatusAprovacao == StatusAprovacaoProposta.Rejeitada && p.StatusResposta != StatusRespostaProposta.Recusada
                && ultima is { Status: StatusSolicitacaoAprovacao.Rejeitado })
                p.StatusAprovacao = null;
            await db.SaveChangesAsync(ct);
            return null;
        }

        var nova = new SolicitacaoAprovacao
        {
            EmpresaId = p.EmpresaId,
            FluxoAprovacaoId = fluxo.Id,
            RegistroId = p.Id,
            EntidadeAlvo = EntidadeAlvo.Proposta,
            NivelAtual = 1,
            Status = StatusSolicitacaoAprovacao.Pendente,
            SolicitadoPorId = db.UsuarioIdAtual,
            Observacao = Truncar(string.IsNullOrWhiteSpace(observacao) ? null : observacao.Trim(), 1000)
        };
        db.SolicitacoesAprovacao.Add(nova);
        p.StatusAprovacao = StatusAprovacaoProposta.Pendente;
        p.AprovadorId = null;
        await db.SaveChangesAsync(ct);
        await NotificarAprovadoresAsync(nova, ct);
        return nova;
    }

    public async Task<bool> DecidirPropostaAsync(long propostaId, bool aprovar, string? comentario, CancellationToken ct = default)
    {
        var p = await db.Propostas.FirstOrDefaultAsync(x => x.Id == propostaId, ct)
            ?? throw new KeyNotFoundException($"Proposta {propostaId} não encontrada.");
        await Propostas.RevisoesProposta.ExigirUltimaAsync(db, p, ct);
        var ativa = await EmAndamentoAsync(propostaId, ct);
        if (ativa is null)
        {
            if (p.IsTemplate) return false;
            var (fluxo, _) = await EncontrarFluxoAsync(p, ct);
            if (fluxo is null) return false;

            var ultima = await db.SolicitacoesAprovacao
                .Where(s => s.EntidadeAlvo == EntidadeAlvo.Proposta && s.RegistroId == propostaId)
                .OrderByDescending(s => s.Id).FirstOrDefaultAsync(ct);
            if (aprovar && p.StatusAprovacao == StatusAprovacaoProposta.Aprovada && ultima is { Status: StatusSolicitacaoAprovacao.Aprovado })
                throw new RegraNegocioException("A proposta já está aprovada.");
            if (!aprovar && p.StatusAprovacao == StatusAprovacaoProposta.Rejeitada && ultima is { Status: StatusSolicitacaoAprovacao.Rejeitado })
                throw new RegraNegocioException("A proposta já está rejeitada.");
            ativa = await AvaliarInternoAsync(p, explicito: true, null, ct);
            if (ativa is null) return false;
        }
        await DecidirInternoAsync(ativa, p, aprovar, comentario, ct);
        return true;
    }

    public async Task<SolicitacaoAprovacaoDto> DecidirSolicitacaoAsync(long solicitacaoId, bool aprovar, string? comentario, CancellationToken ct = default)
    {
        var t = db.EmpresaIdAtual;
        var sol = await db.SolicitacoesAprovacao.IgnoreQueryFilters()
            .FirstOrDefaultAsync(s => s.Id == solicitacaoId && s.EmpresaId == t, ct)
            ?? throw new KeyNotFoundException($"Solicitação {solicitacaoId} não encontrada.");
        if (!sol.Ativo) throw new RegraNegocioException("Esta solicitação foi cancelada.");
        if (sol.EntidadeAlvo == EntidadeAlvo.Negocio)
        {
            var n = await db.Negocios.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == sol.RegistroId && x.EmpresaId == t && x.Ativo, ct)
                ?? throw new RegraNegocioException("O negócio desta solicitação não existe mais.");
            await DecidirInternoAsync(sol, aprovar, comentario, (status, _) => n.StatusAprovacao = status, eventoEntidade: null, ct);
            return (await MontarAsync([sol], ct))[0];
        }
        if (sol.EntidadeAlvo != EntidadeAlvo.Proposta) throw new RegraNegocioException("Há aprovação só de propostas e negócios.");
        var p = await db.Propostas.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == sol.RegistroId && x.EmpresaId == t, ct)
            ?? throw new RegraNegocioException("A proposta desta solicitação não existe mais.");
        await Propostas.RevisoesProposta.ExigirUltimaAsync(db, p, ct);
        await DecidirInternoAsync(sol, p, aprovar, comentario, ct);
        return (await MontarAsync([sol], ct))[0];
    }

    private Task DecidirInternoAsync(SolicitacaoAprovacao sol, Proposta p, bool aprovar, string? comentario, CancellationToken ct)
        => DecidirInternoAsync(sol, aprovar, comentario, (status, decisor) => { p.StatusAprovacao = status; p.AprovadorId = decisor; },
            eventoEntidade: "Proposta", ct);

    /// <summary>
    /// Decide o nível atual. <paramref name="definirSituacao"/> grava a situação final no registro (aprovado ou rejeitado);
    /// <paramref name="eventoEntidade"/> = entidade do evento de automação no fim (nulo = sem evento).
    /// </summary>
    private async Task DecidirInternoAsync(SolicitacaoAprovacao sol, bool aprovar, string? comentario,
        Action<StatusAprovacaoProposta, long> definirSituacao, string? eventoEntidade, CancellationToken ct)
    {
        if (sol.Status is StatusSolicitacaoAprovacao.Aprovado or StatusSolicitacaoAprovacao.Rejeitado)
            throw new RegraNegocioException("Esta solicitação já foi concluída.");

        comentario = string.IsNullOrWhiteSpace(comentario) ? null : comentario.Trim();
        if (comentario is { Length: > 1000 }) throw new RegraNegocioException("O comentário pode ter até 1000 caracteres.");

        var fluxos = await CarregarFluxosAsync([sol.FluxoAprovacaoId], ct);
        if (!fluxos.TryGetValue(sol.FluxoAprovacaoId, out var fluxo))
            throw new RegraNegocioException("O fluxo desta solicitação não existe mais.");
        var nivel = fluxo.Niveis.FirstOrDefault(n => n.Nivel == sol.NivelAtual);
        var total = fluxo.Niveis.Count;

        var eu = db.UsuarioIdAtual ?? throw new AcessoNegadoException("Somente um usuário autenticado pode aprovar ou rejeitar.");
        var ehAprovador = nivel is not null && EhAprovador(nivel, eu, db.PerfilAtual);
        var foraDaAlcada = false;
        if (!ehAprovador)
        {
            if (db.PerfilAtual != PerfilUsuario.Administrador)
                throw new AcessoNegadoException($"Você não é aprovador do nível {sol.NivelAtual} desta solicitação.");
            foraDaAlcada = true;
        }

        if (!aprovar && comentario is null)
            throw new RegraNegocioException("Informe o motivo da rejeição no comentário.");

        var agora = DateTime.UtcNow;
        var nivelDecidido = sol.NivelAtual;
        sol.AprovadoPorId = eu;
        sol.ComentarioDecisao = comentario;

        string tituloLog;
        if (!aprovar)
        {
            sol.Status = StatusSolicitacaoAprovacao.Rejeitado;
            sol.RejeitadoEm = agora;
            definirSituacao(StatusAprovacaoProposta.Rejeitada, eu);
            tituloLog = $"Nível {nivelDecidido} rejeitado";
        }
        else if (nivelDecidido >= total)
        {
            sol.Status = StatusSolicitacaoAprovacao.Aprovado;
            sol.AprovadoEm = agora;
            definirSituacao(StatusAprovacaoProposta.Aprovada, eu);
            tituloLog = $"Nível {nivelDecidido} aprovado (aprovação concluída)";
        }
        else
        {
            sol.Status = StatusSolicitacaoAprovacao.AprovadoNivel;
            sol.NivelAtual = nivelDecidido + 1;
            tituloLog = $"Nível {nivelDecidido} aprovado";
        }
        if (foraDaAlcada) tituloLog += " por Administrador (fora da alçada do nível)";

        db.RegistrosAlteracao.Add(new RegistroAlteracao
        {
            EmpresaId = sol.EmpresaId,
            UsuarioId = eu,
            UsuarioNome = db.UsuarioNomeAtual,
            Usuario = db.UsuarioAtual,
            Acao = AcaoDecisao,
            EntidadeAlvo = sol.EntidadeAlvo,
            RegistroId = sol.RegistroId,
            Titulo = tituloLog,
            DadosDepois = JsonSerializer.Serialize(new
            {
                solicitacaoId = sol.Id,
                nivel = nivelDecidido,
                decisao = aprovar ? "Aprovado" : "Rejeitado",
                comentario,
                foraDaAlcada
            })
        });
        await db.SaveChangesAsync(ct);

        // E-mails (falha só vai para o log): próximo nível avisa os aprovadores; decisão final avisa quem pediu.
        if (sol.Status == StatusSolicitacaoAprovacao.AprovadoNivel) await NotificarAprovadoresAsync(sol, ct);
        else await NotificarSolicitanteAsync(sol, aprovar, comentario, ct);

        if (sol.Status == StatusSolicitacaoAprovacao.AprovadoNivel || eventoEntidade is null) return;
        await publicador.PublicarEventoAsync(new EventoAutomacao
        {
            EmpresaId = sol.EmpresaId,
            RegistroId = sol.RegistroId,
            EntidadeAlvo = eventoEntidade,
            Gatilho = aprovar ? "PropostaAprovada" : "StatusMudou",
            DisparadoPor = db.UsuarioAtual
        }, ct);
    }

    // =====================================================================
    // Negócio: a regra vale para ganhar. Só solicita quem pede (não abre solicitação a cada edição).
    // =====================================================================

    public async Task<PendenciaAprovacaoDto?> PendenciaAprovacaoNegocioAsync(long negocioId, CancellationToken ct = default)
    {
        var n = await db.Negocios.AsNoTracking().FirstOrDefaultAsync(x => x.Id == negocioId, ct);
        if (n is null) return null;
        var fluxo = await EncontrarFluxoAsync(n, ct);
        if (fluxo is null) return null;
        var texto = await MensagemDaRegraAsync(fluxo, EntidadeAlvo.Negocio, negocioId, ct);
        var mensagem = texto is null ? "" : $" {texto}";
        switch (n.StatusAprovacao)
        {
            case StatusAprovacaoProposta.Aprovada:
                return null;
            case StatusAprovacaoProposta.Pendente:
                var ativa = await EmAndamentoAsync(EntidadeAlvo.Negocio, negocioId, ct);
                if (ativa is null) // pendente sem solicitação (cancelada por fora): pode pedir de novo
                    return new($"Este negócio precisa de aprovação para ser ganho (regra \"{fluxo.Nome}\"). Solicite a aprovação.{mensagem}", true);
                var total = (await CarregarFluxosAsync([ativa.FluxoAprovacaoId], ct)).Values.FirstOrDefault()?.Niveis.Count ?? 0;
                return new($"Este negócio está aguardando aprovação (nível {ativa.NivelAtual} de {total}).", false);
            case StatusAprovacaoProposta.Rejeitada:
                return new("Este negócio foi rejeitado na aprovação. Ajuste-o e solicite uma nova aprovação.", true);
            default:
                return new($"Este negócio precisa de aprovação para ser ganho (regra \"{fluxo.Nome}\"). Solicite a aprovação.{mensagem}", true);
        }
    }

    public async Task<SolicitacaoAprovacaoDto> SolicitarAprovacaoNegocioAsync(long negocioId, string? observacao, CancellationToken ct = default)
    {
        var n = await db.Negocios.FirstOrDefaultAsync(x => x.Id == negocioId, ct)
            ?? throw new KeyNotFoundException($"Negócio {negocioId} não encontrado.");
        if (n.FechadoEm is not null) throw new RegraNegocioException("Este negócio já está fechado.");
        if (observacao is { Length: > 1000 }) throw new RegraNegocioException("A observação pode ter até 1000 caracteres.");
        var fluxo = await EncontrarFluxoAsync(n, ct)
            ?? throw new RegraNegocioException("Nenhuma regra de aprovação ativa se aplica a este negócio.");
        if (await EmAndamentoAsync(EntidadeAlvo.Negocio, negocioId, ct) is { } ativa)
        {
            var total = (await CarregarFluxosAsync([ativa.FluxoAprovacaoId], ct)).Values.FirstOrDefault()?.Niveis.Count ?? 0;
            throw new RegraNegocioException($"Este negócio já aguarda aprovação (nível {ativa.NivelAtual} de {total}).");
        }
        if (n.StatusAprovacao == StatusAprovacaoProposta.Aprovada)
            throw new RegraNegocioException("Este negócio já está aprovado.");

        var nova = new SolicitacaoAprovacao
        {
            EmpresaId = n.EmpresaId,
            FluxoAprovacaoId = fluxo.Id,
            RegistroId = n.Id,
            EntidadeAlvo = EntidadeAlvo.Negocio,
            NivelAtual = 1,
            Status = StatusSolicitacaoAprovacao.Pendente,
            SolicitadoPorId = db.UsuarioIdAtual,
            Observacao = Truncar(string.IsNullOrWhiteSpace(observacao) ? null : observacao.Trim(), 1000)
        };
        db.SolicitacoesAprovacao.Add(nova);
        n.StatusAprovacao = StatusAprovacaoProposta.Pendente;
        await db.SaveChangesAsync(ct);
        await NotificarAprovadoresAsync(nova, ct);
        return (await MontarAsync([nova], ct))[0];
    }

    public async Task ReabrirAprovacaoNegocioAsync(long negocioId, CancellationToken ct = default)
    {
        var n = await db.Negocios.FirstOrDefaultAsync(x => x.Id == negocioId, ct);
        if (n is null) return;
        var ativa = await EmAndamentoAsync(EntidadeAlvo.Negocio, negocioId, ct);
        if (ativa is null && n.StatusAprovacao is null) return;
        if (ativa is not null) Cancelar(ativa, "Reiniciada: o negócio foi alterado durante a aprovação.");
        n.StatusAprovacao = null;
        await db.SaveChangesAsync(ct);
    }

    private static bool EhAprovador(NivelAprovacao nivel, long usuarioId, PerfilUsuario? perfil)
        => nivel.Aprovadores.Any(a => a.UsuarioId == usuarioId || (a.UsuarioId is null && a.Perfil != null && a.Perfil == perfil));

    // =====================================================================
    // Consultas
    // =====================================================================

    // List (e não array): o Contains de array vira span no C# 14 e o EF não consegue traduzir.
    private static readonly List<StatusSolicitacaoAprovacao> EmAndamentoStatus =
        [StatusSolicitacaoAprovacao.Pendente, StatusSolicitacaoAprovacao.AprovadoNivel];

    public async Task<List<SolicitacaoAprovacaoDto>> MinhasAsync(CancellationToken ct = default)
    {
        var eu = db.UsuarioIdAtual;
        if (eu is null) return [];
        var abertas = await db.SolicitacoesAprovacao.AsNoTracking()
            .Where(s => EntidadesComAprovacao.Contains(s.EntidadeAlvo) && EmAndamentoStatus.Contains(s.Status))
            .OrderByDescending(s => s.Id).Take(300).ToListAsync(ct);
        var fluxos = await CarregarFluxosAsync(abertas.Select(s => s.FluxoAprovacaoId), ct);
        var minhas = abertas.Where(s => fluxos.TryGetValue(s.FluxoAprovacaoId, out var f)
            && f.Niveis.FirstOrDefault(n => n.Nivel == s.NivelAtual) is { } n && EhAprovador(n, eu.Value, db.PerfilAtual))
            .Take(100).ToList();
        return await MontarAsync(minhas, ct);
    }

    public async Task<List<SolicitacaoAprovacaoDto>> SolicitadasPorMimAsync(CancellationToken ct = default)
    {
        var eu = db.UsuarioIdAtual;
        if (eu is null) return [];
        var t = db.EmpresaIdAtual;
        var sols = await db.SolicitacoesAprovacao.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.EmpresaId == t && EntidadesComAprovacao.Contains(s.EntidadeAlvo) && s.SolicitadoPorId == eu)
            .OrderByDescending(s => s.Id).Take(100).ToListAsync(ct);
        return await MontarAsync(sols, ct);
    }

    public async Task<List<SolicitacaoAprovacaoDto>> HistoricoAsync(string? entidade, long? id, CancellationToken ct = default)
    {
        EntidadeAlvo? alvo = string.IsNullOrWhiteSpace(entidade) ? null : EntidadeDe(entidade);

        var t = db.EmpresaIdAtual;
        var q = db.SolicitacoesAprovacao.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.EmpresaId == t && EntidadesComAprovacao.Contains(s.EntidadeAlvo));
        if (alvo is { } a) q = q.Where(s => s.EntidadeAlvo == a);
        // Histórico de um registro: do cadastro pedido (sem cadastro = proposta, como antes).
        if (id is { } rid)
        {
            // Só de registro que o usuário enxerga (filtros globais de escopo).
            var visivel = (alvo ?? EntidadeAlvo.Proposta) == EntidadeAlvo.Negocio
                ? await db.Negocios.AnyAsync(n => n.Id == rid, ct)
                : await db.Propostas.AnyAsync(p => p.Id == rid, ct);
            if (!visivel) return [];
            q = q.Where(s => s.RegistroId == rid && s.EntidadeAlvo == (alvo ?? EntidadeAlvo.Proposta));
        }
        else
        {
            // Sem registro: o que já foi concluído ou cancelado; Administrador vê tudo, os demais o que pediram ou decidiram.
            q = q.Where(s => !EmAndamentoStatus.Contains(s.Status) || !s.Ativo);
            if (db.PerfilAtual != PerfilUsuario.Administrador)
            {
                var eu = db.UsuarioIdAtual;
                q = q.Where(s => s.SolicitadoPorId == eu || s.AprovadoPorId == eu);
            }
        }
        var sols = await q.OrderByDescending(s => s.Id).Take(100).ToListAsync(ct);
        return await MontarAsync(sols, ct);
    }

    // ---------- Montagem dos DTOs ----------

    private async Task<List<SolicitacaoAprovacaoDto>> MontarAsync(List<SolicitacaoAprovacao> sols, CancellationToken ct)
    {
        if (sols.Count == 0) return [];
        var t = db.EmpresaIdAtual;
        var fluxos = await CarregarFluxosAsync(sols.Select(s => s.FluxoAprovacaoId), ct);

        var propostaIds = sols.Where(s => s.EntidadeAlvo == EntidadeAlvo.Proposta).Select(s => s.RegistroId).Distinct().ToList();
        var negocioIds = sols.Where(s => s.EntidadeAlvo == EntidadeAlvo.Negocio).Select(s => s.RegistroId).Distinct().ToList();
        var propostas = await db.Propostas.IgnoreQueryFilters().AsNoTracking()
            .Where(p => p.EmpresaId == t && propostaIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        var negocios = negocioIds.Count == 0 ? [] : await db.Negocios.IgnoreQueryFilters().AsNoTracking()
            .Where(n => n.EmpresaId == t && negocioIds.Contains(n.Id)).ToDictionaryAsync(n => n.Id, ct);
        var itens = (await db.ItensProposta.IgnoreQueryFilters().AsNoTracking()
            .Where(i => i.EmpresaId == t && i.Ativo && propostaIds.Contains(i.PropostaId)).ToListAsync(ct))
            .ToLookup(i => i.PropostaId);

        var clienteIds = propostas.Values.Where(p => p.ClienteId != null).Select(p => p.ClienteId!.Value)
            .Concat(negocios.Values.Select(n => n.ClienteId)).Distinct().ToList();
        var clientes = clienteIds.Count == 0 ? [] : await db.Clientes.IgnoreQueryFilters().AsNoTracking()
            .Where(c => c.EmpresaId == t && clienteIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Nome, ct);
        var moedaIds = propostas.Values.Where(p => p.MoedaId != null).Select(p => p.MoedaId!.Value)
            .Concat(negocios.Values.Where(n => n.MoedaId != null).Select(n => n.MoedaId!.Value)).Distinct().ToList();
        var moedas = moedaIds.Count == 0 ? [] : await db.Moedas.IgnoreQueryFilters().AsNoTracking()
            .Where(m => moedaIds.Contains(m.Id)).ToDictionaryAsync(m => m.Id, ct);

        var usuarioIds = sols.SelectMany(s => new[] { s.SolicitadoPorId, s.AprovadoPorId }).Where(x => x != null).Select(x => x!.Value)
            .Concat(fluxos.Values.SelectMany(f => f.Niveis).SelectMany(n => n.Aprovadores).Where(a => a.UsuarioId != null).Select(a => a.UsuarioId!.Value));
        var nomes = await NomesUsuariosAsync(usuarioIds, ct);

        // Decisões por nível (gravadas no log de alterações)
        var logs = await db.RegistrosAlteracao.AsNoTracking()
            .Where(r => r.EmpresaId == t && r.Acao == AcaoDecisao
                && ((r.EntidadeAlvo == EntidadeAlvo.Proposta && propostaIds.Contains(r.RegistroId))
                    || (r.EntidadeAlvo == EntidadeAlvo.Negocio && negocioIds.Contains(r.RegistroId))))
            .OrderBy(r => r.Id).ToListAsync(ct);
        var decisoes = new List<(long SolicitacaoId, int Nivel, string Decisao, string? Comentario, bool Fora, RegistroAlteracao Log)>();
        foreach (var l in logs)
        {
            try
            {
                using var doc = JsonDocument.Parse(l.DadosDepois ?? "{}");
                var r = doc.RootElement;
                decisoes.Add((r.GetProperty("solicitacaoId").GetInt64(), r.GetProperty("nivel").GetInt32(),
                    r.GetProperty("decisao").GetString() ?? "",
                    r.TryGetProperty("comentario", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString() : null,
                    r.TryGetProperty("foraDaAlcada", out var fa) && fa.ValueKind == JsonValueKind.True, l));
            }
            catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException) { }
        }

        var eu = db.UsuarioIdAtual;
        var lista = new List<SolicitacaoAprovacaoDto>();
        foreach (var s in sols)
        {
            fluxos.TryGetValue(s.FluxoAprovacaoId, out var fluxo);
            var emAndamento = EmAndamentoStatus.Contains(s.Status);
            var situacao = !s.Ativo && emAndamento ? "Cancelada" : s.Status switch
            {
                StatusSolicitacaoAprovacao.Aprovado => "Aprovada",
                StatusSolicitacaoAprovacao.Rejeitado => "Rejeitada",
                _ => "EmAndamento"
            };
            var niveis = fluxo?.Niveis ?? [];

            var passos = new List<PassoAprovacaoDto>();
            foreach (var n in niveis)
            {
                var passo = new PassoAprovacaoDto
                {
                    Nivel = n.Nivel,
                    Descricao = n.Descricao,
                    Aprovadores = n.Aprovadores.Select(a => a.UsuarioId is { } u
                        ? (nomes.TryGetValue(u, out var nome) ? nome : $"Usuário {u}")
                        : $"Qualquer {a.Perfil}").ToList()
                };
                var d = decisoes.LastOrDefault(x => x.SolicitacaoId == s.Id && x.Nivel == n.Nivel);
                if (d.Log is not null)
                {
                    passo.Estado = d.Decisao;
                    passo.DecididoPorId = d.Log.UsuarioId;
                    passo.DecididoPorNome = d.Log.UsuarioNome ?? d.Log.Usuario;
                    passo.DecididoEm = d.Log.DataHora;
                    passo.Comentario = d.Comentario;
                    passo.ForaDaAlcada = d.Fora;
                }
                else if (situacao == "Cancelada" && n.Nivel >= s.NivelAtual) passo.Estado = "Cancelado";
                else if (situacao == "EmAndamento" && n.Nivel == s.NivelAtual) passo.Estado = "Atual";
                passos.Add(passo);
            }

            var podeDecidir = false;
            if (situacao == "EmAndamento" && eu is { } uid)
            {
                var atual = niveis.FirstOrDefault(n => n.Nivel == s.NivelAtual);
                podeDecidir = db.PerfilAtual == PerfilUsuario.Administrador || (atual is not null && EhAprovador(atual, uid, db.PerfilAtual));
            }

            PropostaResumoAprovacaoDto? resumo = null;
            RegistroResumoAprovacaoDto? registro = null;
            if (s.EntidadeAlvo == EntidadeAlvo.Negocio && negocios.TryGetValue(s.RegistroId, out var neg))
            {
                moedas.TryGetValue(neg.MoedaId ?? 0, out var moedaNeg);
                registro = new RegistroResumoAprovacaoDto
                {
                    Id = neg.Id,
                    Titulo = neg.Titulo,
                    ClienteId = neg.ClienteId,
                    ClienteNome = clientes.TryGetValue(neg.ClienteId, out var cnn) ? cnn : null,
                    Valor = neg.Valor,
                    MoedaId = neg.MoedaId,
                    MoedaSimbolo = moedaNeg?.Simbolo,
                    MoedaCodigo = moedaNeg?.Codigo,
                    StatusAprovacao = neg.StatusAprovacao?.ToString()
                };
            }
            if (s.EntidadeAlvo == EntidadeAlvo.Proposta && propostas.TryGetValue(s.RegistroId, out var prop))
            {
                var m = Metricas(prop, itens[prop.Id].ToList());
                moedas.TryGetValue(prop.MoedaId ?? 0, out var moeda);
                resumo = new PropostaResumoAprovacaoDto
                {
                    Id = prop.Id,
                    Numero = prop.Numero,
                    Codigo = CodigoProposta.De(prop),
                    Titulo = prop.Titulo,
                    ClienteId = prop.ClienteId,
                    ClienteNome = prop.ClienteId is { } cid && clientes.TryGetValue(cid, out var cn) ? cn : null,
                    Valor = prop.Valor ?? m.Valor,
                    MoedaId = prop.MoedaId,
                    MoedaSimbolo = moeda?.Simbolo,
                    MoedaCodigo = moeda?.Codigo,
                    DescontoPercentual = m.DescontoPercentual,
                    StatusAprovacao = prop.StatusAprovacao?.ToString()
                };
                registro = new RegistroResumoAprovacaoDto
                {
                    Id = resumo.Id, Numero = resumo.Numero, Codigo = resumo.Codigo, Titulo = resumo.Titulo, ClienteId = resumo.ClienteId, ClienteNome = resumo.ClienteNome,
                    Valor = resumo.Valor, MoedaId = resumo.MoedaId, MoedaSimbolo = resumo.MoedaSimbolo, MoedaCodigo = resumo.MoedaCodigo,
                    StatusAprovacao = resumo.StatusAprovacao
                };
            }

            var dec = situacao is "Aprovada" or "Rejeitada";
            lista.Add(new SolicitacaoAprovacaoDto
            {
                Id = s.Id,
                FluxoId = s.FluxoAprovacaoId,
                FluxoNome = fluxo?.Nome,
                Entidade = s.EntidadeAlvo.ToString(),
                RegistroId = s.RegistroId,
                Status = s.Status.ToString(),
                Situacao = situacao,
                NivelAtual = s.NivelAtual,
                TotalNiveis = niveis.Count,
                SolicitadoPorId = s.SolicitadoPorId,
                SolicitadoPorNome = s.SolicitadoPorId is { } sp && nomes.TryGetValue(sp, out var spn) ? spn : null,
                SolicitadoEm = s.CriadoEm,
                Observacao = s.Observacao,
                DecididoPorId = s.AprovadoPorId,
                DecididoPorNome = s.AprovadoPorId is { } ap && nomes.TryGetValue(ap, out var apn) ? apn : null,
                DecididoEm = dec ? (s.AprovadoEm ?? s.RejeitadoEm) : null,
                ComentarioDecisao = s.ComentarioDecisao,
                PodeDecidir = podeDecidir,
                Proposta = resumo,
                Registro = registro,
                Passos = passos
            });
        }
        return lista;
    }

    private static string? Truncar(string? s, int max) => s is null || s.Length <= max ? s : s[..max];
}
