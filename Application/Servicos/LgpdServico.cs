using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AST.Comercial.Application.Campos;
using AST.Comercial.Domain.Autorizacao;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Arquivos;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Servicos;

public sealed record CampoExportado(string Campo, string Chave, string Origem, string Tipo, object? Valor);
public sealed record ConsentimentoExportado(string Campo, string Evento, DateTime DataHora, int VersaoTermo, string? TextoTermo, string Origem, string? Usuario, string? Motivo);
public sealed record AlteracaoExportada(DateTime DataHora, string? Usuario, string Acao, string Campo, string? Antes, string? Depois);
public sealed record ExportacaoLgpd(DateTime GeradoEm, string? GeradoPor, string Entidade, long RegistroId,
    List<CampoExportado> Campos, List<ConsentimentoExportado> Consentimentos, List<AlteracaoExportada> Historico);
public sealed record ResultadoAnonimizacao(string Entidade, long RegistroId, int CamposAnonimizados, int ArquivosApagados, DateTime Em);

public interface ILgpdServico
{
    /// <summary>Dados pessoais do cliente PF ou contato: campos marcados, consentimentos e histórico de alterações desses campos. Só administrador.</summary>
    Task<ExportacaoLgpd> ExportarAsync(EntidadeAlvo entidade, long registroId, CancellationToken ct = default);
    /// <summary>
    /// Troca os valores dos campos marcados por um marcador fixo, apaga anexos e assinaturas marcados e limpa os valores antigos do histórico.
    /// Irreversível. <paramref name="confirmacao"/> precisa ser o nome atual do registro. Só administrador.
    /// </summary>
    Task<ResultadoAnonimizacao> AnonimizarAsync(EntidadeAlvo entidade, long registroId, string? confirmacao, CancellationToken ct = default);
}

/// <summary>
/// Dado pessoal (LGPD) de cliente pessoa física e de contato. "Pessoa física" = cliente sem CNPJ (documento diferente de 14 dígitos).
/// Os campos entram pela marca <see cref="Campo.DadoPessoal"/>, tanto os do sistema (propriedades de texto da entidade) quanto os personalizados.
/// Consentimentos nunca são anonimizados: são a prova do aceite e entram sempre na exportação.
/// </summary>
public class LgpdServico(AppDbContext db, IArmazenamentoArquivos armazenamento) : ILgpdServico
{
    public const string Marcador = MascaraAuditoria.Marcador;

    private static readonly string[] ColunasDoValor =
        ["ValorTexto", "ValorTextoGrande", "ValorInteiro", "ValorDecimal", "ValorDataHora", "ValorBooleano", "OpcaoValorNome", "ReferenciaValorId"];

    // ------------------------------------------------------------------ comum

    private void ExigirAdministrador()
    {
        if (db.PerfilAtual != PerfilUsuario.Administrador)
            throw new AcessoNegadoException("Só o administrador exporta ou anonimiza dados pessoais.");
    }

    private sealed record Alvo(EntidadeBase Registro, string Nome);

