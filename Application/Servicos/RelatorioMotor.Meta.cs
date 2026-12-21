using System.Linq.Expressions;
using AST.Comercial.Application.Dtos;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Servicos;

/// <summary>
/// Consulta das metas personalizadas: usa as mesmas listas brancas de campos e filtros dos relatórios, mais
/// filtro por etiqueta e por campo personalizado (Campo:{id}). Tudo vira SQL: o banco agrega por responsável e por
/// quarto de hora (UTC); quem chama converte os baldes para o dia no fuso da conta.
/// </summary>
public static partial class RelatorioMotor
{
    public const string PrefixoCampoPersonalizado = "Campo:";
    public const string FiltroEtiqueta = "Etiqueta";

    /// <summary>Período [Inicio, Fim) em UTC. Responsaveis nulo = todos. Moeda só vale para agregação monetária.</summary>
    public sealed record ConsultaMeta(string Agregacao, string? CampoValor, string CampoData, DateTime Inicio, DateTime Fim,
        IReadOnlyList<FiltroRelatorioDto> Filtros, long? FunilId, IReadOnlyList<long>? Responsaveis, long? MoedaId, bool IncluiSemMoeda);

    /// <summary>Resultado agregado de um quarto de hora UTC. ComValor conta só os registros com valor (base da média).</summary>
    public sealed record BucketMeta(long? Responsavel, DateTime Inicio, int Total, int ComValor, decimal Soma);

    public sealed record InfoMeta(bool Monetario);

    public sealed class LinhaMeta
    {
        public long? Resp { get; set; }
        public DateTime Data { get; set; }
        public decimal? Valor { get; set; }
    }

    private static void ConfigurarMeta(Dictionary<string, IEntidadeRel> dic)
    {
        var n = (EntidadeRel<Negocio>)dic["Negocio"];
        n.AlvoCampos = EntidadeAlvo.Negocio; n.ResponsavelMeta = e => e.ResponsavelId; n.FunilMeta = e => (long?)e.FunilId;
        var a = (EntidadeRel<Atividade>)dic["Atividade"];
        a.AlvoCampos = EntidadeAlvo.Atividade; a.ResponsavelMeta = e => e.ResponsavelId;
        a.FunilMeta = e => e.Negocio != null ? (long?)e.Negocio.FunilId : null;
        var p = (EntidadeRel<Proposta>)dic["Proposta"];
        p.AlvoCampos = EntidadeAlvo.Proposta; p.ResponsavelMeta = e => e.ResponsavelId;
        p.FunilMeta = e => e.Negocio != null ? (long?)e.Negocio.FunilId : null;
        var c = (EntidadeRel<Cliente>)dic["Cliente"];
        c.AlvoCampos = EntidadeAlvo.Cliente; c.ResponsavelMeta = e => e.ResponsavelId;
    }

    /// <summary>Numéricos que entram em soma e média de metas e relatórios. Duração soma em minutos.</summary>
    public static bool TipoNumericoPersonalizado(TipoCampo t) => t is TipoCampo.Numero or TipoCampo.Duracao or TipoCampo.Decimal or TipoCampo.Moeda or TipoCampo.Percentagem;

    /// <summary>Tipo do filtro (como no catálogo de relatórios) para um campo personalizado; nulo se não dá para filtrar.</summary>
    public static string? TipoFiltroPersonalizado(TipoCampo t) => t switch
    {
        TipoCampo.Numero or TipoCampo.Duracao or TipoCampo.Decimal or TipoCampo.Moeda or TipoCampo.Percentagem => "numero",
        TipoCampo.Texto or TipoCampo.Cor or TipoCampo.Email or TipoCampo.Telefone or TipoCampo.Cpf or TipoCampo.Cnpj or TipoCampo.Cep or TipoCampo.TextoLongo => "texto",
        TipoCampo.Data or TipoCampo.DataHora or TipoCampo.DataRelativa => "data",
        TipoCampo.Booleano or TipoCampo.Consentimento => "bool",
        TipoCampo.Lista or TipoCampo.Referencia => "id",
        _ => null
    };

    public static string[] OperadoresDoTipo(string tipo) => OperadoresPorTipo[tipo];

