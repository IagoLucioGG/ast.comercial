using System.Net;
using AST.Comercial.Application.Documentos;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Email;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Servicos;

/// <summary>
/// E-mails da aprovação: avisa os aprovadores do nível (ao pedir e ao passar de nível) e, se a regra pedir, quem solicitou
/// (ao aprovar ou rejeitar). Falha de e-mail nunca atrapalha o pedido ou a decisão: vai só para o log.
/// </summary>
public partial class FluxoAprovacaoServico
{
    private sealed record ResumoRegistro(string Tipo, string Rotulo, string? Cliente, string? Valor);

    /// <summary>Mensagem da regra com as variáveis do registro trocadas pelos valores; nulo se a regra não tem mensagem.</summary>
    private async Task<string?> MensagemDaRegraAsync(FluxoAprovacao fluxo, EntidadeAlvo alvo, long registroId, CancellationToken ct)
    {
        var modelo = fluxo.Mensagem?.Trim();
        if (string.IsNullOrEmpty(modelo)) return null;
        if (!modelo.Contains('$')) return modelo;
        var dados = await CarregadorDadosDocumento.CarregarRegistroAsync(db, alvo, registroId, ct);
        var texto = ModeloMensagem.Texto(modelo, dados);
        return texto.Length == 0 ? null : texto;
    }

