using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Ast;

/// <summary>Registro citado na resposta do Ast (o front transforma em link).</summary>
public record ReferenciaAst(string Tipo, long Id, string Titulo);

/// <summary>
/// Ferramentas de consulta que o modelo pode chamar. Só leitura.
/// Toda consulta passa pelo AppDbContext da requisição, então valem os filtros de empresa e de
/// visibilidade do usuário: o Ast nunca vê mais do que o próprio usuário veria na tela.
/// </summary>
public class FerramentasAst(AppDbContext db, IIndicadoresNegocioServico indicadores, TimeZoneInfo fuso)
{
    public const int LimiteMaximo = 30;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly Dictionary<string, ReferenciaAst> referencias = [];

    public IReadOnlyList<ReferenciaAst> Referencias => referencias.Values.ToList();

    private const string ParamResponsavel =
        "\"responsavel\": { \"type\": \"string\", \"description\": \"'eu' (padrão: negócios do usuário), 'equipe', 'todos' ou parte do nome de um vendedor.\" }";

    public static IReadOnlyList<FerramentaLlm> Definicoes { get; } =
    [
        new("listar_negocios",
            "Lista negócios (oportunidades de venda) com filtros. Use para perguntas sobre negócios abertos, ganhos, perdidos, por etapa, cliente, valor ou previsão de fechamento.",
            Schema($$"""
            {
              "situacao": { "type": "string", "enum": ["abertos", "ganhos", "perdidos", "todos"], "description": "Padrão: abertos." },
              {{ParamResponsavel}},
              "etapa": { "type": "string", "description": "Parte do nome da etapa do funil." },
              "cliente": { "type": "string", "description": "Parte do nome do cliente." },
              "texto": { "type": "string", "description": "Parte do título do negócio." },
              "previsao_de": { "type": "string", "description": "Previsão de fechamento a partir de (aaaa-mm-dd)." },
              "previsao_ate": { "type": "string", "description": "Previsão de fechamento até (aaaa-mm-dd)." },
              "fechado_desde": { "type": "string", "description": "Para ganhos/perdidos: fechados a partir de (aaaa-mm-dd)." },
              "valor_minimo": { "type": "number" },
              "ordenar_por": { "type": "string", "enum": ["valor", "previsao", "recentes", "saude"], "description": "Padrão: valor (maior primeiro). 'saude' traz os de pior saúde primeiro." },
              "limite": { "type": "integer", "description": "Máximo de itens (padrão 10, máximo 30)." }
            }
            """)),
        new("negocios_em_risco",
            "Negócios abertos com saúde baixa (em risco ou em atenção), do pior para o melhor, com os motivos do risco. Use para 'quais estão em risco', 'por que', 'o que priorizar'.",
            Schema($$"""
            {
              {{ParamResponsavel}},
              "limite": { "type": "integer", "description": "Máximo de itens (padrão 10, máximo 30)." }
            }
            """)),
        new("propostas_vencendo",
            "Propostas aguardando resposta do cliente que vencem nos próximos dias (e, opcionalmente, as já vencidas).",
            Schema($$"""
            {
              "dias": { "type": "integer", "description": "Janela em dias a partir de hoje (padrão 7, máximo 90)." },
              "incluir_vencidas": { "type": "boolean", "description": "Inclui propostas já vencidas sem resposta." },
              {{ParamResponsavel}}
            }
            """)),
        new("detalhe_negocio",
            "Detalhe completo de um negócio: dados, saúde e motivos, atividades, propostas e etiquetas.",
            Schema("""
            { "id": { "type": "integer", "description": "Número (id) do negócio." } }
            """, "id")),
        new("resumo_funil",
            "Quantidade e valor dos negócios abertos por etapa de um funil, mais ganhos e perdidos do mês.",
            Schema($$"""
            {
              "funil": { "type": "string", "description": "Parte do nome do funil (padrão: o primeiro funil)." },
              {{ParamResponsavel}}
            }
            """)),
        new("listar_atividades",
            "Atividades (tarefas, ligações, reuniões, e-mails) pendentes: atrasadas, de hoje ou dos próximos 7 dias.",
            Schema($$"""
            {
              "situacao": { "type": "string", "enum": ["atrasadas", "hoje", "proximos_7_dias", "pendentes"], "description": "Padrão: pendentes." },
              {{ParamResponsavel}},
              "limite": { "type": "integer", "description": "Máximo de itens (padrão 10, máximo 30)." }
            }
            """)),
    ];