    public sealed partial class EntidadeRel<T> where T : class
    {
        internal EntidadeAlvo AlvoCampos { get; set; }
        internal Expression<Func<T, long?>>? ResponsavelMeta { get; set; }
        internal Expression<Func<T, long?>>? FunilMeta { get; set; }

        public bool AceitaFunilMeta => FunilMeta is not null;

        private sealed record PlanoMeta(Expression<Func<T, decimal?>>? Valor, CampoRel<T> CampoData, List<Expression<Func<T, bool>>> Predicados, bool Monetario);

        public async Task<InfoMeta> ValidarMetaAsync(AppDbContext db, ConsultaMeta c, CancellationToken ct)
            => new((await PlanejarMetaAsync(db, c, ct)).Monetario);

        public async Task<List<BucketMeta>> AgregarMetaAsync(AppDbContext db, ConsultaMeta c, CancellationToken ct)
        {
            var plano = await PlanejarMetaAsync(db, c, ct);
            var q = _fonte(db);
            foreach (var pr in plano.Predicados) q = q.Where(pr);
            q = q.Where(PredicadoPeriodo(plano.CampoData, c.Inicio, c.Fim));

            var p = Expression.Parameter(typeof(T), "e");
            Expression data = Corpo(plano.CampoData.Sel, p);
            if (data.Type == typeof(DateTime?)) data = Expression.Property(data, "Value");
            Expression valor = plano.Valor is null ? Expression.Constant(null, typeof(decimal?)) : Corpo(plano.Valor, p);
            var init = Expression.MemberInit(Expression.New(typeof(LinhaMeta)),
                Expression.Bind(typeof(LinhaMeta).GetProperty(nameof(LinhaMeta.Resp))!, Corpo(ResponsavelMeta!, p)),
                Expression.Bind(typeof(LinhaMeta).GetProperty(nameof(LinhaMeta.Data))!, data),
                Expression.Bind(typeof(LinhaMeta).GetProperty(nameof(LinhaMeta.Valor))!, valor));
            var linhas = q.Select(Expression.Lambda<Func<T, LinhaMeta>>(init, p));

            var grupos = await linhas
                .GroupBy(l => new { l.Resp, l.Data.Year, l.Data.Month, l.Data.Day, l.Data.Hour, Quarto = l.Data.Minute / 15 })
                .Select(g => new
                {
                    g.Key.Resp, g.Key.Year, g.Key.Month, g.Key.Day, g.Key.Hour, g.Key.Quarto,
                    Total = g.Count(),
                    ComValor = g.Count(l => l.Valor != null),
                    Soma = g.Sum(l => l.Valor ?? 0m),
                })
                .ToListAsync(ct);
            return grupos.Select(g => new BucketMeta(g.Resp,
                new DateTime(g.Year, g.Month, g.Day, g.Hour, g.Quarto * 15, 0, DateTimeKind.Utc), g.Total, g.ComValor, g.Soma)).ToList();
        }

