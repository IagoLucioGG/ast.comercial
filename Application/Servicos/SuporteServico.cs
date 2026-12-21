using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace AST.Comercial.Application.Servicos;

public sealed record LiberacaoSuporteDto(
    long Id, string Motivo, string Modo, DateTime InicioEm, DateTime ExpiraEm, string Situacao, string LiberadoPor,
    DateTime? RevogadaEm, string? RevogadaPor, bool PorPolitica, DateTime? UltimoAcessoEm);

public sealed record LiberarSuporteEntradaDto(int Horas, string? Motivo, string? Modo);

public sealed record EventoSuporteDto(long Id, long? LiberacaoId, DateTime Em, string Tipo, string Autor, string? Detalhe);

public sealed record EntradaSuporteDto(long EmpresaId, string? Chave, string? Nome, string? Email);

public sealed record SessaoSuporteDto(string Token, DateTime ExpiraEm, long EmpresaId, long UsuarioId, string Nome, string Perfil, string Modo, long LiberacaoId, DateTime LiberacaoExpiraEm);

/// <summary>
/// Acesso do suporte da plataforma à conta de uma empresa. O Administrador da empresa libera por N horas (com motivo e modo)
/// e revoga quando quiser. Não existe usuário de plataforma no cadastro: o profissional do suporte entra com a chave da
/// plataforma (<c>Suporte:ChavePlataforma</c>, só no servidor) e o nome dele, e recebe um token que vale enquanto a liberação vigorar.
/// Cada requisição da sessão é conferida contra a liberação e registrada (<see cref="EventoSuporte"/>).
/// </summary>
public class SuporteServico(AppDbContext db, IConfiguration config)
{
    public const int HorasMaximas = 72;
    public const string PoliticaPedir = "PedirLiberacao";
    public const string PoliticaPermitir = "Permitir";
    /// <summary>Duração da liberação gerada pela política "Permitir" (somente leitura).</summary>
    public const int HorasPorPolitica = 4;

    private static string Situacao(LiberacaoSuporte l, DateTime agora)
        => l.RevogadaEm is not null ? "Revogada" : l.ExpiraEm <= agora ? "Expirada" : "Vigente";

    private static LiberacaoSuporteDto Dto(LiberacaoSuporte l, DateTime agora)
        => new(l.Id, l.Motivo, l.Modo.ToString(), l.InicioEm, l.ExpiraEm, Situacao(l, agora), l.LiberadoPorNome, l.RevogadaEm, l.RevogadaPorNome, l.PorPolitica, l.UltimoAcessoEm);

    private string NomeAtual => db.UsuarioNomeAtual ?? db.UsuarioAtual;

    public async Task<List<LiberacaoSuporteDto>> ListarAsync(CancellationToken ct = default)
    {
        var agora = DateTime.UtcNow;
        var lista = await db.LiberacoesSuporte.AsNoTracking().OrderByDescending(l => l.Id).Take(30).ToListAsync(ct);
        return lista.Select(l => Dto(l, agora)).ToList();
    }

    public async Task<LiberacaoSuporteDto> LiberarAsync(LiberarSuporteEntradaDto e, CancellationToken ct = default)
    {
        if (db.UsuarioIdAtual is not { } usuarioId || db.IntegracaoAtual)
            throw new RegraNegocioException("Só um administrador, logado com a própria conta, libera o acesso do suporte.");
        var motivo = (e.Motivo ?? "").Trim();
        if (motivo.Length is < 5 or > 300) throw new RegraNegocioException("Informe o motivo da liberação (de 5 a 300 caracteres).");
        if (e.Horas is < 1 or > HorasMaximas) throw new RegraNegocioException($"A liberação vale de 1 a {HorasMaximas} horas.");
        if (!Enum.TryParse<ModoAcessoSuporte>(e.Modo, true, out var modo) || !Enum.IsDefined(modo))
            throw new RegraNegocioException("Modo inválido: use SomenteLeitura ou LeituraEscrita.");
        var agora = DateTime.UtcNow;
        if (await db.LiberacoesSuporte.AnyAsync(l => l.RevogadaEm == null && l.ExpiraEm > agora, ct))
            throw new ConflitoNegocioException("Já existe uma liberação vigente. Revogue a atual antes de criar outra.");
        var l = new LiberacaoSuporte
        {
            EmpresaId = db.EmpresaIdAtual, LiberadoPorId = usuarioId, LiberadoPorNome = NomeAtual, Motivo = motivo, Modo = modo,
            InicioEm = agora, ExpiraEm = agora.AddHours(e.Horas),
        };
        db.LiberacoesSuporte.Add(l);
        await db.SaveChangesAsync(ct);
        db.EventosSuporte.Add(Evento(l, "Liberada", NomeAtual, $"{e.Horas} h, {modo}. Motivo: {motivo}"));
        await db.SaveChangesAsync(ct);
        return Dto(l, agora);
    }