    private static JsonObject Schema(string propriedades, params string[] obrigatorios)
    {
        var schema = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = JsonNode.Parse(propriedades)!.AsObject(),
        };
        if (obrigatorios.Length > 0) schema["required"] = new JsonArray(obrigatorios.Select(o => (JsonNode)o).ToArray());
        return schema;
    }

    /// <summary>Executa a ferramenta e devolve o resultado em JSON (erros também voltam como JSON para o modelo).</summary>
    public async Task<string> ExecutarAsync(ChamadaFerramenta chamada, CancellationToken ct)
    {
        JsonElement args;
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(chamada.ArgumentosJson) ? "{}" : chamada.ArgumentosJson);
            args = doc.RootElement.Clone();
        }
        catch (JsonException)
        {
            return Serializar(new { erro = "Argumentos inválidos (JSON malformado)." });
        }
        if (args.ValueKind != JsonValueKind.Object) args = JsonDocument.Parse("{}").RootElement.Clone();

        try
        {
            object resultado = chamada.Nome switch
            {
                "listar_negocios" => await ListarNegociosAsync(args, ct),
                "negocios_em_risco" => await NegociosEmRiscoAsync(args, ct),
                "propostas_vencendo" => await PropostasVencendoAsync(args, ct),
                "detalhe_negocio" => await DetalheNegocioAsync(args, ct),
                "resumo_funil" => await ResumoFunilAsync(args, ct),
                "listar_atividades" => await ListarAtividadesAsync(args, ct),
                _ => new { erro = $"Ferramenta desconhecida: {chamada.Nome}." },
            };
            return Serializar(resultado);
        }
        catch (OperationCanceledException) { throw; }
        catch (RegraNegocioException ex) { return Serializar(new { erro = ex.Message }); }
        catch (Exception)
        {
            return Serializar(new { erro = "Não foi possível consultar esses dados agora." });
        }
    }

    public static string Serializar(object valor) => JsonSerializer.Serialize(valor, Json);

    // ------------------------------------------------------------------ ferramentas

    private async Task<object> ListarNegociosAsync(JsonElement a, CancellationToken ct)
    {
        var situacao = Texto(a, "situacao")?.ToLowerInvariant() ?? "abertos";
        IQueryable<Negocio> q = db.Negocios.AsNoTracking();
        q = situacao switch
        {
            "ganhos" => q.Where(n => n.Status != null && n.Status.TipoBase == TipoStatusNegocio.Ganho),
            "perdidos" => q.Where(n => n.Status != null && n.Status.TipoBase == TipoStatusNegocio.Perdido),
            "todos" => q,
            _ => q.Abertos(),
        };
        var (resp, aviso) = await ResponsaveisAsync(Texto(a, "responsavel"), ct);
        if (resp is not null) q = q.Where(n => n.ResponsavelId != null && resp.Contains(n.ResponsavelId.Value));
        if (Texto(a, "etapa") is { } etapa) q = q.Where(n => n.Etapa.Nome.ToLower().Contains(etapa.ToLower()));
        if (Texto(a, "cliente") is { } cliente) q = q.Where(n => n.Cliente.Nome.ToLower().Contains(cliente.ToLower()));
        if (Texto(a, "texto") is { } texto) q = q.Where(n => n.Titulo.ToLower().Contains(texto.ToLower()));
        if (Data(a, "previsao_de") is { } de) q = q.Where(n => n.PrevisaoFechamento >= de);
        if (Data(a, "previsao_ate") is { } ate) { var fim = ate.AddDays(1); q = q.Where(n => n.PrevisaoFechamento < fim); }
        if (Data(a, "fechado_desde") is { } desde) q = q.Where(n => n.FechadoEm >= desde);
        if (Numero(a, "valor_minimo") is { } minimo) q = q.Where(n => n.Valor >= minimo);

        var limite = Inteiro(a, "limite", 10, 1, LimiteMaximo);
        var ordem = Texto(a, "ordenar_por")?.ToLowerInvariant() ?? "valor";
        var total = await q.CountAsync(ct);
        IQueryable<Negocio> ordenado = ordem switch
        {
            "previsao" => q.OrderBy(n => n.PrevisaoFechamento == null).ThenBy(n => n.PrevisaoFechamento),
            "recentes" => q.OrderByDescending(n => n.CriadoEm),
            _ => q.OrderByDescending(n => n.Valor).ThenByDescending(n => n.Id),
        };
        // Para ordenar por saúde é preciso calcular antes: pega um lote maior e ordena em memória.
        var lote = await Projetar(ordenado.Take(ordem == "saude" ? 300 : limite)).ToListAsync(ct);
        var ind = (await indicadores.ObterAsync(lote.Select(n => n.Id).ToList(), ct)).ToDictionary(i => i.Id);
        if (ordem == "saude") lote = lote.OrderBy(n => ind.GetValueOrDefault(n.Id)?.Saude ?? 100).Take(limite).ToList();

        return new
        {
            total,
            exibidos = lote.Count,
            aviso,
            negocios = lote.Select(n => DescreverNegocio(n, ind.GetValueOrDefault(n.Id), comMotivos: ordem == "saude")).ToList(),
        };
    }

    private async Task<object> NegociosEmRiscoAsync(JsonElement a, CancellationToken ct)
    {
        var q = db.Negocios.AsNoTracking().Abertos();
        var (resp, aviso) = await ResponsaveisAsync(Texto(a, "responsavel"), ct);
        if (resp is not null) q = q.Where(n => n.ResponsavelId != null && resp.Contains(n.ResponsavelId.Value));
        var lote = await Projetar(q.OrderByDescending(n => n.Valor).ThenByDescending(n => n.Id).Take(300)).ToListAsync(ct);
        var ind = (await indicadores.ObterAsync(lote.Select(n => n.Id).ToList(), ct)).ToDictionary(i => i.Id);
        var limite = Inteiro(a, "limite", 10, 1, LimiteMaximo);

        var emRisco = lote
            .Select(n => (n, i: ind.GetValueOrDefault(n.Id)))
            .Where(x => x.i is not null && x.i.Nivel != "Bom")
            .OrderBy(x => x.i!.Saude).ThenByDescending(x => x.n.Valor)
            .Take(limite)
            .Select(x => DescreverNegocio(x.n, x.i, comMotivos: true))
            .ToList();
        return new { analisados = lote.Count, em_risco = emRisco.Count, aviso, negocios = emRisco };
    }

    private async Task<object> PropostasVencendoAsync(JsonElement a, CancellationToken ct)
    {
        var dias = Inteiro(a, "dias", 7, 1, 90);
        var incluirVencidas = a.TryGetProperty("incluir_vencidas", out var v) && v.ValueKind == JsonValueKind.True;
        var hoje = ContextoAst.InicioDoDiaUtc(fuso);
        var fim = ContextoAst.InicioDoDiaUtc(fuso, dias + 1);

        var negocios = db.Negocios.AsQueryable();
        var (resp, aviso) = await ResponsaveisAsync(Texto(a, "responsavel"), ct);
        if (resp is not null) negocios = negocios.Where(n => n.ResponsavelId != null && resp.Contains(n.ResponsavelId.Value));

        var q = db.Propostas.AsNoTracking()
            .Where(p => !p.IsTemplate && p.UltimaRevisao && p.StatusResposta == StatusRespostaProposta.Aguardando
                && p.DataExpiracao != null && p.DataExpiracao < fim
                && p.NegocioId != null && negocios.Any(n => n.Id == p.NegocioId));
        if (!incluirVencidas) q = q.Where(p => p.DataExpiracao >= hoje);

        var lista = await q.OrderBy(p => p.DataExpiracao).Take(LimiteMaximo)
            .Select(p => new
            {
                p.Id, p.Titulo, p.Numero, p.Valor, p.DataExpiracao, p.StatusAprovacao,
                Cliente = p.Cliente != null ? p.Cliente.Nome : null,
                NegocioId = p.NegocioId, Negocio = p.Negocio != null ? p.Negocio.Titulo : null,
            })
            .ToListAsync(ct);

        var agoraLocal = ContextoAst.AgoraLocal(fuso).Date;
        return new
        {
            janela_dias = dias,
            aviso,
            propostas = lista.Select(p =>
            {
                var titulo = p.Titulo ?? $"Proposta #{p.Numero ?? p.Id}";
                Citar("proposta", p.Id, titulo);
                if (p.NegocioId is { } nid && p.Negocio is { } nt) Citar("negocio", nid, nt);
                var validade = ContextoAst.ParaLocal(p.DataExpiracao!.Value, fuso);
                return new
                {
                    id = p.Id,
                    numero = p.Numero,
                    titulo,
                    cliente = p.Cliente,
                    valor = ContextoAst.Moeda(p.Valor),
                    validade = validade.ToString("dd/MM/yyyy"),
                    dias_para_vencer = (validade.Date - agoraLocal).Days,
                    aprovacao_interna = p.StatusAprovacao?.ToString(),
                    negocio = p.NegocioId is null ? null : new { id = p.NegocioId, titulo = p.Negocio },
                };
            }).ToList(),
        };
    }

    private async Task<object> DetalheNegocioAsync(JsonElement a, CancellationToken ct)
    {
        if (Inteiro(a, "id", 0, 0, int.MaxValue) is var id && id <= 0) return new { erro = "Informe o id do negócio." };
        var n = await Projetar(db.Negocios.AsNoTracking().Where(x => x.Id == id)).FirstOrDefaultAsync(ct);
        if (n is null) return new { erro = $"Negócio #{id} não encontrado ou sem permissão de acesso." };
        var ind = (await indicadores.ObterAsync([n.Id], ct)).FirstOrDefault();

        var atividades = await db.Atividades.AsNoTracking().Where(x => x.NegocioId == id)
            .OrderByDescending(x => x.DataVencimento ?? x.CriadoEm).Take(10)
            .Select(x => new { x.Titulo, Tipo = x.TipoAtividade != null ? x.TipoAtividade.Nome : null, x.DataVencimento, x.Concluida, Responsavel = x.Responsavel != null ? x.Responsavel.Nome : null })
            .ToListAsync(ct);
        var propostas = await db.Propostas.AsNoTracking().Where(p => p.NegocioId == id && !p.IsTemplate && p.UltimaRevisao)
            .OrderByDescending(p => p.Data).Take(5)
            .Select(p => new { p.Id, p.Titulo, p.Numero, p.Valor, p.DataExpiracao, p.StatusResposta, p.StatusAprovacao })
            .ToListAsync(ct);
        var itens = await db.ItensNegocio.AsNoTracking().CountAsync(i => i.NegocioId == id, ct);

        foreach (var p in propostas) Citar("proposta", p.Id, p.Titulo ?? $"Proposta #{p.Numero ?? p.Id}");
        return new
        {
            negocio = DescreverNegocio(n, ind, comMotivos: true),
            criado_em = Dia(n.CriadoEm),
            fechado_em = n.FechadoEm is { } f ? Dia(f) : null,
            etiquetas = ind?.Etiquetas.Select(e => e.Nome).ToList(),
            proxima_atividade = ind?.ProximaAtividade is { } pa ? new { pa.Titulo, quando = pa.DataVencimento is { } d ? DiaHora(d) : "sem data" } : null,
            produtos_no_negocio = itens,
            atividades = atividades.Select(x => new
            {
                x.Titulo, tipo = x.Tipo, vencimento = x.DataVencimento is { } d ? DiaHora(d) : null,
                concluida = x.Concluida, responsavel = x.Responsavel,
            }),
            propostas = propostas.Select(p => new
            {
                id = p.Id, titulo = p.Titulo ?? $"Proposta #{p.Numero ?? p.Id}", valor = ContextoAst.Moeda(p.Valor),
                validade = p.DataExpiracao is { } d ? Dia(d) : null,
                resposta_cliente = p.StatusResposta.ToString(), aprovacao_interna = p.StatusAprovacao?.ToString(),
            }),
        };
    }

    private async Task<object> ResumoFunilAsync(JsonElement a, CancellationToken ct)
    {
        var nomeFunil = Texto(a, "funil");
        var funis = db.Funis.AsNoTracking();
        if (nomeFunil is not null) funis = funis.Where(f => f.Nome.ToLower().Contains(nomeFunil.ToLower()));
        var funil = await funis.OrderBy(f => f.Ordem).ThenBy(f => f.Id).Select(f => new { f.Id, f.Nome }).FirstOrDefaultAsync(ct);
        if (funil is null) return new { erro = "Nenhum funil encontrado." };

        var negocios = db.Negocios.AsNoTracking().Where(n => n.FunilId == funil.Id);
        var (resp, aviso) = await ResponsaveisAsync(Texto(a, "responsavel"), ct);
        if (resp is not null) negocios = negocios.Where(n => n.ResponsavelId != null && resp.Contains(n.ResponsavelId.Value));

        var etapas = await db.EtapasFunil.AsNoTracking().Where(e => e.FunilId == funil.Id).OrderBy(e => e.Ordem)
            .Select(e => new { e.Id, e.Nome }).ToListAsync(ct);
        var porEtapa = await negocios.Abertos().GroupBy(n => n.EtapaId)
            .Select(g => new { EtapaId = g.Key, Qtd = g.Count(), Valor = g.Sum(n => n.Valor ?? 0m) })
            .ToListAsync(ct);

        var inicioMes = DateTime.SpecifyKind(new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1), DateTimeKind.Utc);
        var fechadosMes = await negocios.Where(n => n.FechadoEm >= inicioMes && n.Status != null)
            .GroupBy(n => n.Status!.TipoBase)
            .Select(g => new { Tipo = g.Key, Qtd = g.Count(), Valor = g.Sum(n => n.Valor ?? 0m) })
            .ToListAsync(ct);
        var ganhos = fechadosMes.FirstOrDefault(x => x.Tipo == TipoStatusNegocio.Ganho);
        var perdidos = fechadosMes.FirstOrDefault(x => x.Tipo == TipoStatusNegocio.Perdido);
        var conversao = (ganhos?.Qtd ?? 0) + (perdidos?.Qtd ?? 0) is var t && t > 0 ? Math.Round(100.0 * (ganhos?.Qtd ?? 0) / t, 1) : (double?)null;

        return new
        {
            funil = funil.Nome,
            aviso,
            etapas = etapas.Select(e =>
            {
                var x = porEtapa.FirstOrDefault(p => p.EtapaId == e.Id);
                return new { etapa = e.Nome, negocios_abertos = x?.Qtd ?? 0, valor = ContextoAst.Moeda(x?.Valor) };
            }),
            total_aberto = ContextoAst.Moeda(porEtapa.Sum(p => p.Valor)),
            ganhos_no_mes = new { quantidade = ganhos?.Qtd ?? 0, valor = ContextoAst.Moeda(ganhos?.Valor) },
            perdidos_no_mes = new { quantidade = perdidos?.Qtd ?? 0, valor = ContextoAst.Moeda(perdidos?.Valor) },
            conversao_no_mes_percentual = conversao,
        };
    }

    private async Task<object> ListarAtividadesAsync(JsonElement a, CancellationToken ct)
    {
        var situacao = Texto(a, "situacao")?.ToLowerInvariant() ?? "pendentes";
        var hoje = ContextoAst.InicioDoDiaUtc(fuso);
        var amanha = ContextoAst.InicioDoDiaUtc(fuso, 1);
        var q = db.Atividades.AsNoTracking().Where(x => !x.Concluida);
        q = situacao switch
        {
            "atrasadas" => q.Where(x => x.DataVencimento < hoje),
            "hoje" => q.Where(x => x.DataVencimento >= hoje && x.DataVencimento < amanha),
            "proximos_7_dias" => q.Where(x => x.DataVencimento >= hoje && x.DataVencimento < ContextoAst.InicioDoDiaUtc(fuso, 8)),
            _ => q,
        };
        var (resp, aviso) = await ResponsaveisAsync(Texto(a, "responsavel"), ct);
        if (resp is not null) q = q.Where(x => x.ResponsavelId != null && resp.Contains(x.ResponsavelId.Value));
        var limite = Inteiro(a, "limite", 10, 1, LimiteMaximo);
        var total = await q.CountAsync(ct);
        var lista = await q.OrderBy(x => x.DataVencimento == null).ThenBy(x => x.DataVencimento).Take(limite)
            .Select(x => new
            {
                x.Id, x.Titulo, Tipo = x.TipoAtividade != null ? x.TipoAtividade.Nome : null, x.DataVencimento, x.NegocioId,
                Negocio = x.Negocio != null ? x.Negocio.Titulo : null,
                Cliente = x.Cliente != null ? x.Cliente.Nome : (x.Negocio != null ? x.Negocio.Cliente.Nome : null),
                Responsavel = x.Responsavel != null ? x.Responsavel.Nome : null,
            })
            .ToListAsync(ct);
        return new
        {
            total,
            aviso,
            atividades = lista.Select(x =>
            {
                if (x.NegocioId is { } nid && x.Negocio is { } nt) Citar("negocio", nid, nt);
                return new
                {
                    x.Titulo, tipo = x.Tipo, vencimento = x.DataVencimento is { } d ? DiaHora(d) : "sem data",
                    negocio = x.NegocioId is null ? null : new { id = x.NegocioId, titulo = x.Negocio },
                    cliente = x.Cliente, responsavel = x.Responsavel,
                };
            }),
        };
    }

    // ------------------------------------------------------------------ apoio

    private sealed record LinhaNegocio(long Id, string Titulo, decimal? Valor, string Cliente, string Etapa, string Funil,
        string? Responsavel, DateTime? PrevisaoFechamento, DateTime? FechadoEm, DateTime CriadoEm);

    private static IQueryable<LinhaNegocio> Projetar(IQueryable<Negocio> q)
        => q.Select(n => new LinhaNegocio(n.Id, n.Titulo, n.Valor, n.Cliente.Nome, n.Etapa.Nome, n.Funil.Nome,
            n.Responsavel != null ? n.Responsavel.Nome : null, n.PrevisaoFechamento, n.FechadoEm, n.CriadoEm));

    private object DescreverNegocio(LinhaNegocio n, IndicadorNegocioDto? i, bool comMotivos)
    {
        Citar("negocio", n.Id, n.Titulo);
        return new
        {
            id = n.Id,
            titulo = n.Titulo,
            cliente = n.Cliente,
            etapa = n.Etapa,
            funil = n.Funil,
            valor = ContextoAst.Moeda(n.Valor),
            responsavel = n.Responsavel,
            previsao_fechamento = n.PrevisaoFechamento is { } p ? Dia(p) : null,
            situacao = i?.Situacao,
            saude_percentual = i?.Saude,
            saude_nivel = i?.Nivel,
            dias_sem_movimento = i?.DiasParado,
            dias_na_etapa = i?.DiasNaEtapa,
            prazo_da_etapa_vencido = i?.PrazoEtapaVencido,
            motivos_saude = comMotivos ? i?.Motivos : null,
            proxima_atividade = comMotivos && i?.ProximaAtividade is { } pa ? pa.Titulo : null,
        };
    }

    private void Citar(string tipo, long id, string titulo) => referencias.TryAdd($"{tipo}:{id}", new ReferenciaAst(tipo, id, titulo));

    /// <summary>Resolve o filtro de responsável. null = sem filtro.</summary>
    private async Task<(long[]? ids, string? aviso)> ResponsaveisAsync(string? texto, CancellationToken ct)
    {
        var t = texto?.Trim().ToLowerInvariant();
        switch (t)
        {
            case null or "" or "eu" or "meus" or "minhas" or "meu" or "minha":
                return (db.UsuarioIdAtual is { } eu ? [eu] : [], null);
            case "todos" or "todas" or "empresa":
                return (null, null);
            case "equipe" or "minha equipe" or "time":
                return (await ContextoAst.CompanheirosDeEquipeAsync(db, ct), null);
        }
        var ids = await db.Usuarios.AsNoTracking().Where(u => u.Nome.ToLower().Contains(t))
            .Select(u => u.Id).Take(10).ToListAsync(ct);
        return ids.Count == 0
            ? ([], $"Nenhum vendedor encontrado com o nome \"{texto}\".")
            : ([.. ids], null);
    }

    private static string? Texto(JsonElement a, string nome)
        => a.TryGetProperty(nome, out var v) && v.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(v.GetString())
            ? v.GetString()!.Trim()
            : null;

    private static int Inteiro(JsonElement a, string nome, int padrao, int minimo, int maximo)
    {
        if (!a.TryGetProperty(nome, out var v)) return padrao;
        int? n = v.ValueKind switch
        {
            JsonValueKind.Number when v.TryGetInt32(out var i) => i,
            JsonValueKind.Number => (int)Math.Round(v.GetDouble()),
            JsonValueKind.String when int.TryParse(v.GetString(), out var s) => s,
            _ => null,
        };
        return n is null ? padrao : Math.Clamp(n.Value, minimo, maximo);
    }

    private static decimal? Numero(JsonElement a, string nome)
        => a.TryGetProperty(nome, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDecimal(out var d) ? d : null;

    /// <summary>Data aaaa-mm-dd interpretada no fuso da conta e convertida para UTC (início do dia).</summary>
    private DateTime? Data(JsonElement a, string nome)
    {
        if (Texto(a, nome) is not { } s || !DateOnly.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, out var d)) return null;
        var hojeLocal = DateOnly.FromDateTime(ContextoAst.AgoraLocal(fuso));
        return ContextoAst.InicioDoDiaUtc(fuso, d.DayNumber - hojeLocal.DayNumber);
    }

    private string Dia(DateTime utc) => ContextoAst.ParaLocal(utc, fuso).ToString("dd/MM/yyyy");
    private string DiaHora(DateTime utc) => ContextoAst.ParaLocal(utc, fuso).ToString("dd/MM/yyyy HH:mm");
}
