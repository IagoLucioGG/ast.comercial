using System.Globalization;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Infrastructure.Formulas;

/// <summary>
/// Calcula os campos personalizados com fórmula e grava o resultado em <see cref="ValorCampo"/>.
/// Chamado pelo <see cref="AppDbContext"/> depois de salvar um registro ou valores de campos, e ao alterar a fórmula
/// (recalcula os registros existentes). Erro de uma fórmula deixa só aquele campo vazio; não impede a gravação do registro.
/// </summary>
public sealed class RecalculadorFormulas(AppDbContext db)
{
    private readonly Microsoft.Extensions.Logging.ILogger? log =
        Microsoft.EntityFrameworkCore.Infrastructure.AccessorExtensions.GetService<Microsoft.Extensions.Logging.ILoggerFactory>(db)
            ?.CreateLogger("AST.Comercial.Formulas");

    /// <summary>Entidades com campos personalizados (mesmas de ValorCampoRegistroServico).</summary>
    public static readonly IReadOnlySet<EntidadeAlvo> Entidades = new HashSet<EntidadeAlvo>
    {
        EntidadeAlvo.Cliente, EntidadeAlvo.Negocio, EntidadeAlvo.PessoaContato,
        EntidadeAlvo.Produto, EntidadeAlvo.Proposta, EntidadeAlvo.Atividade,
        EntidadeAlvo.Usuario, EntidadeAlvo.Equipe,
    };

    /// <summary>Tipos de campo que uma fórmula consegue preencher.</summary>
    public static bool TipoAceitaFormula(TipoCampo tipo)
        => tipo is not (TipoCampo.Lista or TipoCampo.MultiLista or TipoCampo.Imagem or TipoCampo.Referencia or TipoCampo.Anexo or TipoCampo.Consentimento or TipoCampo.Assinatura);

    private const int Lote = 200;

    public async Task<int> RecalcularAsync(EntidadeAlvo alvo, long empresaId, IReadOnlyCollection<long> registroIds, CancellationToken ct = default)
    {
        if (registroIds.Count == 0 || !Entidades.Contains(alvo)) return 0;

        var personalizados = await db.Campos.IgnoreQueryFilters().AsNoTracking()
            .Where(c => c.EmpresaId == empresaId && c.Ativo && c.EntidadeAlvo == alvo && !c.Nativo)
            .OrderBy(c => c.Ordem).ThenBy(c => c.Id)
            .ToListAsync(ct);
        // Ordem de cadastro: uma fórmula pode usar o resultado de outra que vem antes dela.
        var comFormula = personalizados.Where(c => !string.IsNullOrWhiteSpace(c.Formula) && TipoAceitaFormula(c.Tipo)).ToList();
        if (comFormula.Count == 0) return 0;

        var fuso = await Fusos.FusoHorarioEmpresa.ObterAsync(db, empresaId, ct);
        var montador = new MontadorContextoFormula(db);
        var alterados = 0;
        foreach (var lote in registroIds.Distinct().Chunk(Lote))
        {
            var valores = await db.ValoresCampo.IgnoreQueryFilters()
                .Where(v => v.EmpresaId == empresaId && v.EntidadeAlvo == alvo && lote.Contains(v.RegistroId))
                .ToListAsync(ct);

            foreach (var id in lote)
            {
                var doRegistro = valores.Where(v => v.RegistroId == id).ToList();
                var variaveis = await montador.MontarAsync(alvo, id, empresaId, personalizados, doRegistro, ct);
                if (variaveis is null) continue;
                var campos = (Dictionary<string, object?>)variaveis["$campos"]!;

                foreach (var campo in comFormula)
                {
                    var resultado = AvaliadorFormula.Avaliar(campo.Formula!, variaveis, fuso);
                    if (!resultado.Sucesso)
                        Microsoft.Extensions.Logging.LoggerExtensions.LogInformation(log ?? Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance,
                            "Fórmula do campo {Campo} ({CampoId}) falhou em {Entidade} {Registro}: {Erro}", campo.Nome, campo.Id, alvo, id, resultado.Erro);
                    var vc = doRegistro.FirstOrDefault(v => v.CampoId == campo.Id);
                    if (Gravar(ref vc, campo, id, resultado.Sucesso ? resultado.Valor : null, fuso))
                    {
                        alterados++;
                        if (vc is not null && vc.Id == 0 && db.Entry(vc).State == EntityState.Detached)
                        {
                            db.ValoresCampo.Add(vc);
                            doRegistro.Add(vc);
                        }
                    }
                    campos[campo.ObterApelido()] = MontadorContextoFormula.ValorParaFormula(campo, vc);
                }
            }
            await db.SaveChangesAsync(ct);
        }
        return alterados;
    }