        private async Task<PlanoMeta> PlanejarMetaAsync(AppDbContext db, ConsultaMeta c, CancellationToken ct)
        {
            if (ResponsavelMeta is null) throw new RegraNegocioException($"{Rotulo} não pode ser usado em metas.");
            if (!Agregacoes.Contains(c.Agregacao)) throw new RegraNegocioException($"Agregação '{c.Agregacao}' inválida.");
            if (c.Filtros.Count > 10) throw new RegraNegocioException("No máximo 10 filtros por meta.");

            // Campos personalizados citados (valor, data e filtros): uma consulta só.
            var ids = new HashSet<long>();
            void Citar(string? chave) { if (IdPersonalizado(chave) is { } id) ids.Add(id); }
            Citar(c.CampoValor); Citar(c.CampoData);
            foreach (var f in c.Filtros) Citar(f.Campo);
            var campos = ids.Count == 0 ? new Dictionary<long, Campo>()
                : await db.Campos.AsNoTracking().Where(x => ids.Contains(x.Id) && x.EntidadeAlvo == AlvoCampos).ToDictionaryAsync(x => x.Id, ct);
            Campo Personalizado(long id) => campos.GetValueOrDefault(id)
                ?? throw new RegraNegocioException($"O campo personalizado {id} não existe para {Rotulo}.");

            // Valor
            Expression<Func<T, decimal?>>? valor = null;
            var monetario = false;
            if (c.Agregacao != "Contagem")
            {
                if (string.IsNullOrWhiteSpace(c.CampoValor)) throw new RegraNegocioException("Escolha o campo numérico para somar ou tirar a média.");
                if (IdPersonalizado(c.CampoValor) is { } vid)
                {
                    var campo = Personalizado(vid);
                    if (!TipoNumericoPersonalizado(campo.Tipo))
                        throw new RegraNegocioException($"O campo \"{campo.Nome}\" não é numérico.");
                    valor = (Expression<Func<T, decimal?>>)SeletorPersonalizado(db, campo)!.Sel;
                    monetario = campo.Tipo == TipoCampo.Moeda;
                }
                else
                {
                    var v = Valores.FirstOrDefault(x => x.Chave == c.CampoValor)
                        ?? throw new RegraNegocioException($"Campo '{c.CampoValor}' não está disponível para {Rotulo}.");
                    valor = v.Sel;
                    monetario = v.Monetario;
                }
            }

            // Campo de data do período
            CampoRel<T> campoData;
            if (IdPersonalizado(c.CampoData) is { } did)
            {
                var campo = Personalizado(did);
                campoData = SeletorPersonalizado(db, campo) is { Tipo: "data" } s ? s
                    : throw new RegraNegocioException($"O campo \"{campo.Nome}\" não é de data.");
            }
            else
            {
                campoData = Periodos.Contains(c.CampoData ?? "") ? Filtros.First(f => f.Chave == c.CampoData)
                    : throw new RegraNegocioException($"Campo de data '{c.CampoData}' não está disponível para {Rotulo}.");
            }

            // Filtros
            var preds = new List<Expression<Func<T, bool>>>();
            foreach (var f in c.Filtros)
            {
                if (f.Campo == FiltroEtiqueta) { preds.Add(await FiltroEtiquetaAsync(db, f, ct)); continue; }
                if (IdPersonalizado(f.Campo) is { } fid)
                {
                    var campo = Personalizado(fid);
                    var sel = SeletorPersonalizado(db, campo)
                        ?? throw new RegraNegocioException($"O campo \"{campo.Nome}\" não pode ser usado como filtro.");
                    preds.Add(MontarFiltro(sel, f));
                    continue;
                }
                preds.Add(MontarFiltro(f));
            }
            if (c.FunilId is { } funilId)
            {
                if (FunilMeta is null) throw new RegraNegocioException($"O filtro de funil não se aplica a {Rotulo.ToLowerInvariant()}.");
                var pf = Expression.Parameter(typeof(T), "e");
                preds.Add(Expression.Lambda<Func<T, bool>>(Expression.Equal(Corpo(FunilMeta, pf), Expression.Constant(funilId, typeof(long?))), pf));
            }
            if (c.Responsaveis is { } resp)
            {
                var pr = Expression.Parameter(typeof(T), "e");
                var corpo = Corpo(ResponsavelMeta, pr);
                var contem = Expression.Call(Expression.Constant(resp.ToList()), typeof(List<long>).GetMethod(nameof(List<long>.Contains))!, Expression.Property(corpo, "Value"));
                preds.Add(Expression.Lambda<Func<T, bool>>(Expression.AndAlso(Expression.NotEqual(corpo, Expression.Constant(null, typeof(long?))), contem), pr));
            }
            if (monetario && _moeda is not null && c.MoedaId is { } moedaId)
            {
                var pm = Expression.Parameter(typeof(T), "e");
                var corpo = Corpo(_moeda, pm);
                Expression teste = Expression.Equal(corpo, Expression.Constant(moedaId, typeof(long?)));
                if (c.IncluiSemMoeda) teste = Expression.OrElse(teste, Expression.Equal(corpo, Expression.Constant(null, typeof(long?))));
                preds.Add(Expression.Lambda<Func<T, bool>>(teste, pm));
            }
            return new PlanoMeta(valor, campoData, preds, monetario);
        }

        private static long? IdPersonalizado(string? chave)
            => chave is not null && chave.StartsWith(PrefixoCampoPersonalizado, StringComparison.Ordinal)
               && long.TryParse(chave.AsSpan(PrefixoCampoPersonalizado.Length), out var id) ? id : null;

