using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Servicos;

/// <summary>Estado atual de um campo Consentimento como a tela recebe (aceito, ou revogado quando já foi aceito antes).</summary>
public sealed record ConsentimentoValor(bool Aceito, bool Revogado, DateTime? Em, int? Versao, string? Origem, long? UsuarioId, string? UsuarioNome);

public sealed record EventoConsentimentoDto(long Id, string Evento, DateTime DataHora, int VersaoTermo, string? TextoTermo, string Origem, long? UsuarioId, string? UsuarioNome, string? Motivo);

public interface IConsentimentoCampoServico
{
    /// <summary>Revoga o consentimento (fica registrado com data, quem revogou e o motivo). Só vale se estiver aceito.</summary>
    Task<ConsentimentoValor> RevogarAsync(EntidadeAlvo entidade, long registroId, long campoId, string? motivo, CancellationToken ct = default);
    /// <summary>Todos os aceites e revogações do campo no registro, do mais novo para o mais antigo.</summary>
    Task<List<EventoConsentimentoDto>> HistoricoAsync(EntidadeAlvo entidade, long registroId, long campoId, CancellationToken ct = default);
}

/// <summary>
/// Regras do campo Consentimento. O estado atual fica no <c>ValorCampo</c> (<c>ValorBooleano</c> aceito, <c>ValorDataHora</c> momento do último evento,
/// <c>ValorInteiro</c> versão do termo, <c>ValorTexto</c> origem, <c>UsuarioValor*</c> quem marcou ou revogou) e o histórico completo em
/// <see cref="ConsentimentoCampo"/>, que só recebe linhas novas.
/// </summary>
public class ConsentimentoCampoServico(AppDbContext db) : IConsentimentoCampoServico
{
    public const string OrigemTela = "Tela";

    public static ConsentimentoValor Ler(ValorCampo vc)
    {
        var aceito = vc.ValorBooleano == true;
        return new ConsentimentoValor(aceito, !aceito && vc.ValorDataHora is not null, vc.ValorDataHora, vc.ValorInteiro, vc.ValorTexto, vc.UsuarioValorId, vc.UsuarioValorNome);
    }

    /// <summary>Registra o aceite da versão atual do termo (sem salvar: quem chama salva junto com o resto).</summary>
    public static void Aceitar(AppDbContext db, Campo campo, ValorCampo vc, string origem)
    {
        var agora = DateTime.UtcNow;
        origem = string.IsNullOrWhiteSpace(origem) ? OrigemTela : origem.Trim()[..Math.Min(60, origem.Trim().Length)];
        db.ConsentimentosCampo.Add(new ConsentimentoCampo
        {
            EmpresaId = db.EmpresaIdAtual, CampoId = campo.Id, EntidadeAlvo = vc.EntidadeAlvo, RegistroId = vc.RegistroId,
            Evento = EventoConsentimento.Aceite, DataHora = agora, VersaoTermo = campo.ConsentimentoVersao, TextoTermo = campo.ConsentimentoTexto,
            Origem = origem, UsuarioId = db.UsuarioIdAtual, UsuarioNome = db.UsuarioNomeAtual,
        });
        Campos.ConversorValorCampo.Limpar(vc);
        vc.ValorBooleano = true;
        vc.ValorDataHora = agora;
        vc.ValorInteiro = campo.ConsentimentoVersao;
        vc.ValorTexto = origem;
        vc.UsuarioValorId = db.UsuarioIdAtual;
        vc.UsuarioValorNome = db.UsuarioNomeAtual;
        vc.Ativo = true;
        vc.AtualizadoEm = agora;
    }

    public async Task<ConsentimentoValor> RevogarAsync(EntidadeAlvo entidade, long registroId, long campoId, string? motivo, CancellationToken ct = default)
    {
        var campo = await AnexoCampoServico.ExigirAcessoAsync(db, entidade, registroId, campoId, TipoCampo.Consentimento, alterar: true, ct);
        var vc = await db.ValoresCampo.IgnoreQueryFilters()
            .FirstOrDefaultAsync(v => v.EmpresaId == db.EmpresaIdAtual && v.CampoId == campoId && v.EntidadeAlvo == entidade && v.RegistroId == registroId, ct);
        if (vc is not { Ativo: true, ValorBooleano: true }) throw new RegraNegocioException($"O consentimento \"{campo.Nome}\" não está aceito.");
        motivo = string.IsNullOrWhiteSpace(motivo) ? null : motivo.Trim();
        if (motivo is { Length: > 500 }) throw new RegraNegocioException("O motivo da revogação pode ter até 500 caracteres.");
        var agora = DateTime.UtcNow;
        var versao = vc.ValorInteiro ?? campo.ConsentimentoVersao;
        db.ConsentimentosCampo.Add(new ConsentimentoCampo
        {
            EmpresaId = db.EmpresaIdAtual, CampoId = campoId, EntidadeAlvo = entidade, RegistroId = registroId,
            Evento = EventoConsentimento.Revogacao, DataHora = agora, VersaoTermo = versao,
            TextoTermo = versao == campo.ConsentimentoVersao ? campo.ConsentimentoTexto : null,
            Origem = vc.ValorTexto ?? OrigemTela, UsuarioId = db.UsuarioIdAtual, UsuarioNome = db.UsuarioNomeAtual, Motivo = motivo,
        });
        vc.ValorBooleano = false;
        vc.ValorDataHora = agora;
        vc.UsuarioValorId = db.UsuarioIdAtual;
        vc.UsuarioValorNome = db.UsuarioNomeAtual;
        vc.AtualizadoEm = agora;
        await db.SaveChangesAsync(ct);
        return Ler(vc);
    }

    public async Task<List<EventoConsentimentoDto>> HistoricoAsync(EntidadeAlvo entidade, long registroId, long campoId, CancellationToken ct = default)
    {
        await AnexoCampoServico.ExigirAcessoAsync(db, entidade, registroId, campoId, TipoCampo.Consentimento, alterar: false, ct);
        var eventos = await db.ConsentimentosCampo.AsNoTracking()
            .Where(e => e.CampoId == campoId && e.EntidadeAlvo == entidade && e.RegistroId == registroId)
            .OrderByDescending(e => e.DataHora).ThenByDescending(e => e.Id).ToListAsync(ct);
        return eventos.Select(e => new EventoConsentimentoDto(e.Id, e.Evento.ToString(), e.DataHora, e.VersaoTermo, e.TextoTermo, e.Origem, e.UsuarioId, e.UsuarioNome, e.Motivo)).ToList();
    }
}