    public async Task<LiberacaoSuporteDto?> RevogarAsync(long id, CancellationToken ct = default)
    {
        var l = await db.LiberacoesSuporte.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (l is null) return null;
        var agora = DateTime.UtcNow;
        if (l.RevogadaEm is null && l.ExpiraEm > agora)
        {
            l.RevogadaEm = agora;
            l.RevogadaPorNome = NomeAtual;
            db.EventosSuporte.Add(Evento(l, "Revogada", NomeAtual, null));
            await db.SaveChangesAsync(ct);
        }
        return Dto(l, agora);
    }

    public async Task<List<EventoSuporteDto>> EventosAsync(long? liberacaoId, int top, CancellationToken ct = default)
    {
        top = Math.Clamp(top, 1, 500);
        var q = db.EventosSuporte.AsNoTracking().AsQueryable();
        if (liberacaoId is { } id) q = q.Where(e => e.LiberacaoSuporteId == id);
        return await q.OrderByDescending(e => e.Id).Take(top)
            .Select(e => new EventoSuporteDto(e.Id, e.LiberacaoSuporteId, e.Em, e.Tipo, e.Autor, e.Detalhe)).ToListAsync(ct);
    }

    public async Task<string> ObterPoliticaAsync(CancellationToken ct = default)
        => await db.Empresas.AsNoTracking().Where(e => e.Id == db.EmpresaIdAtual).Select(e => e.SuportePolitica).FirstOrDefaultAsync(ct) ?? PoliticaPedir;

    public async Task<string> SalvarPoliticaAsync(string? politica, CancellationToken ct = default)
    {
        var valor = new[] { PoliticaPedir, PoliticaPermitir }.FirstOrDefault(p => string.Equals(p, politica?.Trim(), StringComparison.OrdinalIgnoreCase))
            ?? throw new RegraNegocioException("Política inválida: use PedirLiberacao ou Permitir.");
        var empresa = await db.Empresas.FirstAsync(e => e.Id == db.EmpresaIdAtual, ct);
        if (empresa.SuportePolitica != valor)
        {
            empresa.SuportePolitica = valor;
            empresa.AtualizadoEm = DateTime.UtcNow;
            db.EventosSuporte.Add(new EventoSuporte { EmpresaId = empresa.Id, Tipo = "Politica", Autor = NomeAtual, Detalhe = $"Política do suporte: {valor}" });
            await db.SaveChangesAsync(ct);
        }
        return valor;
    }

    // ---------------------------------------------------------------- lado da plataforma

    public bool EntradaHabilitada => (config["Suporte:ChavePlataforma"] ?? "").Length >= 24;

    private bool ChaveConfere(string? informada)
    {
        if (!EntradaHabilitada || string.IsNullOrEmpty(informada)) return false;
        var a = SHA256.HashData(Encoding.UTF8.GetBytes(informada));
        var b = SHA256.HashData(Encoding.UTF8.GetBytes(config["Suporte:ChavePlataforma"]!));
        return CryptographicOperations.FixedTimeEquals(a, b);
    }

