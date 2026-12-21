using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Ast;

public record MensagemHistoricoDto(string Papel, string Texto);
public record PerguntaAstDto(string? Pergunta, List<MensagemHistoricoDto>? Historico);
public record RespostaAstDto(string Resposta, IReadOnlyList<ReferenciaAst> Referencias, IReadOnlyList<string> FerramentasUsadas);
public record StatusAstDto(bool Habilitado, bool Configurado, string? Modelo);
public record ConfiguracaoIaDto(bool Habilitado, string UrlBase, string Modelo, int MaxTokensResposta, bool TemChave, string? FinalChave);
public record SalvarConfiguracaoIaDto(bool Habilitado, string? UrlBase, string? Modelo, int? MaxTokensResposta, string? ChaveApi, bool? RemoverChave);

public interface IAssistenteAst
{
    Task<StatusAstDto> StatusAsync(CancellationToken ct = default);
    Task<ConfiguracaoIaDto> ObterConfiguracaoAsync(CancellationToken ct = default);
    Task<ConfiguracaoIaDto> SalvarConfiguracaoAsync(SalvarConfiguracaoIaDto dto, CancellationToken ct = default);
    Task<RespostaAstDto> PerguntarAsync(PerguntaAstDto dto, CancellationToken ct = default);
    Task<string> TestarAsync(CancellationToken ct = default);
}

/// <summary>
/// O Ast: recebe a pergunta, conversa com o modelo configurado e executa as ferramentas de consulta
/// pedidas por ele, até ter uma resposta final. Só lê dados; nunca altera nada.
/// </summary>
public class AssistenteAst(AppDbContext db, IClienteLlm llm, IIndicadoresNegocioServico indicadores, IFusoHorarioServico fusoHorario) : IAssistenteAst
{
    public const int MaxRodadas = 6;
    public const int MaxChamadasPorRodada = 8;
    public const int MaxPergunta = 2000;
    public const int MaxHistorico = 12;

    public async Task<StatusAstDto> StatusAsync(CancellationToken ct = default)
    {
        var c = await db.ConfiguracoesIa.AsNoTracking().FirstOrDefaultAsync(ct);
        return new StatusAstDto(c?.Habilitado == true, c is not null && Configurada(c), c?.Habilitado == true ? c.Modelo : null);
    }

    public async Task<ConfiguracaoIaDto> ObterConfiguracaoAsync(CancellationToken ct = default)
        => ParaDto(await db.ConfiguracoesIa.AsNoTracking().FirstOrDefaultAsync(ct) ?? new ConfiguracaoIa());

    public async Task<ConfiguracaoIaDto> SalvarConfiguracaoAsync(SalvarConfiguracaoIaDto dto, CancellationToken ct = default)
    {
        var c = await db.ConfiguracoesIa.FirstOrDefaultAsync(ct);
        if (c is null)
        {
            c = new ConfiguracaoIa { EmpresaId = db.EmpresaIdAtual };
            db.ConfiguracoesIa.Add(c);
        }

        var url = (dto.UrlBase ?? c.UrlBase).Trim().TrimEnd('/');
        if (url.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)) url = url[..^"/chat/completions".Length];
        ValidarUrl(url);
        var modelo = (dto.Modelo ?? c.Modelo).Trim();
        if (modelo.Length is 0 or > 100) throw new RegraNegocioException("Informe o modelo (até 100 caracteres).");
        var maxTokens = dto.MaxTokensResposta ?? c.MaxTokensResposta;
        if (maxTokens is < 100 or > 8000) throw new RegraNegocioException("O limite de tokens por resposta deve ficar entre 100 e 8000.");

        c.UrlBase = url;
        c.Modelo = modelo;
        c.MaxTokensResposta = maxTokens;
        if (dto.RemoverChave == true) c.ChaveApi = null;
        else if (!string.IsNullOrWhiteSpace(dto.ChaveApi))
        {
            var chave = dto.ChaveApi.Trim();
            if (chave.Length > 500) throw new RegraNegocioException("A chave da API pode ter até 500 caracteres.");
            c.ChaveApi = chave;
        }
        c.Habilitado = dto.Habilitado;
        if (c.Habilitado && !Configurada(c))
            throw new RegraNegocioException("Informe a chave da API para habilitar o Ast.");

