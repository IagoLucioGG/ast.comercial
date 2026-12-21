using System.Security.Cryptography;
using AST.Comercial.Application.Dtos;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Arquivos;
using AST.Comercial.Infrastructure.Assinatura;
using AST.Comercial.Infrastructure.Data;
using AST.Comercial.Infrastructure.Email;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
namespace AST.Comercial.Application.Servicos;

/// <summary>
/// Assinatura eletrônica da proposta: envia o PDF atual ao provedor, guarda o vínculo e o status por signatário, e aplica o
/// resultado (assinaram, recusaram, cancelaram) pelo webhook ou pela consulta periódica. O webhook só diz de qual envelope é o
/// aviso (depois de conferido o HMAC); o estado sempre vem de uma consulta ao provedor, por isso repetir o aviso não muda nada.
/// </summary>
public class AssinaturaPropostaServico(AppDbContext db, IConfiguracaoAssinaturaServico configuracao, IPropostaServico propostas,
    IArmazenamentoArquivos arquivos, IProvedoresAssinatura provedores, Microsoft.Extensions.Configuration.IConfiguration config,
    ILogger<AssinaturaPropostaServico> logger) : IAssinaturaPropostaServico
{
    private const int MaximoSignatarios = 10;

    // ---------------- Consulta ----------------

    public async Task<AssinaturaPropostaDto?> ObterAsync(long propostaId, CancellationToken ct = default)
    {
        // Passa pelo filtro de empresa: proposta de outra empresa é "não encontrada".
        var origem = await db.Propostas.AsNoTracking().Where(p => p.Id == propostaId).Select(p => new { p.PessoaContatoId, p.ResponsavelId }).FirstOrDefaultAsync(ct);
        if (origem is null) return null;
        var cfg = await configuracao.ObterAsync(ct);
        var envelopes = await db.EnvelopesAssinatura.AsNoTracking().Include(e => e.Signatarios)
            .Where(e => e.PropostaId == propostaId).OrderByDescending(e => e.CriadoEm).ThenByDescending(e => e.Id).Take(10).ToListAsync(ct);
        var dtos = envelopes.Select(ParaDto).ToList();
        var contato = origem.PessoaContatoId is null ? null
            : await db.PessoasContato.AsNoTracking().Where(c => c.Id == origem.PessoaContatoId).Select(c => new { c.Nome, c.Email }).FirstOrDefaultAsync(ct);
        var responsavel = origem.ResponsavelId is null ? null
            : await db.Usuarios.AsNoTracking().Where(u => u.Id == origem.ResponsavelId).Select(u => new { u.Nome, u.Email }).FirstOrDefaultAsync(ct);
        var sugestoes = new SugestoesAssinaturaDto(
            string.IsNullOrWhiteSpace(contato?.Email) ? null : new SugestaoSignatarioDto(contato!.Nome, contato.Email!),
            string.IsNullOrWhiteSpace(responsavel?.Email) ? null : new SugestaoSignatarioDto(responsavel!.Nome, responsavel.Email));
        return new AssinaturaPropostaDto(cfg.Habilitado && cfg.TokenConfigurado, cfg.Habilitado ? cfg.Provedor : null, sugestoes, dtos.FirstOrDefault(), dtos.Skip(1).ToList());
    }

    private static EnvelopeAssinaturaDto ParaDto(EnvelopeAssinatura e) => new(e.Id, e.Provedor, e.Status.ToString(), e.CriadoEm, e.UsuarioNome,
        e.ConcluidoEm, e.MotivoRecusa, e.PdfAssinadoChave is not null, e.UltimaConsultaEm,
        e.Signatarios.OrderBy(s => s.Id).Select(s => new SignatarioAssinaturaDto(s.Id, s.Nome, s.Email, s.Papel.ToString(), s.Status.ToString(), s.AssinadoEm)).ToList());

    // ---------------- Envio ----------------

    public async Task<AssinaturaPropostaDto?> EnviarAsync(long propostaId, EnviarAssinaturaRequest pedido, CancellationToken ct = default)
    {
        var proposta = await db.Propostas.AsNoTracking().FirstOrDefaultAsync(p => p.Id == propostaId, ct);
        if (proposta is null) return null;
        var cfg = await configuracao.ResolverAsync(ct);
        if (cfg is null || !cfg.Habilitado)
            throw new RegraNegocioException("A assinatura eletrônica não está configurada. Peça a um administrador para ligá-la em Configurações > Integrações.");
        var signatarios = Signatarios(pedido.Signatarios);
        var mensagem = (pedido.Mensagem ?? "").Trim();
        if (mensagem.Length > 1000) throw new RegraNegocioException("A mensagem pode ter até 1000 caracteres.");
        if (await db.EnvelopesAssinatura.AnyAsync(e => e.PropostaId == propostaId && e.Status == StatusEnvelopeAssinatura.Aguardando, ct))
            throw new RegraNegocioException("Já existe um envio para assinatura em andamento. Cancele-o para enviar de novo.");

        // Mesmas regras do envio ao cliente (revisão atual, aprovação) e documento gerado de novo.
        var pdf = await propostas.PdfParaAssinaturaAsync(propostaId, ct);
        if (pdf is null) return null;

        var codigo = CodigoProposta.De(proposta);
        var nome = Truncar($"{codigo} - {proposta.Titulo}".Trim(' ', '-'), 200)!;
        var urlBase = config["App:UrlPublica"]?.Trim().TrimEnd('/');
        var envelope = new PedidoEnvelope(nome, pdf.NomeArquivo, pdf.Conteudo, signatarios.Select(s => new SignatarioPedido(s.Nome, s.Email)).ToList(),
            proposta.DataExpiracao, string.IsNullOrEmpty(mensagem) ? $"Segue a proposta {codigo} para assinatura." : mensagem,
            string.IsNullOrWhiteSpace(urlBase) ? null : $"{urlBase}/api/publico/assinatura/{cfg.Provedor.Nome.ToLowerInvariant()}");
        var criado = await cfg.Provedor.CriarEnvelopeAsync(cfg.Credenciais, envelope, ct);

        db.EnvelopesAssinatura.Add(new EnvelopeAssinatura
        {
            EmpresaId = proposta.EmpresaId, PropostaId = propostaId, Provedor = cfg.Provedor.Nome, EnvelopeIdExterno = criado.EnvelopeId,
            DocumentoHash = Convert.ToHexString(SHA256.HashData(pdf.Conteudo)).ToLowerInvariant(),
            UsuarioId = db.UsuarioIdAtual, UsuarioNome = Truncar(db.UsuarioAtual, 200), UltimaConsultaEm = DateTime.UtcNow,
            Signatarios = signatarios.Select(s => new SignatarioAssinatura
            {
                EmpresaId = proposta.EmpresaId, Nome = s.Nome, Email = s.Email, Papel = s.Papel,
                IdExterno = criado.SignatariosPorEmail.TryGetValue(s.Email, out var idExterno) ? Truncar(idExterno, 100) : null,
            }).ToList(),
        });
        await db.SaveChangesAsync(ct);
        return await ObterAsync(propostaId, ct);
    }

    private static List<(string Nome, string Email, PapelSignatario Papel)> Signatarios(IEnumerable<SignatarioEntradaDto>? entrada)
    {
        var lista = new List<(string, string, PapelSignatario)>();
        foreach (var s in entrada ?? [])
        {
            var email = (s.Email ?? "").Trim().ToLowerInvariant();
            if (email.Length == 0) continue;
            if (!EnvioEmailSmtp.EnderecoValido(email)) throw new RegraNegocioException($"E-mail de signatário inválido: {email}");
            if (lista.Any(x => x.Item2 == email)) continue;
            var nome = Truncar(Limpar(s.Nome), 200) ?? email.Split('@')[0];
            var papel = Enum.TryParse<PapelSignatario>(s.Papel, true, out var p) && Enum.IsDefined(p) ? p : PapelSignatario.Outro;
            lista.Add((nome, email, papel));
        }
        if (lista.Count == 0) throw new RegraNegocioException("Informe ao menos um signatário com e-mail.");
        if (lista.Count > MaximoSignatarios) throw new RegraNegocioException($"No máximo {MaximoSignatarios} signatários por envio.");
        return lista;
    }

    // ---------------- Cancelar e atualizar ----------------

    public async Task<AssinaturaPropostaDto?> CancelarAsync(long propostaId, CancellationToken ct = default)
    {
        if (!await db.Propostas.AnyAsync(p => p.Id == propostaId, ct)) return null;
        var env = await db.EnvelopesAssinatura.Include(e => e.Signatarios)
            .Where(e => e.PropostaId == propostaId && e.Status == StatusEnvelopeAssinatura.Aguardando).OrderByDescending(e => e.Id).FirstOrDefaultAsync(ct)
            ?? throw new RegraNegocioException("Não há envio para assinatura em andamento.");
        var cfg = await configuracao.ResolverAsync(ct);
        if (cfg is null || cfg.Provedor.Nome != env.Provedor)
            throw new RegraNegocioException($"As credenciais da {env.Provedor} não estão configuradas. Configure-as para cancelar o envio.");
        await cfg.Provedor.CancelarAsync(cfg.Credenciais, env.EnvelopeIdExterno, ct);
        var reivindicado = await db.EnvelopesAssinatura.Where(e => e.Id == env.Id && e.Status == StatusEnvelopeAssinatura.Aguardando)
            .ExecuteUpdateAsync(s => s.SetProperty(e => e.Status, StatusEnvelopeAssinatura.Cancelado), ct);
        if (reivindicado == 1)
        {
            env.Status = StatusEnvelopeAssinatura.Cancelado;
            MarcarPendentes(env, StatusSignatario.Cancelado);
            await db.SaveChangesAsync(ct);
        }
        return await ObterAsync(propostaId, ct);
    }

    public async Task<AssinaturaPropostaDto?> AtualizarAsync(long propostaId, CancellationToken ct = default)
    {
        if (!await db.Propostas.AnyAsync(p => p.Id == propostaId, ct)) return null;
        var id = await db.EnvelopesAssinatura.Where(e => e.PropostaId == propostaId && e.Status == StatusEnvelopeAssinatura.Aguardando)
            .OrderByDescending(e => e.Id).Select(e => (long?)e.Id).FirstOrDefaultAsync(ct);
        if (id is { } envelopeId) await SincronizarEnvelopeAsync(envelopeId, null, ct);
        return await ObterAsync(propostaId, ct);
    }

    public async Task<ArquivoAssinado?> BaixarAssinadoAsync(long propostaId, CancellationToken ct = default)
    {
        if (!await db.Propostas.AnyAsync(p => p.Id == propostaId, ct)) return null;
        var env = await db.EnvelopesAssinatura.AsNoTracking()
            .Where(e => e.PropostaId == propostaId && e.Status == StatusEnvelopeAssinatura.Concluido && e.PdfAssinadoChave != null)
            .OrderByDescending(e => e.Id).FirstOrDefaultAsync(ct);
        if (env is null) return null;
        var stream = await arquivos.AbrirAsync(env.PdfAssinadoChave!, ct);
        return stream is null ? null : new ArquivoAssinado(stream, env.PdfAssinadoNome ?? "proposta-assinada.pdf");
    }

    // ---------------- Webhook ----------------

    public async Task<ResultadoWebhookAssinatura> ProcessarWebhookAsync(string nomeProvedor, byte[] corpo, string? contentType,
        IReadOnlyDictionary<string, string> cabecalhos, CancellationToken ct = default)
    {
        var provedor = provedores.Obter(nomeProvedor);
        if (provedor is null) return ResultadoWebhookAssinatura.ProvedorDesconhecido;
        var evento = provedor.LerWebhook(corpo, contentType);
        if (evento is null || evento.EnvelopeId.Length > 100) return ResultadoWebhookAssinatura.NaoReconhecido;

        // O aviso não traz a empresa: acha pelo envelope e confere a assinatura com o segredo DESSA empresa antes de qualquer efeito.
        var alvo = await db.EnvelopesAssinatura.IgnoreQueryFilters().AsNoTracking()
            .Where(e => e.Provedor == provedor.Nome && e.EnvelopeIdExterno == evento.EnvelopeId && e.Ativo)
            .Select(e => new { e.Id, e.EmpresaId }).FirstOrDefaultAsync(ct);
        if (alvo is null) return ResultadoWebhookAssinatura.Ignorado;

        db.EmpresaIdAtual = alvo.EmpresaId;
        db.UsuarioAtual = $"Assinatura eletrônica ({provedor.Nome})";
        var cfg = await configuracao.ResolverAsync(ct);
        if (cfg is null || cfg.Provedor.Nome != provedor.Nome || !provedor.ValidarWebhook(cfg.Credenciais, cabecalhos, corpo, evento))
            return ResultadoWebhookAssinatura.AssinaturaInvalida;

        await SincronizarEnvelopeAsync(alvo.Id, evento.Motivo, ct);
        return ResultadoWebhookAssinatura.Processado;
    }

    // ---------------- Consulta periódica ----------------

    public async Task<List<(long Id, long EmpresaId)>> ListarPendentesAsync(CancellationToken ct = default)
    {
        var lista = await db.EnvelopesAssinatura.IgnoreQueryFilters().AsNoTracking().Where(e => e.Ativo && e.Status == StatusEnvelopeAssinatura.Aguardando)
            .OrderBy(e => e.UltimaConsultaEm).Take(200).Select(e => new { e.Id, e.EmpresaId }).ToListAsync(ct);
        return lista.Select(x => (x.Id, x.EmpresaId)).ToList();
    }
    public async Task<bool> SincronizarAsync(long envelopeId, long empresaId, CancellationToken ct = default)
    {
        db.EmpresaIdAtual = empresaId;
        db.UsuarioAtual = "Assinatura eletrônica (consulta periódica)";
        return await SincronizarEnvelopeAsync(envelopeId, null, ct);
    }

    /// <summary>
    /// Consulta o provedor e aplica o resultado. Idempotente: só age em envelope "Aguardando" e a mudança final é reivindicada
    /// por um UPDATE condicional dentro da transação, então avisos repetidos ou simultâneos aplicam uma vez só.
    /// Devolve true se o envelope mudou de situação.
    /// </summary>
    private async Task<bool> SincronizarEnvelopeAsync(long envelopeId, string? motivoDoAviso, CancellationToken ct)
    {
        var env = await db.EnvelopesAssinatura.Include(e => e.Signatarios).FirstOrDefaultAsync(e => e.Id == envelopeId, ct);
        if (env is null || env.Status != StatusEnvelopeAssinatura.Aguardando) return false;
        var cfg = await configuracao.ResolverAsync(ct);
        if (cfg is null || cfg.Provedor.Nome != env.Provedor)
            throw new ProvedorAssinaturaException($"As credenciais da {env.Provedor} não estão configuradas, então o envio não pode ser consultado.");

        var situacao = await cfg.Provedor.ConsultarAsync(cfg.Credenciais, env.EnvelopeIdExterno, ct);
        var agora = DateTime.UtcNow;
        env.UltimaConsultaEm = agora;
        foreach (var s in env.Signatarios.Where(s => s.Status == StatusSignatario.Aguardando))
            if (situacao.Signatarios.FirstOrDefault(x => string.Equals(x.Email, s.Email, StringComparison.OrdinalIgnoreCase)) is { Status: not StatusSignatario.Aguardando } novo)
            {
                s.Status = novo.Status;
                if (novo.Status == StatusSignatario.Assinado) s.AssinadoEm = novo.Em ?? agora;
            }

        switch (situacao.Status)
        {
            case StatusEnvelopeAssinatura.Concluido:
                return await ConcluirAsync(env, cfg, agora, ct);
            case StatusEnvelopeAssinatura.Recusado:
                return await FinalizarAsync(env, StatusEnvelopeAssinatura.Recusado, situacao.MotivoRecusa ?? motivoDoAviso, ct);
            case StatusEnvelopeAssinatura.Cancelado or StatusEnvelopeAssinatura.Expirado:
                return await FinalizarAsync(env, situacao.Status, null, ct);
            default:
                await db.SaveChangesAsync(ct);
                return false;
        }
    }

    /// <summary>Todos assinaram: guarda o PDF assinado e aceita a proposta, tudo numa transação.</summary>
    private async Task<bool> ConcluirAsync(EnvelopeAssinatura env, ProvedorConfigurado cfg, DateTime agora, CancellationToken ct)
    {
        var pdf = await cfg.Provedor.BaixarAssinadoAsync(cfg.Credenciais, env.EnvelopeIdExterno, ct);
        var chave = $"{env.EmpresaId}/{Guid.NewGuid():N}";
        using (var ms = new MemoryStream(pdf)) await arquivos.SalvarAsync(chave, ms, ct);
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var reivindicado = await db.EnvelopesAssinatura.Where(e => e.Id == env.Id && e.Status == StatusEnvelopeAssinatura.Aguardando)
                .ExecuteUpdateAsync(s => s.SetProperty(e => e.Status, StatusEnvelopeAssinatura.Concluido), ct);
            if (reivindicado == 0)
            {
                await tx.RollbackAsync(ct);
                await arquivos.ExcluirAsync(chave, CancellationToken.None);
                return false;
            }
            env.Status = StatusEnvelopeAssinatura.Concluido;
            env.ConcluidoEm = agora;
            env.PdfAssinadoChave = chave;
            env.PdfAssinadoNome = await NomeDoPdfAssinadoAsync(env, ct);
            foreach (var s in env.Signatarios.Where(s => s.Status == StatusSignatario.Aguardando)) (s.Status, s.AssinadoEm) = (StatusSignatario.Assinado, agora);
            var nomes = string.Join(", ", env.Signatarios.OrderBy(s => s.Papel == PapelSignatario.Responsavel).ThenBy(s => s.Id).Select(s => s.Nome));
            var primeiro = env.Signatarios.OrderBy(s => s.Papel == PapelSignatario.Responsavel).ThenBy(s => s.Id).FirstOrDefault();
            // A resposta grava o envelope junto (mesmo SaveChanges). Proposta já respondida pelo link: o envelope conclui mesmo assim.
            await propostas.RegistrarRespostaExternaAsync(env.PropostaId, true, nomes, primeiro?.Email, null, $"Assinatura eletrônica ({env.Provedor})", env.DocumentoHash, ct);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return true;
        }
        catch
        {
            await arquivos.ExcluirAsync(chave, CancellationToken.None);
            throw;
        }
    }

    /// <summary>Recusado, cancelado ou expirado no provedor. A recusa também recusa a proposta, com o motivo.</summary>
    private async Task<bool> FinalizarAsync(EnvelopeAssinatura env, StatusEnvelopeAssinatura novo, string? motivo, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var reivindicado = await db.EnvelopesAssinatura.Where(e => e.Id == env.Id && e.Status == StatusEnvelopeAssinatura.Aguardando)
            .ExecuteUpdateAsync(s => s.SetProperty(e => e.Status, novo), ct);
        if (reivindicado == 0)
        {
            await tx.RollbackAsync(ct);
            return false;
        }
        env.Status = novo;
        MarcarPendentes(env, novo switch { StatusEnvelopeAssinatura.Expirado => StatusSignatario.Expirado, _ => StatusSignatario.Cancelado });
        if (novo == StatusEnvelopeAssinatura.Recusado)
        {
            motivo = Truncar(Limpar(motivo), 900);
            env.MotivoRecusa = motivo ?? "Sem motivo informado.";
            if (!env.Signatarios.Any(s => s.Status == StatusSignatario.Recusado) && env.Signatarios.FirstOrDefault(s => s.Status == StatusSignatario.Cancelado) is { } primeiro)
                primeiro.Status = StatusSignatario.Recusado;
            await propostas.RegistrarRespostaExternaAsync(env.PropostaId, false, null, null,
                $"Recusada na assinatura eletrônica ({env.Provedor}): {env.MotivoRecusa}", $"Assinatura eletrônica ({env.Provedor})", null, ct);
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        logger.LogInformation("Assinatura {Envelope} da proposta {Proposta} ficou {Status}", env.Id, env.PropostaId, novo);
        return true;
    }

    private static void MarcarPendentes(EnvelopeAssinatura env, StatusSignatario status)
    {
        foreach (var s in env.Signatarios.Where(s => s.Status == StatusSignatario.Aguardando)) s.Status = status;
    }

    private async Task<string> NomeDoPdfAssinadoAsync(EnvelopeAssinatura env, CancellationToken ct)
    {
        var p = await db.Propostas.AsNoTracking().FirstOrDefaultAsync(x => x.Id == env.PropostaId, ct);
        var nome = p is null ? "proposta.pdf" : PropostaServico.NomeArquivo(p);
        return Truncar(nome.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ? nome[..^4] + " (assinada).pdf" : nome + " (assinada).pdf", 200)!;
    }

    private static string? Truncar(string? s, int max) => s is null || s.Length <= max ? s : s[..max];

    private static string? Limpar(string? s)
    {
        if (s is null) return null;
        var limpo = new string(s.Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim();
        return limpo.Length == 0 ? null : limpo;
    }
}