        private async Task<Expression<Func<T, bool>>> FiltroEtiquetaAsync(AppDbContext db, FiltroRelatorioDto f, CancellationToken ct)
        {
            var op = (f.Operador ?? "").ToLowerInvariant();
            if (op is not ("eq" or "ne")) throw new RegraNegocioException("Para etiqueta, use \"é igual a\" ou \"é diferente de\".");
            if (!long.TryParse(TextoDe(f.Valor), out var etiquetaId)) throw new RegraNegocioException("Escolha a etiqueta do filtro.");
            if (!await db.Etiquetas.AnyAsync(e => e.Id == etiquetaId, ct)) throw new RegraNegocioException("Etiqueta não encontrada.");
            var alvo = AlvoCampos;
            Expression<Func<T, bool>> tem = e => db.EtiquetasRegistro.Any(x =>
                x.RegistroId == EF.Property<long>(e, "Id") && x.EntidadeAlvo == alvo && x.EtiquetaId == etiquetaId);
            return op == "eq" ? tem : Expression.Lambda<Func<T, bool>>(Expression.Not(tem.Body), tem.Parameters);
        }

        /// <summary>Valor do campo personalizado do registro como subconsulta (uma linha por campo e registro).</summary>
        private CampoRel<T>? SeletorPersonalizado(AppDbContext db, Campo campo)
        {
            var cid = campo.Id;
            var alvo = AlvoCampos;
            var tipo = TipoFiltroPersonalizado(campo.Tipo);
            if (tipo is null) return null;
            LambdaExpression sel;
            switch (campo.Tipo)
            {
                case TipoCampo.Numero or TipoCampo.Duracao or TipoCampo.Decimal or TipoCampo.Moeda or TipoCampo.Percentagem:
                    sel = (Expression<Func<T, decimal?>>)(e => db.ValoresCampo
                        .Where(v => v.CampoId == cid && v.EntidadeAlvo == alvo && v.RegistroId == EF.Property<long>(e, "Id"))
                        .Select(v => v.ValorDecimal ?? (decimal?)v.ValorInteiro).FirstOrDefault());
                    break;
                case TipoCampo.TextoLongo:
                    sel = (Expression<Func<T, string?>>)(e => db.ValoresCampo
                        .Where(v => v.CampoId == cid && v.EntidadeAlvo == alvo && v.RegistroId == EF.Property<long>(e, "Id"))
                        .Select(v => v.ValorTextoGrande).FirstOrDefault());
                    break;
                case TipoCampo.Data or TipoCampo.DataHora or TipoCampo.DataRelativa:
                    sel = (Expression<Func<T, DateTime?>>)(e => db.ValoresCampo
                        .Where(v => v.CampoId == cid && v.EntidadeAlvo == alvo && v.RegistroId == EF.Property<long>(e, "Id"))
                        .Select(v => v.ValorDataHora).FirstOrDefault());
                    break;
                case TipoCampo.Booleano or TipoCampo.Consentimento:
                    sel = (Expression<Func<T, bool?>>)(e => db.ValoresCampo
                        .Where(v => v.CampoId == cid && v.EntidadeAlvo == alvo && v.RegistroId == EF.Property<long>(e, "Id"))
                        .Select(v => v.ValorBooleano).FirstOrDefault());
                    break;
                case TipoCampo.Lista:
                    sel = (Expression<Func<T, long?>>)(e => db.ValoresCampo
                        .Where(v => v.CampoId == cid && v.EntidadeAlvo == alvo && v.RegistroId == EF.Property<long>(e, "Id"))
                        .Select(v => v.OpcaoValorId).FirstOrDefault());
                    break;
                case TipoCampo.Referencia:
                    sel = (Expression<Func<T, long?>>)(e => db.ValoresCampo
                        .Where(v => v.CampoId == cid && v.EntidadeAlvo == alvo && v.RegistroId == EF.Property<long>(e, "Id"))
                        .Select(v => v.ReferenciaValorId).FirstOrDefault());
                    break;
                default:
                    sel = (Expression<Func<T, string?>>)(e => db.ValoresCampo
                        .Where(v => v.CampoId == cid && v.EntidadeAlvo == alvo && v.RegistroId == EF.Property<long>(e, "Id"))
                        .Select(v => v.ValorTexto).FirstOrDefault());
                    break;
            }
            return new CampoRel<T>(PrefixoCampoPersonalizado + cid, campo.Nome, tipo, sel, null, null);
        }
    }
}
