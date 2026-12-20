using System.Text.RegularExpressions;
using AST.Comercial.Application.Dtos;
using AST.Comercial.Application.IntegracoesProntas;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using AST.Comercial.Infrastructure.Fusos;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Servicos;

/// <summary>
/// Agenda em .ics: link pessoal secreto (assinatura de calendário do Google Agenda e do Outlook, sem login) e o .ics de uma atividade.
/// O feed traz as atividades abertas com data e as concluídas nos últimos 30 dias.
/// </summary>
public partial class AgendaServico(AppDbContext db, IFusoHorarioServico fusos, IConfiguration configuracao) : IAgendaServico
{
    public const int DiasConcluidas = 30;
    public const int MaxEventos = 2000;
    private static readonly TimeSpan Duracao = TimeSpan.FromMinutes(30);

    [GeneratedRegex(@"^[A-Za-z0-9_\-]{20,100}$")]
    private static partial Regex TokenRegex();

    private static string Caminho(string token) => $"/api/publico/agenda/{token}.ics";

    public async Task<AgendaLinkDto> ObterAsync(CancellationToken ct = default)
    {
        var usuarioId = db.UsuarioIdAtual ?? throw new RegraNegocioException("Usuário não identificado.");
        var t = await db.TokensAgenda.AsNoTracking().Where(x => x.UsuarioId == usuarioId).OrderByDescending(x => x.Id).FirstOrDefaultAsync(ct);
        return t is null ? new(false, null, null) : new(true, Caminho(t.Token), t.Token);
    }

    public async Task<AgendaLinkDto> GerarAsync(CancellationToken ct = default)
    {
        var usuarioId = db.UsuarioIdAtual ?? throw new RegraNegocioException("Usuário não identificado.");
        await db.TokensAgenda.Where(x => x.UsuarioId == usuarioId).ExecuteUpdateAsync(s => s.SetProperty(x => x.Ativo, false), ct);
        var t = new TokenAgenda { EmpresaId = db.EmpresaIdAtual, UsuarioId = usuarioId, Token = FormularioExternoServico.NovoToken() };
        db.TokensAgenda.Add(t);
        await db.SaveChangesAsync(ct);
        return new(true, Caminho(t.Token), t.Token);
    }

    public async Task<bool> RevogarAsync(CancellationToken ct = default)
    {
        var usuarioId = db.UsuarioIdAtual ?? throw new RegraNegocioException("Usuário não identificado.");
        return await db.TokensAgenda.Where(x => x.UsuarioId == usuarioId).ExecuteUpdateAsync(s => s.SetProperty(x => x.Ativo, false), ct) > 0;
    }

    public async Task<string?> CalendarioPorTokenAsync(string token, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(token) || !TokenRegex().IsMatch(token)) return null;
        var t = await db.TokensAgenda.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(x => x.Token == token && x.Ativo, ct);
        if (t is null) return null;
        var usuario = await db.Usuarios.IgnoreQueryFilters().AsNoTracking()
            .Where(u => u.Id == t.UsuarioId && u.EmpresaId == t.EmpresaId && u.Ativo && u.Tipo == TipoUsuario.Normal)
            .Select(u => new { u.Id, u.Nome }).FirstOrDefaultAsync(ct);
        if (usuario is null || !await db.Empresas.IgnoreQueryFilters().AnyAsync(e => e.Id == t.EmpresaId && e.Ativo, ct)) return null;

        var agora = DateTime.UtcNow;
        var desde = agora.AddDays(-DiasConcluidas);
        var atividades = await db.Atividades.IgnoreQueryFilters().AsNoTracking()
            .Include(a => a.TipoAtividade).Include(a => a.Cliente).Include(a => a.Negocio)
            .Where(a => a.EmpresaId == t.EmpresaId && a.Ativo && a.ResponsavelId == usuario.Id && a.DataVencimento != null
                && (!a.Concluida || (a.ConcluidaEm ?? a.DataVencimento) >= desde))
            .OrderByDescending(a => a.DataVencimento).Take(MaxEventos).ToListAsync(ct);

        await db.TokensAgenda.IgnoreQueryFilters().Where(x => x.Id == t.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.UltimoAcessoEm, agora), ct);
        var fuso = await fusos.ObterAsync(t.EmpresaId, ct);
        return Montar($"Atividades de {usuario.Nome}", fuso, atividades, agora);
    }

    public async Task<string?> CalendarioDaAtividadeAsync(long atividadeId, CancellationToken ct = default)
    {
        var a = await db.Atividades.AsNoTracking().Include(x => x.TipoAtividade).Include(x => x.Cliente).Include(x => x.Negocio)
            .FirstOrDefaultAsync(x => x.Id == atividadeId, ct);
        if (a is null) return null;
        if (a.DataVencimento is null) throw new RegraNegocioException("A atividade não tem data. Defina a data para adicioná-la à agenda.");
        return Montar(a.Titulo, await fusos.AtualAsync(ct), [a], DateTime.UtcNow);
    }

    private string Montar(string nome, TimeZoneInfo fuso, IReadOnlyList<Atividade> atividades, DateTime agora)
    {
        var tzid = FusoHorarioEmpresa.ParaIana(fuso.Id);
        var eventos = atividades.Where(a => a.DataVencimento is not null).Select(a => ParaEvento(a)).ToList();
        return GeradorIcs.Calendario(nome, fuso, tzid, eventos, agora);
    }

    private EventoIcs ParaEvento(Atividade a)
    {
        var inicio = DateTime.SpecifyKind(a.DataVencimento!.Value, DateTimeKind.Utc);
        var partes = new List<string>();
        if (!string.IsNullOrWhiteSpace(a.Descricao)) partes.Add(a.Descricao.Trim());
        if (a.Cliente is not null) partes.Add($"Cliente: {a.Cliente.Nome}");
        if (a.Negocio is not null) partes.Add($"Negócio: {a.Negocio.Titulo}");
        var url = Link(a);
        if (url is not null) partes.Add($"Abrir no AST Comercial: {url}");
        return new EventoIcs(
            $"atividade-{a.EmpresaId}-{a.Id}@astcomercial", a.Titulo, inicio, inicio + Duracao, partes.Count == 0 ? null : string.Join("\n", partes),
            url, a.Concluida, a.AtualizadoEm ?? a.CriadoEm, a.TipoAtividade?.Nome);
    }

    /// <summary>Link do registro mais específico: negócio, cliente ou a lista de atividades. Sem App:UrlPublica, sem link.</summary>
    private string? Link(Atividade a)
    {
        var baseUrl = configuracao["App:UrlPublica"];
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https")) return null;
        var raiz = uri.GetLeftPart(UriPartial.Authority);
        if (a.NegocioId is { } n) return $"{raiz}/negocios/{n}";
        if (a.ClienteId is { } c) return $"{raiz}/clientes/{c}";
        return $"{raiz}/atividades";
    }
}