        await db.SaveChangesAsync(ct);
        return ParaDto(c);
    }

    public async Task<string> TestarAsync(CancellationToken ct = default)
    {
        var conexao = await ConexaoAsync(exigirHabilitado: false, ct);
        var r = await llm.ConversarAsync(conexao,
            [MensagemLlm.Sistema("Responda apenas com a palavra: ok"), MensagemLlm.Usuario("teste de conexão")], [], ct);
        return string.IsNullOrWhiteSpace(r.Texto) ? "O provedor respondeu, mas sem texto." : r.Texto.Trim();
    }

    public async Task<RespostaAstDto> PerguntarAsync(PerguntaAstDto dto, CancellationToken ct = default)
    {
        var pergunta = dto.Pergunta?.Trim() ?? "";
        if (pergunta.Length == 0) throw new RegraNegocioException("Escreva a pergunta para o Ast.");
        if (pergunta.Length > MaxPergunta) throw new RegraNegocioException($"A pergunta pode ter até {MaxPergunta} caracteres.");

        var conexao = await ConexaoAsync(exigirHabilitado: true, ct);
        var mensagens = new List<MensagemLlm> { MensagemLlm.Sistema(await PromptSistemaAsync(ct)) };
        foreach (var h in (dto.Historico ?? []).TakeLast(MaxHistorico))
        {
            var texto = h.Texto?.Trim();
            if (string.IsNullOrEmpty(texto)) continue;
            if (texto.Length > 4000) texto = texto[..4000];
            if (h.Papel == "user") mensagens.Add(MensagemLlm.Usuario(texto));
            else if (h.Papel == "assistant") mensagens.Add(MensagemLlm.Assistente(texto));
        }
        mensagens.Add(MensagemLlm.Usuario(pergunta));

        var ferramentas = new FerramentasAst(db, indicadores, await fusoHorario.AtualAsync(ct));
        var usadas = new List<string>();
        for (var rodada = 0; rodada < MaxRodadas; rodada++)
        {
            var r = await llm.ConversarAsync(conexao, mensagens, FerramentasAst.Definicoes, ct);
            if (r.Chamadas.Count == 0)
                return new RespostaAstDto(TextoFinal(r.Texto), ferramentas.Referencias, usadas);

            mensagens.Add(MensagemLlm.Assistente(r.Texto, r.Chamadas));
            for (var i = 0; i < r.Chamadas.Count; i++)
            {
                var chamada = r.Chamadas[i];
                // Toda chamada precisa de resposta (exigência da API); acima do limite, responde com erro.
                var resultado = i < MaxChamadasPorRodada
                    ? await ferramentas.ExecutarAsync(chamada, ct)
                    : FerramentasAst.Serializar(new { erro = "Limite de consultas por etapa atingido." });
                usadas.Add(chamada.Nome);
                mensagens.Add(MensagemLlm.Ferramenta(chamada.Id, resultado));
            }
        }

        // Muitas rodadas: pede a resposta final sem oferecer mais ferramentas.
        var final = await llm.ConversarAsync(conexao, mensagens, [], ct);
        return new RespostaAstDto(TextoFinal(final.Texto), ferramentas.Referencias, usadas);
    }

    // ------------------------------------------------------------------ apoio

    private static string TextoFinal(string? texto)
        => string.IsNullOrWhiteSpace(texto) ? "Não consegui montar uma resposta. Tente reformular a pergunta." : texto.Trim();

    private async Task<ConexaoLlm> ConexaoAsync(bool exigirHabilitado, CancellationToken ct)
    {
        var c = await db.ConfiguracoesIa.AsNoTracking().FirstOrDefaultAsync(ct);
        if (c is null || !Configurada(c))
            throw new RegraNegocioException("O Ast ainda não está configurado. Um administrador pode configurar em Administração → Ast (IA).");
        if (exigirHabilitado && !c.Habilitado)
            throw new RegraNegocioException("O Ast está desligado nesta empresa. Um administrador pode ligar em Administração → Ast (IA).");
        return new ConexaoLlm(c.UrlBase, c.Modelo, c.ChaveApi ?? "", c.MaxTokensResposta);
    }

    /// <summary>Com chave; sem chave só vale para servidor local (ex.: Ollama).</summary>
    public static bool Configurada(ConfiguracaoIa c)
        => !string.IsNullOrWhiteSpace(c.ChaveApi)
           || (Uri.TryCreate(c.UrlBase, UriKind.Absolute, out var u) && u.IsLoopback);

    public static void ValidarUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u)
            || !(u.Scheme == Uri.UriSchemeHttps || (u.Scheme == Uri.UriSchemeHttp && u.IsLoopback))
            || !string.IsNullOrEmpty(u.UserInfo) || url.Length > 300)
            throw new RegraNegocioException("A URL da API precisa começar com https:// (http:// só para servidor local, como o Ollama).");
    }

    private static ConfiguracaoIaDto ParaDto(ConfiguracaoIa c)
    {
        var tem = !string.IsNullOrWhiteSpace(c.ChaveApi);
        return new ConfiguracaoIaDto(c.Habilitado, c.UrlBase, c.Modelo, c.MaxTokensResposta, tem,
            tem && c.ChaveApi!.Length >= 8 ? "…" + c.ChaveApi[^4..] : null);
    }

    private async Task<string> PromptSistemaAsync(CancellationToken ct)
    {
        var fuso = await fusoHorario.AtualAsync(ct);
        var agora = ContextoAst.AgoraLocal(fuso);
        var nomeFuso = Infrastructure.Fusos.FusoHorarioEmpresa.Descricao(fuso);
        var nome = db.UsuarioNomeAtual ?? "usuário";
        var perfil = db.PerfilAtual?.ToString() ?? "Usuário";
        var empresa = await db.Empresas.AsNoTracking().Where(e => e.Id == db.EmpresaIdAtual).Select(e => e.Nome).FirstOrDefaultAsync(ct);
        return $"""
            Você é o Ast, o copiloto de vendas do AST Comercial, um CRM.
            Empresa: {empresa ?? "-"}. Usuário: {nome} (perfil {perfil}).
            Agora: {agora.ToString("dddd, dd/MM/yyyy HH:mm", ContextoAst.PtBr)} ({nomeFuso}).

            Regras:
            - Responda em português do Brasil, curto e direto, como um colega de vendas experiente. Use listas quando ajudar.
            - Para qualquer dado do sistema, use as ferramentas. Nunca invente negócios, clientes, valores, datas ou nomes.
            - Se as ferramentas não trouxerem o dado, diga que não encontrou. Você só enxerga o que este usuário tem permissão de ver.
            - "Meus negócios" é o padrão (responsavel = "eu"). Use "equipe" ou "todos" só quando o usuário pedir.
            - Cite negócios pelo título e número, ex.: "Pacote corporativo (#12)". Valores no formato R$ 1.234,56.
            - Para dizer por que um negócio está em risco, use os motivos de saúde que a ferramenta devolve.
            - Ao sugerir prioridades, explique em uma frase o porquê (valor, prazo, saúde, próxima atividade).
            - Você só consulta. Se pedirem para alterar algo, explique onde fazer isso no sistema.
            """;
    }
}
