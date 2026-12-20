using AST.Comercial.Application.Dtos;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using System.Text.Json;
using Microsoft.AspNetCore.OData.Deltas;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Servicos;

public class MetaServico(AppDbContext db, IFusoHorarioServico fusos) : IMetaServico
{
    private const int MaxDiasSerie = 800;

    // Peso: base da média nas metas personalizadas (registros com valor); 0 nas demais.
    private sealed record Linha(long? Responsavel, DateTime Data, decimal Valor, int Peso = 0);

    public IQueryable<Meta> ObterTodos() => db.Metas.AsNoTracking();

    public async Task<Meta?> ObterPorIdAsync(long id, CancellationToken ct = default)
        => await db.Metas.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id, ct);

    public async Task<Meta> CriarAsync(Delta<Meta> delta, CancellationToken ct = default)
    {
        var meta = new Meta();
        delta.Patch(meta);
        meta.Id = 0;
        meta.EmpresaId = db.EmpresaIdAtual;
        meta.Ativo = true;
        await NormalizarEValidarAsync(meta, ct);
        db.Metas.Add(meta);
        await db.SaveChangesAsync(ct);
        return meta;
    }

    public async Task<Meta?> AtualizarAsync(long id, Delta<Meta> delta, CancellationToken ct = default)
    {
        var meta = await db.Metas.FirstOrDefaultAsync(m => m.Id == id, ct);
        if (meta is null) return null;
        var empresaId = meta.EmpresaId;
        delta.Patch(meta);
        meta.Id = id;
        meta.EmpresaId = empresaId;
        meta.Ativo = true;
        await NormalizarEValidarAsync(meta, ct);
        meta.AtualizadoEm = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return meta;
    }

    public async Task<bool> RemoverAsync(long id, CancellationToken ct = default)
    {
        var meta = await db.Metas.FirstOrDefaultAsync(m => m.Id == id, ct);
        if (meta is null) return false;
        meta.Ativo = false;
        meta.AtualizadoEm = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return true;
    }

    private static DateTime Utc(DateTime d) => d.Kind switch
    {
        DateTimeKind.Utc => d,
        DateTimeKind.Local => d.ToUniversalTime(),
        _ => DateTime.SpecifyKind(d, DateTimeKind.Utc),
    };

    private async Task NormalizarEValidarAsync(Meta m, CancellationToken ct)
    {
        m.Nome = (m.Nome ?? string.Empty).Trim();
        if (m.Nome.Length == 0) throw new RegraNegocioException("Informe o nome da meta.");
        if (m.Nome.Length > 200) throw new RegraNegocioException("O nome da meta deve ter no máximo 200 caracteres.");
        if (!Enum.IsDefined(m.Metrica)) throw new RegraNegocioException("Métrica inválida.");
        if (m.Alvo <= 0) throw new RegraNegocioException("O alvo deve ser maior que zero.");
        if (m.Inicio == default || m.Fim == default) throw new RegraNegocioException("Informe o início e o fim da meta.");
        m.Inicio = Utc(m.Inicio);
        m.Fim = Utc(m.Fim);
        if (m.Fim <= m.Inicio) throw new RegraNegocioException("O fim da meta deve ser posterior ao início.");
        if (m.UsuarioId is not null && m.EquipeId is not null)
            throw new RegraNegocioException("Defina a meta para um usuário, uma equipe ou a empresa inteira (não usuário e equipe ao mesmo tempo).");

        var monetaria = m.Metrica == MetricaMeta.ValorGanho;
        if (m.Metrica == MetricaMeta.Personalizada) monetaria = await ValidarPersonalizadaAsync(m, ct);
        else (m.Entidade, m.Agregacao, m.CampoValor, m.CampoData, m.FiltrosJson) = (null, null, null, null, null);
        m.Cor = NormalizarCor(m.Cor);
        if (monetaria)
        {
            if (m.MoedaId is null) throw new RegraNegocioException(m.Metrica == MetricaMeta.ValorGanho ? "Informe a moeda: a métrica Valor ganho é monetária." : "Informe a moeda: o campo escolhido é monetário.");
            if (!await db.Moedas.IgnoreQueryFilters().AnyAsync(x => x.Id == m.MoedaId && x.Ativo && (x.EmpresaId == 0 || x.EmpresaId == db.EmpresaIdAtual), ct)) throw new RegraNegocioException("Moeda não encontrada.");
        }
        else
        {
            m.MoedaId = null; // métricas de contagem não usam moeda
        }
        if (m.UsuarioId is not null && !await db.Usuarios.AnyAsync(x => x.Id == m.UsuarioId, ct))
            throw new RegraNegocioException("Usuário não encontrado.");
        if (m.EquipeId is not null && !await db.Equipes.AnyAsync(x => x.Id == m.EquipeId, ct))
            throw new RegraNegocioException("Equipe não encontrada.");
        if (m.FunilId is not null && !await db.Funis.AnyAsync(x => x.Id == m.FunilId, ct))
            throw new RegraNegocioException("Funil não encontrado.");
    }

    // ------------------------------------------------------------------ progresso

    public async Task<IReadOnlyList<ProgressoMetaDto>> ObterProgressoAsync(DateTime? inicio, DateTime? fim,
        long? usuarioId, long? equipeId, string? escopo, CancellationToken ct = default)
    {
        var agora = DateTime.UtcNow;
        var ini = inicio is null ? new DateTime(agora.Year, agora.Month, 1, 0, 0, 0, DateTimeKind.Utc) : Utc(inicio.Value);
        var f = fim is null ? ini.AddMonths(1).AddTicks(-1) : Utc(fim.Value);
        if (f < ini) throw new RegraNegocioException("O fim do período deve ser posterior ao início.");

        var q = db.Metas.AsNoTracking()
            .Include(m => m.Usuario).Include(m => m.Equipe).Include(m => m.Funil)
            .Where(m => m.Inicio <= f && m.Fim >= ini);
        if (usuarioId is not null) q = q.Where(m => m.UsuarioId == usuarioId);
        if (equipeId is not null) q = q.Where(m => m.EquipeId == equipeId);
        switch ((escopo ?? "").ToLowerInvariant())
        {
            case "usuario": q = q.Where(m => m.UsuarioId != null); break;
            case "equipe": q = q.Where(m => m.EquipeId != null); break;
            case "empresa": q = q.Where(m => m.UsuarioId == null && m.EquipeId == null); break;
            case "": break;
            default: throw new RegraNegocioException("Escopo inválido (use usuario, equipe ou empresa).");
        }
        var metas = await q.OrderBy(m => m.Inicio).ThenBy(m => m.Nome).ToListAsync(ct);
        return await CalcularAsync(metas, agora, ct);
    }

    private async Task<IReadOnlyList<ProgressoMetaDto>> CalcularAsync(List<Meta> metas, DateTime agora, CancellationToken ct)
    {
        var tz = await fusos.AtualAsync(ct);

        // Catálogo de moedas é global (EmpresaId = 0): o filtro de tenant esconderia a navegação Moeda.
        var moedaIds = metas.Where(m => m.MoedaId != null).Select(m => m.MoedaId!.Value).Distinct().ToList();
        var moedas = moedaIds.Count == 0 ? new Dictionary<long, Moeda>()
            : await db.Moedas.IgnoreQueryFilters().AsNoTracking().Where(x => moedaIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);

        var membrosCache = new Dictionary<long, List<long>>();
        var linhasPorMeta = new Dictionary<long, List<Linha>>();
        foreach (var m in metas)
        {
            List<long>? responsaveis = null;
            if (m.UsuarioId is not null) responsaveis = [m.UsuarioId.Value];
            else if (m.EquipeId is not null)
            {
                if (!membrosCache.TryGetValue(m.EquipeId.Value, out responsaveis))
                {
                    responsaveis = await db.MembrosEquipe.AsNoTracking()
                        .Where(x => x.EquipeId == m.EquipeId).Select(x => x.UsuarioId).Distinct().ToListAsync(ct);
                    membrosCache[m.EquipeId.Value] = responsaveis;
                }
            }
            linhasPorMeta[m.Id] = m.Metrica == MetricaMeta.Personalizada
                ? await ObterLinhasPersonalizadaAsync(m, responsaveis, tz, ct)
                : await ObterLinhasAsync(m, responsaveis, ct);
        }

        var idsRanking = linhasPorMeta.Values.SelectMany(l => l).Where(l => l.Responsavel != null).Select(l => l.Responsavel!.Value).Distinct().ToList();
        var nomes = idsRanking.Count == 0 ? new Dictionary<long, string>()
            : await db.Usuarios.AsNoTracking().Where(u => idsRanking.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Nome, ct);

        var hojeUtc = agora.Date;
        var hojeLocal = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(agora, DateTimeKind.Utc), tz).Date;
        var resultado = new List<ProgressoMetaDto>();
        foreach (var m in metas)
        {
            var linhas = linhasPorMeta[m.Id];
            // Personalizada: a data de início e a de fim são dias do calendário no fuso da conta; as linhas já vêm nesse fuso.
            var personalizada = m.Metrica == MetricaMeta.Personalizada;
            var media = personalizada && m.Agregacao == "Media";
            var hoje = personalizada ? hojeLocal : hojeUtc;
            decimal Valor(decimal soma, int peso) => media ? (peso == 0 ? 0m : Math.Round(soma / peso, 2)) : soma;
            var realizado = Valor(linhas.Sum(l => l.Valor), linhas.Sum(l => l.Peso));
            var diasTotais = Math.Max(1, (m.Fim.Date - m.Inicio.Date).Days + 1);
            var decorridos = Math.Clamp((hoje - m.Inicio.Date).Days + 1, 0, diasTotais);
            // Média não cresce com o tempo: a projeção é a própria média atual.
            decimal? projecao = decorridos == 0 ? null : media ? realizado : Math.Round(realizado / decorridos * diasTotais, 2);
            var percentual = Math.Round(realizado / m.Alvo * 100m, 1);
            decimal? percProj = projecao is null ? null : Math.Round(projecao.Value / m.Alvo * 100m, 1);

            var porDia = linhas.GroupBy(l => l.Data.Date).ToDictionary(g => g.Key, g => (Soma: g.Sum(l => l.Valor), Peso: g.Sum(l => l.Peso)));
            var serie = new List<PontoMetaDto>();
            decimal acum = 0;
            var acumPeso = 0;
            var passos = Math.Min(diasTotais, MaxDiasSerie);
            for (var i = 0; i < passos; i++)
            {
                var dia = m.Inicio.Date.AddDays(i);
                if (porDia.TryGetValue(dia, out var v)) { acum += v.Soma; acumPeso += v.Peso; }
                var alvoLinear = media ? m.Alvo : Math.Round(m.Alvo * (i + 1) / diasTotais, 2);
                serie.Add(new PontoMetaDto(DateTime.SpecifyKind(dia, DateTimeKind.Utc), dia <= hoje ? Valor(acum, acumPeso) : null, alvoLinear));
            }

            var ranking = m.UsuarioId is not null ? [] : linhas.Where(l => l.Responsavel != null)
                .GroupBy(l => l.Responsavel!.Value)
                .Select(g => new RankingMetaDto(g.Key, nomes.GetValueOrDefault(g.Key, "—"), Valor(g.Sum(l => l.Valor), g.Sum(l => l.Peso))))
                .OrderByDescending(r => r.Realizado).ThenBy(r => r.Nome).Take(5).ToList();

            resultado.Add(new ProgressoMetaDto(m.Id, m.Nome, m.Metrica.ToString(),
                m.UsuarioId is not null ? "usuario" : m.EquipeId is not null ? "equipe" : "empresa",
                m.Alvo, realizado, percentual, projecao, percProj, projecao is not null && projecao >= m.Alvo,
                m.MoedaId, m.MoedaId is null ? null : moedas.GetValueOrDefault(m.MoedaId.Value)?.Simbolo, m.MoedaId is null ? null : moedas.GetValueOrDefault(m.MoedaId.Value)?.Codigo, m.UsuarioId, m.Usuario?.Nome, m.EquipeId, m.Equipe?.Nome,
                m.FunilId, m.Funil?.Nome, m.Inicio, m.Fim, diasTotais, decorridos, serie, ranking,
                m.Cor, m.Entidade, m.Agregacao, m.CampoValor, m.CampoData, m.FiltrosJson));
        }
        return resultado;
    }

    // ------------------------------------------------------------------ meta personalizada

    private static readonly string[] EntidadesMeta = ["Negocio", "Atividade", "Proposta", "Cliente"];
    private static readonly JsonSerializerOptions JsonFiltros = new(JsonSerializerDefaults.Web);

    private static string? NormalizarCor(string? cor)
    {
        cor = cor?.Trim();
        if (string.IsNullOrEmpty(cor)) return null;
        if (!System.Text.RegularExpressions.Regex.IsMatch(cor, "^#[0-9a-fA-F]{6}$"))
            throw new RegraNegocioException("A cor da meta deve ser um código no formato #RRGGBB.");
        return cor.ToLowerInvariant();
    }

    private static List<FiltroRelatorioDto> LerFiltros(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return JsonSerializer.Deserialize<List<FiltroRelatorioDto>>(json, JsonFiltros) ?? []; }
        catch (JsonException) { throw new RegraNegocioException("Os filtros da meta estão em um formato inválido."); }
    }

    /// <summary>Valida a definição da meta personalizada e normaliza os textos. Devolve se a agregação é monetária.</summary>
    private async Task<bool> ValidarPersonalizadaAsync(Meta m, CancellationToken ct)
    {
        m.Entidade = m.Entidade?.Trim();
        if (m.Entidade is null || !EntidadesMeta.Contains(m.Entidade)) throw new RegraNegocioException("Escolha o que a meta conta: negócios, atividades, propostas ou clientes.");
        m.Agregacao = string.IsNullOrWhiteSpace(m.Agregacao) ? "Contagem" : m.Agregacao.Trim();
        m.CampoValor = m.Agregacao == "Contagem" || string.IsNullOrWhiteSpace(m.CampoValor) ? null : m.CampoValor.Trim();
        m.CampoData = m.CampoData?.Trim();
        if (string.IsNullOrEmpty(m.CampoData)) throw new RegraNegocioException("Escolha o campo de data que define o período da meta.");
        var filtros = LerFiltros(m.FiltrosJson);
        m.FiltrosJson = filtros.Count == 0 ? null : JsonSerializer.Serialize(filtros, JsonFiltros);
        var tz = await fusos.AtualAsync(ct);
        var info = await RelatorioMotor.Obter(m.Entidade).ValidarMetaAsync(db, ConsultaDe(m, filtros, null, tz, false), ct);
        return info.Monetario;
    }

    private static DateTime LocalParaUtc(TimeZoneInfo tz, DateTime dia)
    {
        var local = DateTime.SpecifyKind(dia, DateTimeKind.Unspecified);
        while (tz.IsInvalidTime(local)) local = local.AddHours(1); // dia que começa dentro de uma troca de horário de verão
        return TimeZoneInfo.ConvertTimeToUtc(local, tz);
    }

    private static RelatorioMotor.ConsultaMeta ConsultaDe(Meta m, List<FiltroRelatorioDto> filtros, List<long>? responsaveis, TimeZoneInfo tz, bool incluiSemMoeda)
        => new(m.Agregacao!, m.CampoValor, m.CampoData!,
            LocalParaUtc(tz, m.Inicio.Date), LocalParaUtc(tz, m.Fim.Date.AddDays(1)), // [início, fim) em UTC dos dias no fuso da conta
            filtros, m.FunilId, responsaveis, m.MoedaId, incluiSemMoeda);

    private async Task<List<Linha>> ObterLinhasPersonalizadaAsync(Meta m, List<long>? responsaveis, TimeZoneInfo tz, CancellationToken ct)
    {
        var incluiSemMoeda = m.MoedaId is not null && m.MoedaId == await MoedaPadraoIdAsync(ct);
        var consulta = ConsultaDe(m, LerFiltros(m.FiltrosJson), responsaveis, tz, incluiSemMoeda);
        var baldes = await RelatorioMotor.Obter(m.Entidade).AgregarMetaAsync(db, consulta, ct);
        var contagem = m.Agregacao == "Contagem";
        var media = m.Agregacao == "Media";
        return baldes.Select(b => new Linha(b.Responsavel, TimeZoneInfo.ConvertTimeFromUtc(b.Inicio, tz),
            contagem ? b.Total : b.Soma, media ? b.ComValor : 0)).ToList();
    }

    public async Task<ProgressoMetaDto> PreviaAsync(PreviaMetaDto d, CancellationToken ct = default)
    {
        var meta = new Meta
        {
            EmpresaId = db.EmpresaIdAtual, Nome = string.IsNullOrWhiteSpace(d.Nome) ? "Prévia" : d.Nome, Metrica = MetricaMeta.Personalizada,
            Alvo = d.Alvo is > 0 ? d.Alvo.Value : 1, MoedaId = d.MoedaId, UsuarioId = d.UsuarioId, EquipeId = d.EquipeId, FunilId = d.FunilId,
            Inicio = d.Inicio, Fim = d.Fim, Entidade = d.Entidade, Agregacao = d.Agregacao, CampoValor = d.CampoValor,
            CampoData = d.CampoData, FiltrosJson = d.FiltrosJson, Cor = d.Cor,
        };
        // Sem moeda escolhida ainda, a prévia usa a moeda padrão em vez de recusar.
        if (meta.MoedaId is null) meta.MoedaId = await MoedaPadraoIdAsync(ct);
        await NormalizarEValidarAsync(meta, ct);
        if (meta.UsuarioId is { } uid) meta.Usuario = await db.Usuarios.AsNoTracking().FirstOrDefaultAsync(u => u.Id == uid, ct);
        if (meta.EquipeId is { } eid) meta.Equipe = await db.Equipes.AsNoTracking().FirstOrDefaultAsync(e => e.Id == eid, ct);
        if (meta.FunilId is { } fid) meta.Funil = await db.Funis.AsNoTracking().FirstOrDefaultAsync(f => f.Id == fid, ct);
        return (await CalcularAsync([meta], DateTime.UtcNow, ct))[0];
    }

    public async Task<IReadOnlyList<CatalogoMetaEntidadeDto>> ObterCatalogoAsync(CancellationToken ct = default)
    {
        var etiqueta = new CampoCatalogoDto
        {
            Chave = RelatorioMotor.FiltroEtiqueta, Rotulo = "Etiqueta", Tipo = "id", Referencia = "Etiqueta", Operadores = ["eq", "ne"],
        };
        var personalizados = await db.Campos.AsNoTracking().Include(c => c.Opcoes)
            .Where(c => !c.Nativo && c.Ativo).OrderBy(c => c.Ordem).ThenBy(c => c.Nome).ToListAsync(ct);
        var resultado = new List<CatalogoMetaEntidadeDto>();
        foreach (var chave in EntidadesMeta)
        {
            var motor = RelatorioMotor.Obter(chave);
            var cat = motor.Catalogo();
            var dto = new CatalogoMetaEntidadeDto
            {
                Chave = cat.Chave, Rotulo = cat.Rotulo, Agregacoes = cat.Agregacoes, CamposValor = cat.CamposValor,
                CamposFiltro = [.. cat.CamposFiltro, etiqueta], CamposPeriodo = cat.CamposPeriodo, PeriodoCampoPadrao = cat.PeriodoCampoPadrao,
                AceitaFunil = motor.AceitaFunilMeta,
            };
            if (Enum.TryParse<EntidadeAlvo>(chave, out var alvo))
                foreach (var c in personalizados.Where(c => c.EntidadeAlvo == alvo))
                {
                    var id = RelatorioMotor.PrefixoCampoPersonalizado + c.Id;
                    if (RelatorioMotor.TipoNumericoPersonalizado(c.Tipo))
                        dto.CamposValor.Add(new CampoCatalogoDto { Chave = id, Rotulo = c.Tipo == TipoCampo.Duracao ? $"{c.Nome} (minutos)" : c.Nome, Tipo = "numero", Monetario = c.Tipo == TipoCampo.Moeda });
                    if (c.Tipo is TipoCampo.Data or TipoCampo.DataHora or TipoCampo.DataRelativa)
                        dto.CamposPeriodo.Add(new CampoCatalogoDto { Chave = id, Rotulo = c.Nome, Tipo = "data" });
                    // Referência a outro cadastro fica de fora: o filtro precisaria de uma lista própria.
                    if (c.Tipo != TipoCampo.Referencia && RelatorioMotor.TipoFiltroPersonalizado(c.Tipo) is { } tipo)
                        dto.CamposFiltro.Add(new CampoCatalogoDto
                        {
                            Chave = id, Rotulo = c.Nome, Tipo = tipo, Operadores = [.. RelatorioMotor.OperadoresDoTipo(tipo)],
                            Opcoes = c.Tipo == TipoCampo.Lista ? [.. c.Opcoes.OrderBy(o => o.Ordem).Select(o => new OpcaoRelDto { Valor = o.Id.ToString(), Rotulo = o.Rotulo })] : null,
                        });
                }
            resultado.Add(dto);
        }
        return resultado;
    }

    private long? moedaPadraoId;
    private bool moedaPadraoCarregada;

    /// <summary>Moeda padrão da empresa (marcada como Padrao) ou, sem ela, BRL. Catálogo global tem EmpresaId = 0.</summary>
    private async Task<long?> MoedaPadraoIdAsync(CancellationToken ct)
    {
        if (moedaPadraoCarregada) return moedaPadraoId;
        var moedas = await db.Moedas.IgnoreQueryFilters().AsNoTracking()
            .Where(x => x.Ativo && (x.EmpresaId == 0 || x.EmpresaId == db.EmpresaIdAtual))
            .Select(x => new { x.Id, x.Codigo, x.Padrao, x.EmpresaId }).ToListAsync(ct);
        moedaPadraoId = (moedas.Where(x => x.Padrao).OrderByDescending(x => x.EmpresaId).FirstOrDefault()
                         ?? moedas.FirstOrDefault(x => x.Codigo == "BRL"))?.Id;
        moedaPadraoCarregada = true;
        return moedaPadraoId;
    }

    /// <summary>Eventos (responsável, data, valor) que compõem o realizado da meta.</summary>
    private async Task<List<Linha>> ObterLinhasAsync(Meta m, List<long>? responsaveis, CancellationToken ct)
    {
        var ini = m.Inicio;
        var fim = m.Fim;
        switch (m.Metrica)
        {
            case MetricaMeta.ValorGanho:
            case MetricaMeta.QuantidadeGanhos:
            {
                var n = db.Negocios.AsNoTracking()
                    .Where(x => x.Status != null && x.Status.TipoBase == TipoStatusNegocio.Ganho
                                && x.FechadoEm != null && x.FechadoEm >= ini && x.FechadoEm <= fim);
                if (responsaveis is not null) n = n.Where(x => x.ResponsavelId != null && responsaveis.Contains(x.ResponsavelId.Value));
                if (m.FunilId is not null) n = n.Where(x => x.FunilId == m.FunilId);
                if (m.Metrica == MetricaMeta.ValorGanho)
                {
                    var moedaId = m.MoedaId;
                    // Negócio sem moeda está na moeda padrão (mesma regra da tela): conta para a meta nessa moeda.
                    var incluiSemMoeda = moedaId is not null && moedaId == await MoedaPadraoIdAsync(ct);
                    var l = await n.Where(x => x.MoedaId == moedaId || (incluiSemMoeda && x.MoedaId == null))
                        .Select(x => new { x.ResponsavelId, Data = x.FechadoEm!.Value, x.Valor }).ToListAsync(ct);
                    return l.Select(x => new Linha(x.ResponsavelId, x.Data, x.Valor ?? 0m)).ToList();
                }
                var l2 = await n.Select(x => new { x.ResponsavelId, Data = x.FechadoEm!.Value }).ToListAsync(ct);
                return l2.Select(x => new Linha(x.ResponsavelId, x.Data, 1m)).ToList();
            }
            case MetricaMeta.NegociosCriados:
            {
                var n = db.Negocios.AsNoTracking().Where(x => x.CriadoEm >= ini && x.CriadoEm <= fim);
                if (responsaveis is not null) n = n.Where(x => x.ResponsavelId != null && responsaveis.Contains(x.ResponsavelId.Value));
                if (m.FunilId is not null) n = n.Where(x => x.FunilId == m.FunilId);
                var l = await n.Select(x => new { x.ResponsavelId, x.CriadoEm }).ToListAsync(ct);
                return l.Select(x => new Linha(x.ResponsavelId, x.CriadoEm, 1m)).ToList();
            }
            case MetricaMeta.AtividadesConcluidas:
            {
                var a = db.Atividades.AsNoTracking()
                    .Where(x => x.Concluida && x.ConcluidaEm != null && x.ConcluidaEm >= ini && x.ConcluidaEm <= fim);
                if (responsaveis is not null) a = a.Where(x => x.ResponsavelId != null && responsaveis.Contains(x.ResponsavelId.Value));
                if (m.FunilId is not null) a = a.Where(x => x.Negocio != null && x.Negocio.FunilId == m.FunilId);
                var l = await a.Select(x => new { x.ResponsavelId, Data = x.ConcluidaEm!.Value }).ToListAsync(ct);
                return l.Select(x => new Linha(x.ResponsavelId, x.Data, 1m)).ToList();
            }
            case MetricaMeta.PropostasAprovadas:
            {
                var p = db.Propostas.AsNoTracking()
                    .Where(x => !x.IsTemplate && x.UltimaRevisao && x.StatusAprovacao == StatusAprovacaoProposta.Aprovada);
                if (responsaveis is not null) p = p.Where(x => x.ResponsavelId != null && responsaveis.Contains(x.ResponsavelId.Value));
                if (m.FunilId is not null) p = p.Where(x => x.Negocio != null && x.Negocio.FunilId == m.FunilId);
                var props = await p.Select(x => new { x.Id, x.ResponsavelId, x.CriadoEm, x.AtualizadoEm }).ToListAsync(ct);
                if (props.Count == 0) return [];
                var ids = props.Select(x => x.Id).ToList();
                // Data da aprovação: última solicitação aprovada; sem solicitação, a última alteração da proposta.
                var aprov = await db.SolicitacoesAprovacao.AsNoTracking()
                    .Where(s => s.EntidadeAlvo == EntidadeAlvo.Proposta && s.Status == StatusSolicitacaoAprovacao.Aprovado
                                && s.AprovadoEm != null && ids.Contains(s.RegistroId))
                    .GroupBy(s => s.RegistroId).Select(g => new { Id = g.Key, Em = g.Max(s => s.AprovadoEm!.Value) })
                    .ToDictionaryAsync(g => g.Id, g => g.Em, ct);
                return props
                    .Select(x => new Linha(x.ResponsavelId, aprov.TryGetValue(x.Id, out var em) ? em : (x.AtualizadoEm ?? x.CriadoEm), 1m))
                    .Where(l => l.Data >= ini && l.Data <= fim).ToList();
            }
            default:
                return [];
        }
    }
}
