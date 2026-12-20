using System.Text.Json;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Servicos;

public sealed record InteracaoDto(long Id, long? TipoInteracaoId, string Texto, DateTime DataHora, long? UsuarioId, string? UsuarioNome);

/// <summary>
/// Registro de interação feito à mão na linha do tempo de cliente, contato ou negócio. Fica em <see cref="RegistroAlteracao"/>
/// com Acao "Interacao" (as da automação são "AutomacaoExecutada" e não se editam). O texto completo vai em DadosDepois
/// ({"texto": "..."}) e o início dele em Titulo, que tem limite de 500 caracteres.
/// Criar exige poder editar o registro (a rota é conferida pela matriz de permissões); editar e excluir, ser o autor ou administrador.
/// </summary>
public class InteracaoRegistroServico(AppDbContext db)
{
    public const string AcaoInteracao = "Interacao";
    public const int TextoMaximo = 4000;
    private const int TituloMaximo = 500;

    public static bool EntidadeAceita(EntidadeAlvo e) => e is EntidadeAlvo.Cliente or EntidadeAlvo.PessoaContato or EntidadeAlvo.Negocio;

    public async Task<InteracaoDto> CriarAsync(EntidadeAlvo entidade, long registroId, long? tipoId, DateTime? dataHora, string? texto, CancellationToken ct)
    {
        Exigir(entidade);
        await ValorCampoRegistroServico.ExigirRegistroAsync(db, entidade, registroId, ct);
        var tipo = await TipoAsync(tipoId, ct);
        var dados = Validar(texto, dataHora);

        var r = new RegistroAlteracao
        {
            EmpresaId = db.EmpresaIdAtual,
            UsuarioId = db.UsuarioIdAtual,
            UsuarioNome = db.UsuarioNomeAtual,
            Usuario = db.UsuarioAtual,
            Acao = AcaoInteracao,
            EntidadeAlvo = entidade,
            RegistroId = registroId,
            TipoInteracaoId = tipo,
        };
        Aplicar(r, dados.Texto, dados.DataHora);
        db.RegistrosAlteracao.Add(r);
        await db.SaveChangesAsync(ct);
        return Dto(r);
    }

    public async Task<InteracaoDto> EditarAsync(EntidadeAlvo entidade, long registroId, long id, long? tipoId, DateTime? dataHora, string? texto, CancellationToken ct)
    {
        Exigir(entidade);
        await ValorCampoRegistroServico.ExigirRegistroAsync(db, entidade, registroId, ct);
        var r = await ObterAsync(entidade, registroId, id, ct);
        ExigirAutorOuAdmin(r, "editar");
        var tipo = await TipoAsync(tipoId ?? r.TipoInteracaoId, ct, mantem: r.TipoInteracaoId);
        var dados = Validar(texto, dataHora);
        r.TipoInteracaoId = tipo;
        Aplicar(r, dados.Texto, dados.DataHora);
        await db.SaveChangesAsync(ct);
        return Dto(r);
    }

    public async Task ExcluirAsync(EntidadeAlvo entidade, long registroId, long id, CancellationToken ct)
    {
        Exigir(entidade);
        await ValorCampoRegistroServico.ExigirRegistroAsync(db, entidade, registroId, ct);
        var r = await ObterAsync(entidade, registroId, id, ct);
        ExigirAutorOuAdmin(r, "excluir");
        db.RegistrosAlteracao.Remove(r);
        await db.SaveChangesAsync(ct);
    }

    private static void Exigir(EntidadeAlvo entidade)
    {
        if (!EntidadeAceita(entidade)) throw new RegraNegocioException("Registro de interação vale para cliente, contato e negócio.");
    }

    private async Task<RegistroAlteracao> ObterAsync(EntidadeAlvo entidade, long registroId, long id, CancellationToken ct)
        => await db.RegistrosAlteracao.FirstOrDefaultAsync(r => r.Id == id && r.EmpresaId == db.EmpresaIdAtual && r.Acao == AcaoInteracao
                && r.EntidadeAlvo == entidade && r.RegistroId == registroId, ct)
            ?? throw new KeyNotFoundException($"Interação {id} não encontrada.");

    private void ExigirAutorOuAdmin(RegistroAlteracao r, string verbo)
    {
        var admin = db.PerfilAtual == PerfilUsuario.Administrador;
        var autor = r.UsuarioId is not null && r.UsuarioId == db.UsuarioIdAtual;
        if (!admin && !autor) throw new AcessoNegadoException($"Só o autor ou um administrador pode {verbo} esta interação.");
    }

    /// <summary>Tipo escolhido (ativo); sem tipo, o padrão da empresa. Na edição, o tipo que já estava gravado continua valendo mesmo inativado.</summary>
    private async Task<long?> TipoAsync(long? tipoId, CancellationToken ct, long? mantem = null)
    {
        if (tipoId is null)
            return await db.TiposInteracao.AsNoTracking().Where(t => t.Ativo).OrderByDescending(t => t.Padrao).ThenBy(t => t.Ordem).ThenBy(t => t.Id)
                .Select(t => (long?)t.Id).FirstOrDefaultAsync(ct);
        var existe = await db.TiposInteracao.AsNoTracking().AnyAsync(t => t.Id == tipoId && (t.Ativo || t.Id == mantem), ct);
        return existe ? tipoId : throw new RegraNegocioException("Escolha um tipo de interação ativo.");
    }

    private static (string Texto, DateTime DataHora) Validar(string? texto, DateTime? dataHora)
    {
        var limpo = (texto ?? "").Trim();
        if (limpo.Length == 0) throw new RegraNegocioException("Escreva o texto da interação.");
        if (limpo.Length > TextoMaximo) throw new RegraNegocioException($"O texto da interação passa de {TextoMaximo} caracteres.");
        if (Infrastructure.Middleware.SanitizacaoMiddleware.TextoSuspeito(limpo)) throw new RegraNegocioException("HTML e scripts não são permitidos neste campo.");
        var quando = dataHora is null ? DateTime.UtcNow : dataHora.Value.Kind == DateTimeKind.Unspecified
            ? DateTime.SpecifyKind(dataHora.Value, DateTimeKind.Utc) : dataHora.Value.ToUniversalTime();
        if (quando > DateTime.UtcNow.AddMinutes(5)) throw new RegraNegocioException("A data da interação não pode estar no futuro.");
        return (limpo, quando);
    }

    private static void Aplicar(RegistroAlteracao r, string texto, DateTime dataHora)
    {
        var primeiraLinha = texto.ReplaceLineEndings(" ");
        r.Titulo = primeiraLinha.Length > TituloMaximo ? primeiraLinha[..(TituloMaximo - 1)] + "…" : primeiraLinha;
        r.DadosDepois = JsonSerializer.Serialize(new { texto });
        r.DataHora = dataHora;
    }

    public static string TextoDe(RegistroAlteracao r)
    {
        try
        {
            using var json = JsonDocument.Parse(r.DadosDepois ?? "{}");
            if (json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty("texto", out var t) && t.ValueKind == JsonValueKind.String)
                return t.GetString() ?? "";
        }
        catch (JsonException) { }
        return r.Titulo ?? "";
    }

    private static InteracaoDto Dto(RegistroAlteracao r) => new(r.Id, r.TipoInteracaoId, TextoDe(r), r.DataHora, r.UsuarioId, r.UsuarioNome);
}