    private async Task NotificarAprovadoresAsync(SolicitacaoAprovacao sol, CancellationToken ct)
    {
        try
        {
            if (!email.Configurado) return;
            var fluxos = await CarregarFluxosAsync([sol.FluxoAprovacaoId], ct);
            if (!fluxos.TryGetValue(sol.FluxoAprovacaoId, out var fluxo) || !fluxo.NotificarAprovadores) return;
            var nivel = fluxo.Niveis.FirstOrDefault(n => n.Nivel == sol.NivelAtual);
            if (nivel is null) return;

            var destinos = await EmailsDosAprovadoresAsync(nivel, sol.SolicitadoPorId, ct);
            if (destinos.Count == 0) return;

            var resumo = await ResumoAsync(sol, ct);
            var quem = await NomeDoUsuarioAsync(sol.SolicitadoPorId, ct) ?? "O sistema";
            var mensagemRegra = await MensagemDaRegraAsync(fluxo, sol.EntidadeAlvo, sol.RegistroId, ct);
            var link = LinkAprovacoes();
            var assunto = Limitar($"Aprovação pendente: {resumo.Rotulo}", 200);

            foreach (var (nome, endereco) in destinos)
            {
                var linhas = new List<string>
                {
                    $"Olá, {nome}.",
                    $"{quem} pediu a aprovação de {resumo.Tipo} {resumo.Rotulo} (regra \"{fluxo.Nome}\", nível {sol.NivelAtual} de {fluxo.Niveis.Count}).",
                };
                AdicionarDetalhes(linhas, resumo);
                if (!string.IsNullOrWhiteSpace(sol.Observacao)) linhas.Add($"Observação de quem pediu: {sol.Observacao}");
                if (mensagemRegra is not null) linhas.Add(mensagemRegra);
                try { await EnviarAsync(endereco, assunto, linhas, link, "Abrir as aprovações", ct); }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogWarning(ex, "Não foi possível avisar {Nome} por e-mail (solicitação {Solicitacao})", nome, sol.Id);
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Não foi possível avisar por e-mail os aprovadores da solicitação {Solicitacao}", sol.Id);
        }
    }

    private async Task NotificarSolicitanteAsync(SolicitacaoAprovacao sol, bool aprovou, string? comentario, CancellationToken ct)
    {
        try
        {
            if (!email.Configurado || sol.SolicitadoPorId is not { } solicitanteId || solicitanteId == db.UsuarioIdAtual) return;
            var fluxos = await CarregarFluxosAsync([sol.FluxoAprovacaoId], ct);
            if (!fluxos.TryGetValue(sol.FluxoAprovacaoId, out var fluxo) || !fluxo.NotificarSolicitante) return;

            var t = db.EmpresaIdAtual;
            var solicitante = await db.Usuarios.IgnoreQueryFilters().AsNoTracking()
                .Where(u => u.Id == solicitanteId && u.EmpresaId == t && u.Ativo && u.Tipo == TipoUsuario.Normal)
                .Select(u => new { u.Nome, u.Email }).FirstOrDefaultAsync(ct);
            if (solicitante is null || !EnvioEmailSmtp.EnderecoValido(solicitante.Email)) return;

            var resumo = await ResumoAsync(sol, ct);
            var decisor = db.UsuarioNomeAtual ?? "Um aprovador";
            var situacao = aprovou ? "aprovada" : "rejeitada";
            var linhas = new List<string>
            {
                $"Olá, {solicitante.Nome}.",
                $"A aprovação de {resumo.Tipo} {resumo.Rotulo} foi {situacao} por {decisor} (regra \"{fluxo.Nome}\").",
            };
            if (!string.IsNullOrWhiteSpace(comentario)) linhas.Add($"Comentário: {comentario}");
            await EnviarAsync(solicitante.Email, Limitar($"Aprovação {situacao}: {resumo.Rotulo}", 200), linhas, LinkAprovacoes(), "Abrir as aprovações", ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Não foi possível avisar por e-mail quem pediu a solicitação {Solicitacao}", sol.Id);
        }
    }

    /// <summary>Usuários ativos do nível marcados para receber o aviso (por nome ou por perfil), sem quem pediu.</summary>
    private async Task<List<(string Nome, string Email)>> EmailsDosAprovadoresAsync(NivelAprovacao nivel, long? exceto, CancellationToken ct)
    {
        var t = db.EmpresaIdAtual;
        var ids = nivel.Aprovadores.Where(a => a.Notificar && a.UsuarioId != null).Select(a => a.UsuarioId!.Value).ToList();
        var perfis = nivel.Aprovadores.Where(a => a.Notificar && a.UsuarioId == null && a.Perfil != null).Select(a => a.Perfil!.Value).ToList();
        if (ids.Count == 0 && perfis.Count == 0) return [];
        var usuarios = await db.Usuarios.IgnoreQueryFilters().AsNoTracking()
            .Where(u => u.EmpresaId == t && u.Ativo && u.Tipo == TipoUsuario.Normal && (ids.Contains(u.Id) || perfis.Contains(u.Perfil)))
            .OrderBy(u => u.Nome).Select(u => new { u.Id, u.Nome, u.Email }).ToListAsync(ct);
        return usuarios.Where(u => u.Id != exceto && EnvioEmailSmtp.EnderecoValido(u.Email)).Select(u => (u.Nome, u.Email)).Take(50).ToList();
    }

    private async Task<ResumoRegistro> ResumoAsync(SolicitacaoAprovacao sol, CancellationToken ct)
    {
        var t = db.EmpresaIdAtual;
        if (sol.EntidadeAlvo == EntidadeAlvo.Negocio)
        {
            var n = await db.Negocios.IgnoreQueryFilters().AsNoTracking().Where(x => x.Id == sol.RegistroId && x.EmpresaId == t)
                .Select(x => new { x.Titulo, x.Valor, x.MoedaId, Cliente = x.Cliente.Nome }).FirstOrDefaultAsync(ct);
            return new("o negócio", n?.Titulo ?? $"#{sol.RegistroId}", n?.Cliente, await ValorAsync(n?.Valor, n?.MoedaId, ct));
        }
        var p = await db.Propostas.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(x => x.Id == sol.RegistroId && x.EmpresaId == t, ct);
        if (p is null) return new("a proposta", $"#{sol.RegistroId}", null, null);
        var cliente = p.ClienteId is { } cid
            ? await db.Clientes.IgnoreQueryFilters().AsNoTracking().Where(c => c.Id == cid && c.EmpresaId == t).Select(c => c.Nome).FirstOrDefaultAsync(ct) : null;
        var rotulo = string.IsNullOrWhiteSpace(p.Titulo) ? CodigoProposta.De(p) : $"{CodigoProposta.De(p)} - {p.Titulo}";
        return new("a proposta", rotulo, cliente, await ValorAsync(p.Valor, p.MoedaId, ct));
    }

    private async Task<string?> ValorAsync(decimal? valor, long? moedaId, CancellationToken ct)
    {
        if (valor is null) return null;
        var simbolo = moedaId is { } mid
            ? await db.Moedas.IgnoreQueryFilters().AsNoTracking().Where(m => m.Id == mid).Select(m => m.Simbolo).FirstOrDefaultAsync(ct) : null;
        return FormatadorDocumento.Moeda(valor.Value, simbolo ?? "R$");
    }

    private Task<string?> NomeDoUsuarioAsync(long? usuarioId, CancellationToken ct)
    {
        if (usuarioId is not { } id) return Task.FromResult<string?>(null);
        var t = db.EmpresaIdAtual;
        return db.Usuarios.IgnoreQueryFilters().AsNoTracking().Where(u => u.Id == id && u.EmpresaId == t).Select(u => (string?)u.Nome).FirstOrDefaultAsync(ct);
    }

    private static void AdicionarDetalhes(List<string> linhas, ResumoRegistro r)
    {
        if (!string.IsNullOrWhiteSpace(r.Cliente)) linhas.Add($"Cliente: {r.Cliente}");
        if (!string.IsNullOrWhiteSpace(r.Valor)) linhas.Add($"Valor: {r.Valor}");
    }

    /// <summary>Tela de Aprovações: <c>App:UrlPublica</c> + /aprovacoes (sem o endereço configurado, o e-mail vai sem link).</summary>
    private string? LinkAprovacoes()
    {
        var configurada = configuracao["App:UrlPublica"];
        if (!Uri.TryCreate(configurada?.Trim(), UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)) return null;
        return $"{uri.GetLeftPart(UriPartial.Authority)}/aprovacoes";
    }

    private static string Limitar(string s, int max) => s.Length <= max ? s : s[..max];

    /// <summary>Um parágrafo por linha; todo texto vindo do registro ou de usuários é escapado.</summary>
    private async Task EnviarAsync(string para, string assunto, List<string> linhas, string? link, string textoLink, CancellationToken ct)
    {
        var html = string.Concat(linhas.Select(l => $"<p>{WebUtility.HtmlEncode(l).Replace("\n", "<br>")}</p>"));
        if (link is not null) html += $"<p><a href=\"{WebUtility.HtmlEncode(link)}\">{WebUtility.HtmlEncode(textoLink)}</a></p>";
        var texto = string.Join("\n\n", linhas) + (link is null ? "" : $"\n\n{textoLink}: {link}");
        var corpo = $"<div style=\"font-family:Arial,Helvetica,sans-serif;font-size:14px;color:#222;line-height:1.5\">{html}</div>";
        await email.EnviarAsync(new MensagemEmail([para], [], assunto.Replace('\r', ' ').Replace('\n', ' '), corpo, texto, null, null, [], db.EmpresaIdAtual, "Aprovacao"), ct);
    }
}