    /// <summary>Grava o resultado no tipo do campo. Devolve true quando algo mudou.</summary>
    private static bool Gravar(ref ValorCampo? vc, Campo campo, long registroId, object? resultado, TimeZoneInfo fuso)
    {
        var novo = Converter(campo, resultado, fuso);
        if (novo is null)
        {
            if (vc is null || !vc.Ativo) return false;
            Application.Campos.ConversorValorCampo.Limpar(vc);
            vc.Ativo = false;
            return true;
        }

        vc ??= new ValorCampo { EmpresaId = campo.EmpresaId, CampoId = campo.Id, CampoChave = campo.Chave, RegistroId = registroId, EntidadeAlvo = campo.EntidadeAlvo, Ativo = false };
        var antes = (vc.Ativo, vc.ValorTexto, vc.ValorTextoGrande, vc.ValorInteiro, vc.ValorDecimal, vc.ValorDataHora, vc.ValorBooleano);
        Application.Campos.ConversorValorCampo.Limpar(vc);
        switch (novo)
        {
            case int i: vc.ValorInteiro = i; break;
            case decimal m: vc.ValorDecimal = m; break;
            case DateTime dt: vc.ValorDataHora = dt; break;
            case bool b: vc.ValorBooleano = b; break;
            case string s when campo.Tipo is TipoCampo.TextoLongo or TipoCampo.Html: vc.ValorTextoGrande = s; break;
            case string s: vc.ValorTexto = s; break;
        }
        vc.Ativo = true;
        var depois = (vc.Ativo, vc.ValorTexto, vc.ValorTextoGrande, vc.ValorInteiro, vc.ValorDecimal, vc.ValorDataHora, vc.ValorBooleano);
        return !antes.Equals(depois);
    }

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>Resultado da fórmula (string, decimal, bool, DateTime) para o valor do tipo do campo; null = vazio.</summary>
    public static object? Converter(Campo campo, object? valor, TimeZoneInfo? fuso = null)
    {
        if (valor is null || valor is string { Length: 0 }) return null;
        fuso ??= Fusos.FusoHorarioEmpresa.Brasilia;
        switch (campo.Tipo)
        {
            case TipoCampo.Numero or TipoCampo.Duracao:
            {
                var n = Numero(valor);
                if (n is null) return null;
                var r = Math.Round(n.Value, 0, MidpointRounding.AwayFromZero);
                if (campo.Tipo == TipoCampo.Duracao && r is < 0 or > Application.Campos.DuracaoCampo.MaximoMinutos) return null;
                return r is > int.MaxValue or < int.MinValue ? null : (int)r;
            }
            case TipoCampo.Decimal or TipoCampo.Percentagem:
                return Numero(valor) is { } dec ? Math.Round(dec, 6) : null;
            case TipoCampo.Moeda:
                return Numero(valor) is { } m ? Math.Round(m, 2, MidpointRounding.AwayFromZero) : null;
            case TipoCampo.Data or TipoCampo.DataHora or TipoCampo.DataRelativa:
            {
                DateTime? dt = valor switch
                {
                    DateTime x => x,
                    string s when DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var p) => p,
                    _ => null,
                };
                if (dt is null) return null;
                var utc = DateTime.SpecifyKind(dt.Value, DateTimeKind.Utc);
                if (campo.Tipo == TipoCampo.DataHora) return utc;
                // Data: o dia no fuso da conta (hoje() devolve meia-noite local).
                var local = TimeZoneInfo.ConvertTimeFromUtc(utc, fuso);
                return DateTime.SpecifyKind(local.Date, DateTimeKind.Utc);
            }
            case TipoCampo.Booleano:
                return valor switch
                {
                    bool b => b,
                    decimal num => num != 0,
                    string s => s.Length > 0 && !s.Equals("false", StringComparison.OrdinalIgnoreCase),
                    _ => true,
                };
            default:
            {
                var texto = valor switch
                {
                    DateTime dt => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(dt, DateTimeKind.Utc), fuso).ToString("dd/MM/yyyy", PtBr),
                    decimal num => num.ToString("0.##", PtBr),
                    bool b => b ? "Sim" : "Não",
                    _ => valor.ToString() ?? "",
                };
                if (texto.Length == 0) return null;
                var max = campo.TamanhoMaximo ?? 4000;
                return texto.Length > max ? texto[..max] : texto;
            }
        }
    }

    private static decimal? Numero(object valor) => valor switch
    {
        decimal d => d,
        bool b => b ? 1 : 0,
        string s when decimal.TryParse(s.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var p) => p,
        _ => null,
    };

}
