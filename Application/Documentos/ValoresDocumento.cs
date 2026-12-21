using System.Globalization;
using System.Text;

namespace AST.Comercial.Application.Documentos;

/// <summary>Como o valor é mostrado quando o modelo não pede um formato.</summary>
public enum TipoValor { Texto, Moeda, Numero, Decimal, Percentual, Data, DataHora, Booleano, Html, Objeto }

public sealed record ValorTipado(object? Valor, TipoValor Tipo);

/// <summary>
/// Um objeto do documento (proposta, cliente, item...). Os campos são achados pelo nome normalizado
/// (sem acento, espaço nem pontuação, minúsculo): "$proposta.Data de validade" e "DataExpiracao" chegam ao mesmo campo
/// quando há apelido. Campos personalizados entram pelo nome e pelo apelido.
/// </summary>
public sealed class RegistroDocumento
{
    private readonly Dictionary<string, ValorTipado> porChave = [];
    private readonly Dictionary<string, object?> paraExpressao = [];

    /// <summary>Define o campo; o primeiro a usar uma chave fica com ela (propriedades antes de apelidos e personalizados).</summary>
    public RegistroDocumento Definir(string nome, object? valor, TipoValor tipo, params string[] apelidos)
    {
        var v = new ValorTipado(valor, tipo);
        foreach (var chave in apelidos.Prepend(nome).Select(Normalizar).Where(c => c.Length > 0))
            porChave.TryAdd(chave, v);
        paraExpressao.TryAdd(nome, valor is RegistroDocumento r ? r.ParaExpressao() : valor);
        return this;
    }

    public bool TentarObter(string nome, out ValorTipado valor) => porChave.TryGetValue(Normalizar(nome), out valor!);

    /// <summary>Forma usada nas condições (<c>data-if</c>): nome original → valor simples.</summary>
    public Dictionary<string, object?> ParaExpressao() => new(paraExpressao);

    /// <summary>"Data de Validade ?" → "datadevalidade".</summary>
    public static string Normalizar(string? texto)
    {
        if (string.IsNullOrEmpty(texto)) return "";
        var sb = new StringBuilder(texto.Length);
        foreach (var c in texto.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
        }
        return sb.ToString();
    }
}

/// <summary>Grupo de itens (seção de produtos da proposta) com seus itens.</summary>
public sealed record BlocoDocumento(RegistroDocumento Dados, List<RegistroDocumento> Itens);

/// <summary>Tudo que um modelo pode usar ao gerar o documento de uma proposta.</summary>
public sealed class DadosDocumento
{
    /// <summary>proposta, cliente, contato, negocio, usuario (responsável), empresa.</summary>
    public Dictionary<string, RegistroDocumento> Raizes { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<RegistroDocumento> Itens { get; } = [];
    public List<BlocoDocumento> Blocos { get; } = [];
    public List<RegistroDocumento> Parcelas { get; } = [];
    public string SimboloMoeda { get; set; } = "R$";
    /// <summary>Fuso da conta: datas em UTC aparecem neste fuso.</summary>
    public TimeZoneInfo Fuso { get; set; } = Infrastructure.Fusos.FusoHorarioEmpresa.Brasilia;
    /// <summary>Data de referência ("hoje") do documento.</summary>
    public DateTime Hoje { get; set; } = DateTime.UtcNow;
    /// <summary>Idioma/região da conta: número, moeda e data seguem este formato (padrão pt-BR).</summary>
    public Conta.FormatoRegional Regional { get; set; } = Conta.FormatoRegional.Padrao;
}