    /// <summary>
    /// Entrada do profissional do suporte na conta. Devolve null quando a chave é inválida (o controller responde 401).
    /// Sem liberação vigente: com a política "Permitir" nasce uma liberação de leitura; senão, acesso negado e registrado.
    /// </summary>
    public async Task<SessaoSuporteDto?> EntrarAsync(EntradaSuporteDto e, CancellationToken ct = default)
    {
        if (!ChaveConfere(e.Chave)) return null;
        var nome = (e.Nome ?? "").Trim();
        if (nome.Length is < 2 or > 100 || nome.Any(char.IsControl)) throw new RegraNegocioException("Informe o nome de quem está entrando (2 a 100 caracteres).");
        var email = (e.Email ?? "").Trim();
        var autor = Truncar(email.Length > 0 && email.Length <= 100 && !email.Any(char.IsControl) ? $"{nome} <{email}>" : nome, 190);
        var empresa = await db.Empresas.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(x => x.Id == e.EmpresaId && x.Ativo, ct)
            ?? throw new KeyNotFoundException();
        db.EmpresaIdAtual = empresa.Id; // filtros globais das entidades de suporte
        var agora = DateTime.UtcNow;
        var l = await db.LiberacoesSuporte.Where(x => x.RevogadaEm == null && x.ExpiraEm > agora).OrderByDescending(x => x.Id).FirstOrDefaultAsync(ct);
        if (l is null && empresa.SuportePolitica == PoliticaPermitir)
        {
            var admin = await db.Usuarios.IgnoreQueryFilters().AsNoTracking()
                .Where(u => u.EmpresaId == empresa.Id && u.Ativo && u.Tipo == TipoUsuario.Normal && u.Perfil == PerfilUsuario.Administrador)
                .OrderBy(u => u.Id).FirstOrDefaultAsync(ct);
            if (admin is not null)
            {
                l = new LiberacaoSuporte
                {
                    EmpresaId = empresa.Id, LiberadoPorId = admin.Id, LiberadoPorNome = "Política da empresa", PorPolitica = true,
                    Motivo = "A empresa permite o acesso do suporte (somente leitura).", Modo = ModoAcessoSuporte.SomenteLeitura,
                    InicioEm = agora, ExpiraEm = agora.AddHours(HorasPorPolitica),
                };
                db.LiberacoesSuporte.Add(l);
                await db.SaveChangesAsync(ct);
                db.EventosSuporte.Add(Evento(l, "Liberada", "Política da empresa", $"{HorasPorPolitica} h, SomenteLeitura (política Permitir)"));
            }
        }
        if (l is null)
        {
            db.EventosSuporte.Add(new EventoSuporte { EmpresaId = empresa.Id, Tipo = "Negada", Autor = autor, Detalhe = "Sem liberação vigente." });
            await db.SaveChangesAsync(ct);
            throw new AcessoNegadoException("A empresa não liberou o acesso do suporte.");
        }
        var grantor = await db.Usuarios.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == l.LiberadoPorId && u.EmpresaId == empresa.Id && u.Ativo, ct)
            ?? throw new RegraNegocioException("O administrador que liberou o acesso não está mais ativo. Peça uma nova liberação.");
        var expira = agora.AddMinutes(60) < l.ExpiraEm ? agora.AddMinutes(60) : l.ExpiraEm;
        var nomeSessao = Truncar($"Suporte: {nome}", 100);
        var jwt = GerarJwt(grantor, nomeSessao, l, expira);
        l.UltimoAcessoEm = agora;
        db.EventosSuporte.Add(Evento(l, "Entrada", autor, $"Modo {l.Modo}"));
        await db.SaveChangesAsync(ct);
        return new SessaoSuporteDto(jwt, expira, empresa.Id, grantor.Id, nomeSessao, PerfilUsuario.Administrador.ToString(), l.Modo.ToString(), l.Id, l.ExpiraEm);
    }

    private string GerarJwt(Usuario u, string nome, LiberacaoSuporte l, DateTime expira)
    {
        var credenciais = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(config["Jwt:Chave"]!)), SecurityAlgorithms.HmacSha256);
        var claims = new List<Claim>
        {
            new("sub", u.Id.ToString()),
            new("jti", Guid.NewGuid().ToString("N")),
            new("empresa_id", u.EmpresaId.ToString()),
            new("nome", nome),
            new("perfil", PerfilUsuario.Administrador.ToString()),
            new("tipo", nameof(TipoUsuario.Normal)),
            new("suporte_liberacao", l.Id.ToString()),
            new("suporte_modo", l.Modo.ToString()),
        };
        var token = new JwtSecurityToken(config["Jwt:Emissor"], config["Jwt:Audiencia"], claims, expires: expira, signingCredentials: credenciais);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static EventoSuporte Evento(LiberacaoSuporte l, string tipo, string autor, string? detalhe)
        => new() { EmpresaId = l.EmpresaId, LiberacaoSuporteId = l.Id, Tipo = tipo, Autor = Truncar(autor, 190), Detalhe = detalhe is null ? null : Truncar(detalhe, 500) };

    private static string Truncar(string s, int max) => s.Length <= max ? s : s[..max];

    /// <summary>Liberação ainda vigente da empresa (usada a cada requisição da sessão do suporte).</summary>
    public async Task<LiberacaoSuporte?> VigenteAsync(long liberacaoId, long empresaId, CancellationToken ct = default)
    {
        var agora = DateTime.UtcNow;
        return await db.LiberacoesSuporte.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(l => l.Id == liberacaoId && l.EmpresaId == empresaId && l.RevogadaEm == null && l.ExpiraEm > agora, ct);
    }
}