    private async Task<Alvo> CarregarAsync(EntidadeAlvo entidade, long id, CancellationToken ct)
    {
        var empresa = db.EmpresaIdAtual;
        if (entidade == EntidadeAlvo.Cliente)
        {
            var c = await db.Clientes.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == id && x.EmpresaId == empresa, ct)
                ?? throw new KeyNotFoundException($"Cliente {id} não encontrado.");
            if ((c.Documento ?? "").Count(char.IsDigit) == 14)
                throw new RegraNegocioException("Exportar e anonimizar valem para cliente pessoa física (sem CNPJ) e para contatos.");
            return new Alvo(c, c.Nome);
        }
        if (entidade == EntidadeAlvo.PessoaContato)
        {
            var p = await db.PessoasContato.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == id && x.EmpresaId == empresa, ct)
                ?? throw new KeyNotFoundException($"Contato {id} não encontrado.");
            return new Alvo(p, p.Nome);
        }
        throw new RegraNegocioException("Exportar e anonimizar valem para cliente pessoa física e contato.");
    }

    /// <summary>Campos marcados (inclusive de campo já excluído, cujo valor ainda pode estar guardado).</summary>
    private Task<List<Campo>> MarcadosAsync(EntidadeAlvo entidade, CancellationToken ct)
        => db.Campos.IgnoreQueryFilters().AsNoTracking()
            .Where(c => c.EmpresaId == db.EmpresaIdAtual && c.EntidadeAlvo == entidade && c.DadoPessoal)
            .OrderBy(c => c.Ordem).ThenBy(c => c.Id).ToListAsync(ct);

    /// <summary>Propriedade de texto da entidade que o campo do sistema representa (nula se não houver).</summary>
    private static PropertyInfo? PropriedadeNativa(Campo c, Type tipo)
        => tipo.GetProperty(c.ObterApelido(), BindingFlags.Public | BindingFlags.Instance);

    // ------------------------------------------------------------------ exportar

    public async Task<ExportacaoLgpd> ExportarAsync(EntidadeAlvo entidade, long registroId, CancellationToken ct = default)
    {
        ExigirAdministrador();
        var alvo = await CarregarAsync(entidade, registroId, ct);
        var tipo = alvo.Registro.GetType();
        var marcados = await MarcadosAsync(entidade, ct);

        var valores = await db.ValoresCampo.IgnoreQueryFilters().AsNoTracking()
            .Where(v => v.EmpresaId == db.EmpresaIdAtual && v.EntidadeAlvo == entidade && v.RegistroId == registroId && v.Ativo).ToListAsync(ct);
        var campos = new List<CampoExportado>();
        foreach (var c in marcados)
        {
            if (c.Nativo)
            {
                if (PropriedadeNativa(c, tipo) is { } p) campos.Add(new CampoExportado(c.Nome, c.Chave, "sistema", c.Tipo.ToString(), Simples(p.GetValue(alvo.Registro))));
                continue;
            }
            var vc = valores.FirstOrDefault(v => v.CampoId == c.Id);
            if (vc is null && !c.Ativo) continue; // campo excluído sem valor neste registro: nada a exportar
            campos.Add(new CampoExportado(c.Nome, c.Chave, "personalizado", c.Tipo.ToString(), vc is null ? null : await ValorExportadoAsync(c, vc, ct)));
        }

        // Consentimentos: todos os campos do cadastro, marcados ou não.
        var nomesCampos = await db.Campos.IgnoreQueryFilters().AsNoTracking()
            .Where(c => c.EmpresaId == db.EmpresaIdAtual && c.EntidadeAlvo == entidade && c.Tipo == TipoCampo.Consentimento)
            .ToDictionaryAsync(c => c.Id, c => c.Nome, ct);
        var eventos = await db.ConsentimentosCampo.IgnoreQueryFilters().AsNoTracking()
            .Where(e => e.EmpresaId == db.EmpresaIdAtual && e.EntidadeAlvo == entidade && e.RegistroId == registroId)
            .OrderBy(e => e.DataHora).ThenBy(e => e.Id).ToListAsync(ct);
        var consentimentos = eventos.Select(e => new ConsentimentoExportado(nomesCampos.GetValueOrDefault(e.CampoId, $"#{e.CampoId}"), e.Evento.ToString(),
            e.DataHora, e.VersaoTermo, e.TextoTermo, e.Origem, e.UsuarioNome, e.Motivo)).ToList();

        return new ExportacaoLgpd(DateTime.UtcNow, db.UsuarioNomeAtual, entidade.ToString(), registroId, campos, consentimentos,
            await HistoricoAsync(entidade, registroId, marcados, ct));
    }

    private async Task<object?> ValorExportadoAsync(Campo c, ValorCampo v, CancellationToken ct)
    {
        switch (c.Tipo)
        {
            case TipoCampo.Referencia when c.EntidadeReferencia is { } alvo && v.ReferenciaValorId is { } rid:
                var nomes = await ReferenciasCampo.NomesAsync(db, alvo, [rid], ct);
                return new { id = rid, nome = nomes.GetValueOrDefault(rid) };
            case TipoCampo.Anexo:
                return ConversorValorCampo.LerRotulos(v);
            case TipoCampo.Assinatura:
                return new { assinadaEm = v.ValorDataHora, por = v.UsuarioValorNome, imagem = "não incluída na exportação" };
            case TipoCampo.Consentimento:
                return new { aceito = v.ValorBooleano, em = v.ValorDataHora, versao = v.ValorInteiro, origem = v.ValorTexto, por = v.UsuarioValorNome };
            default:
                return Simples(Infrastructure.Formulas.MontadorContextoFormula.ValorParaFormula(c, v));
        }
    }

    private static object? Simples(object? valor) => valor switch
    {
        DateTime d => d.ToString("o", CultureInfo.InvariantCulture),
        Enum e => e.ToString(),
        _ => valor,
    };

    /// <summary>Mudanças dos campos marcados ao longo do tempo, lidas dos retratos "depois" da auditoria (só o que mudou entre um e outro).</summary>
    private async Task<List<AlteracaoExportada>> HistoricoAsync(EntidadeAlvo entidade, long registroId, List<Campo> marcados, CancellationToken ct)
    {
        var nativos = marcados.Where(c => c.Nativo).ToDictionary(c => c.ObterApelido(), c => c.Nome);
        var personalizados = marcados.Where(c => !c.Nativo).ToDictionary(c => c.Chave, c => c.Nome);
        if (nativos.Count + personalizados.Count == 0) return [];
        var linhas = await db.RegistrosAlteracao.AsNoTracking()
            .Where(r => r.EmpresaId == db.EmpresaIdAtual && r.EntidadeAlvo == entidade && r.RegistroId == registroId && r.DadosDepois != null)
            .OrderBy(r => r.DataHora).ThenBy(r => r.Id).ToListAsync(ct);
        var ultimo = new Dictionary<string, string?>();
        var saida = new List<AlteracaoExportada>();
        foreach (var r in linhas)
        {
            JsonNode? raiz;
            try { raiz = JsonNode.Parse(r.DadosDepois!); } catch (JsonException) { continue; }
            var vistos = new Dictionary<string, (string Nome, string? Valor)>();
            void Nativos(JsonObject o)
            {
                foreach (var (apelido, nome) in nativos)
                    if (o.ContainsKey(apelido)) vistos["n:" + apelido] = (nome, Texto(o[apelido]));
            }
            void Relacionado(JsonNode? item)
            {
                if (item is not JsonObject o || o["CampoChave"]?.GetValue<string>() is not { } chave || !personalizados.TryGetValue(chave, out var nome)) return;
                string? valor = null;
                foreach (var coluna in ColunasDoValor)
                    if (o[coluna] is { } n && Texto(n) is { } t) { valor = t; break; }
                vistos["c:" + chave] = (nome, valor);
            }
            switch (raiz)
            {
                case JsonObject o when o["Entidade"] is JsonObject e && o["Relacionados"] is JsonArray rel:
                    Nativos(e);
                    foreach (var item in rel) Relacionado(item);
                    break;
                case JsonObject o when o.ContainsKey("CampoChave"): Relacionado(o); break;
                case JsonObject o: Nativos(o); break;
                case JsonArray lista: foreach (var item in lista) Relacionado(item); break;
            }
            foreach (var (chave, (nome, valor)) in vistos)
            {
                ultimo.TryGetValue(chave, out var anterior);
                if (ultimo.ContainsKey(chave) ? anterior == valor : valor is null) continue;
                ultimo[chave] = valor;
                saida.Add(new AlteracaoExportada(r.DataHora, r.UsuarioNome ?? r.Usuario, r.Acao, nome, anterior, valor));
            }
        }
        return saida;
    }

    private static string? Texto(JsonNode? n) => n is null ? null : n is JsonValue v && v.TryGetValue<string>(out var s) ? s : n.ToJsonString();

    /// <summary>CSV com ; (Excel pt-BR), UTF-8 com BOM e proteção contra fórmula: Seção;Campo;Valor;Data e hora;Detalhe.</summary>
    public static string ParaCsv(ExportacaoLgpd e)
    {
        var sb = new StringBuilder();
        sb.Append("Seção;Campo;Valor;Data e hora;Detalhe\r\n");
        void Linha(params string?[] c) => sb.Append(string.Join(';', c.Select(Celula))).Append("\r\n");
        foreach (var c in e.Campos)
            Linha("Campo", c.Campo, c.Valor is null ? "" : c.Valor is string s ? s : JsonSerializer.Serialize(c.Valor), "", $"{c.Origem}; {c.Tipo}");
        foreach (var c in e.Consentimentos)
            Linha("Consentimento", c.Campo, c.Evento, c.DataHora.ToString("o", CultureInfo.InvariantCulture),
                $"versão {c.VersaoTermo}; origem {c.Origem}; por {c.Usuario}{(string.IsNullOrEmpty(c.Motivo) ? "" : $"; motivo: {c.Motivo}")}");
        foreach (var h in e.Historico)
            Linha("Histórico", h.Campo, h.Depois, h.DataHora.ToString("o", CultureInfo.InvariantCulture), $"{h.Acao} por {h.Usuario}; antes: {h.Antes}");
        return sb.ToString();
    }

    private static string Celula(string? v)
    {
        v ??= "";
        if (v.Length > 0 && "=+-@\t\r".Contains(v[0])) v = "'" + v;
        return v.IndexOfAny([';', '"', '\r', '\n']) >= 0 ? "\"" + v.Replace("\"", "\"\"") + "\"" : v;
    }

    // ------------------------------------------------------------------ anonimizar

    public async Task<ResultadoAnonimizacao> AnonimizarAsync(EntidadeAlvo entidade, long registroId, string? confirmacao, CancellationToken ct = default)
    {
        ExigirAdministrador();
        var alvo = await CarregarAsync(entidade, registroId, ct);
        var jaFeito = await db.RegistrosAlteracao.AsNoTracking()
            .AnyAsync(r => r.EmpresaId == db.EmpresaIdAtual && r.EntidadeAlvo == entidade && r.RegistroId == registroId && r.Acao == "Anonimizacao", ct);
        if (jaFeito) throw new RegraNegocioException("Este registro já foi anonimizado.");
        if (string.IsNullOrWhiteSpace(confirmacao) || !string.Equals(confirmacao.Trim(), alvo.Nome.Trim(), StringComparison.OrdinalIgnoreCase))
            throw new RegraNegocioException("Confirmação incorreta. Digite o nome do registro, exatamente como está no cadastro, para anonimizar.");

        var marcados = await MarcadosAsync(entidade, ct);
        var tipo = alvo.Registro.GetType();
        var propriedades = new HashSet<string>(StringComparer.Ordinal);
        var chaves = new HashSet<string>(StringComparer.Ordinal);
        var anonimizados = new List<string>();
        var arquivos = new List<ArquivoCampo>();

        await using var transacao = await db.Database.BeginTransactionAsync(ct);

        foreach (var c in marcados.Where(c => c.Nativo))
        {
            if (PropriedadeNativa(c, tipo) is not { CanWrite: true } p) continue;
            propriedades.Add(p.Name);
            if (p.PropertyType == typeof(string))
            {
                if (!string.IsNullOrEmpty((string?)p.GetValue(alvo.Registro))) { p.SetValue(alvo.Registro, Marcador); anonimizados.Add(c.Nome); }
            }
            else if (Nullable.GetUnderlyingType(p.PropertyType) is not null && p.GetValue(alvo.Registro) is not null)
            {
                p.SetValue(alvo.Registro, null);
                anonimizados.Add(c.Nome);
            }
        }

        var personalizados = marcados.Where(c => !c.Nativo && c.Tipo != TipoCampo.Consentimento).ToList();
        if (personalizados.Count > 0)
        {
            var ids = personalizados.Select(c => c.Id).ToList();
            var valores = await db.ValoresCampo.IgnoreQueryFilters()
                .Where(v => v.EmpresaId == db.EmpresaIdAtual && v.EntidadeAlvo == entidade && v.RegistroId == registroId && ids.Contains(v.CampoId)).ToListAsync(ct);
            var porId = personalizados.ToDictionary(c => c.Id);
            foreach (var v in valores)
            {
                var c = porId[v.CampoId];
                chaves.Add(c.Chave);
                if (!v.Ativo && v.OpcoesValorIds.Count == 0 && v.ValorTexto is null && v.ValorTextoGrande is null) continue;
                if (c.Tipo is TipoCampo.Anexo or TipoCampo.Assinatura && v.OpcoesValorIds.Count > 0)
                {
                    var arquivoIds = v.OpcoesValorIds.ToList();
                    arquivos.AddRange(await db.ArquivosCampo.IgnoreQueryFilters().Where(a => arquivoIds.Contains(a.Id)).ToListAsync(ct));
                }
                Anonimizar(c, v);
                anonimizados.Add(c.Nome);
            }
            foreach (var c in personalizados) chaves.Add(c.Chave);
            foreach (var a in arquivos) a.Ativo = false;
        }

        // Anonimizar vale mesmo com regra de bloqueio ou obrigatoriedade no campo: o pedido é do administrador e é definitivo.
        var integracao = db.IntegracaoAtual;
        db.IntegracaoAtual = true;
        try { await db.SaveChangesAsync(ct); }
        finally { db.IntegracaoAtual = integracao; }

        // Auditoria: uma linha de anonimização sem valores e os valores antigos do histórico do registro trocados pelo marcador.
        var nomeMarcado = marcados.Any(c => c.Nativo && c.ObterApelido() is "Nome");
        db.RegistrosAlteracao.Add(new RegistroAlteracao
        {
            EmpresaId = db.EmpresaIdAtual, UsuarioId = db.UsuarioIdAtual, UsuarioNome = db.UsuarioNomeAtual, Usuario = db.UsuarioAtual,
            Acao = "Anonimizacao", EntidadeAlvo = entidade, RegistroId = registroId, Titulo = nomeMarcado ? Marcador : alvo.Nome,
            DadosDepois = JsonSerializer.Serialize(new { camposAnonimizados = anonimizados.Distinct().ToList(), arquivosApagados = arquivos.Count }),
        });
        await db.SaveChangesAsync(ct);
        await ScrubAuditoriaAsync(entidade, registroId, propriedades, chaves, nomeMarcado, ct);

        await transacao.CommitAsync(ct);
        foreach (var a in arquivos) await armazenamento.ExcluirAsync(a.ChaveArmazenamento, ct);
        return new ResultadoAnonimizacao(entidade.ToString(), registroId, anonimizados.Distinct().Count(), arquivos.Count, DateTime.UtcNow);
    }

    /// <summary>Texto vira o marcador; arquivos e assinatura saem; os demais tipos ficam vazios.</summary>
    private static void Anonimizar(Campo c, ValorCampo v)
    {
        var texto = c.Tipo is TipoCampo.Texto or TipoCampo.Email or TipoCampo.Telefone or TipoCampo.Endereco or TipoCampo.Cpf or TipoCampo.Cnpj
            or TipoCampo.Cep or TipoCampo.TextoLongo or TipoCampo.Html or TipoCampo.Imagem;
        ConversorValorCampo.Limpar(v);
        v.AnexoValorId = null; v.AnexoValorNome = null;
        v.UsuarioValorId = null; v.UsuarioValorNome = null; v.UsuarioValorAvatarUrl = null;
        v.ProdutoValorId = null; v.ProdutoValorNome = null; v.ClienteValorId = null; v.ClienteValorNome = null; v.ClienteValorDocumento = null;
        if (texto && v.Ativo)
        {
            if (c.Tipo is TipoCampo.TextoLongo or TipoCampo.Html) v.ValorTextoGrande = Marcador; else v.ValorTexto = Marcador;
            if (c.PermiteMultiplosValores) v.ValorTextoGrande = JsonSerializer.Serialize(new[] { Marcador });
        }
        else v.Ativo = false;
        v.AtualizadoEm = DateTime.UtcNow;
    }

    private async Task ScrubAuditoriaAsync(EntidadeAlvo entidade, long registroId, HashSet<string> propriedades, HashSet<string> chaves, bool nomeMarcado, CancellationToken ct)
    {
        var linhas = await db.RegistrosAlteracao
            .Where(r => r.EmpresaId == db.EmpresaIdAtual && r.EntidadeAlvo == entidade && r.RegistroId == registroId).ToListAsync(ct);
        foreach (var r in linhas)
        {
            r.DadosAntes = MascaraAuditoria.Anonimizar(r.DadosAntes, propriedades, chaves);
            r.DadosDepois = MascaraAuditoria.Anonimizar(r.DadosDepois, propriedades, chaves);
            if (nomeMarcado && r.Titulo is not null) r.Titulo = Marcador;
        }
        await db.SaveChangesAsync(ct);
    }
}
