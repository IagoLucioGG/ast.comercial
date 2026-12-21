using AST.Comercial.Domain.Entidades;

namespace AST.Comercial.Application.Seguranca;

/// <summary>Política de senha da empresa. O padrão reproduz o comportamento anterior: só o tamanho mínimo de 8.</summary>
public sealed record PoliticaSenha(
    int TamanhoMinimo = PoliticaSenha.TamanhoMinimoPadrao,
    bool ExigeMaiuscula = false,
    bool ExigeMinuscula = false,
    bool ExigeNumero = false,
    bool ExigeSimbolo = false,
    int ExpiracaoDias = 0,
    int AvisoDias = 7,
    int HistoricoQtd = 0)
{
    public const int TamanhoMinimoPadrao = 8;
    public const int TamanhoMaximo = 100;
    public const int TamanhoMinimoPermitido = 6;
    public const int ExpiracaoMaximaDias = 3650;
    public const int HistoricoMaximo = 24;

    public static PoliticaSenha De(Empresa e) => new(
        e.SenhaTamanhoMinimo, e.SenhaExigeMaiuscula, e.SenhaExigeMinuscula, e.SenhaExigeNumero, e.SenhaExigeSimbolo,
        e.SenhaExpiracaoDias, e.SenhaAvisoDias, e.SenhaHistoricoQtd);

    /// <summary>Texto de cada exigência que a senha não cumpre. Lista vazia = senha aceita.</summary>
    public List<string> Faltas(string? senha)
    {
        var faltas = new List<string>();
        senha ??= "";
        if (senha.Trim().Length == 0 || senha.Length < TamanhoMinimo) faltas.Add($"ao menos {TamanhoMinimo} caracteres");
        if (ExigeMaiuscula && !senha.Any(char.IsUpper)) faltas.Add("uma letra maiúscula");
        if (ExigeMinuscula && !senha.Any(char.IsLower)) faltas.Add("uma letra minúscula");
        if (ExigeNumero && !senha.Any(char.IsDigit)) faltas.Add("um número");
        if (ExigeSimbolo && !senha.Any(c => !char.IsLetterOrDigit(c) && !char.IsWhiteSpace(c))) faltas.Add("um símbolo (como ! @ # $)");
        return faltas;
    }

    /// <summary>Lança a regra de negócio dizendo exatamente o que falta na senha.</summary>
    public void Validar(string? senha)
    {
        if (senha is { Length: > TamanhoMaximo })
            throw new RegraNegocioException($"A senha deve ter no máximo {TamanhoMaximo} caracteres.");
        var faltas = Faltas(senha);
        if (faltas.Count == 0) return;
        throw new RegraNegocioException($"A senha precisa ter {Juntar(faltas)}.");
    }

    /// <summary>Valida os limites configuráveis (usado ao salvar a empresa).</summary>
    public void ValidarConfiguracao()
    {
        if (TamanhoMinimo is < TamanhoMinimoPermitido or > TamanhoMaximo)
            throw new RegraNegocioException($"O tamanho mínimo da senha deve ficar entre {TamanhoMinimoPermitido} e {TamanhoMaximo}.");
        if (ExpiracaoDias is < 0 or > ExpiracaoMaximaDias)
            throw new RegraNegocioException($"A validade da senha deve ficar entre 0 (não expira) e {ExpiracaoMaximaDias} dias.");
        if (AvisoDias is < 0 or > 365)
            throw new RegraNegocioException("O aviso de vencimento deve ficar entre 0 e 365 dias.");
        if (ExpiracaoDias > 0 && AvisoDias >= ExpiracaoDias)
            throw new RegraNegocioException("O aviso de vencimento deve ser menor que a validade da senha.");
        if (HistoricoQtd is < 0 or > HistoricoMaximo)
            throw new RegraNegocioException($"O histórico de senhas deve ficar entre 0 e {HistoricoMaximo}.");
    }

    /// <summary>Data em que a senha vence; nulo quando a empresa não expira senhas.</summary>
    public DateTime? VenceEm(DateTime? senhaAlteradaEm, DateTime criadoEm)
        => ExpiracaoDias <= 0 ? null : (senhaAlteradaEm ?? criadoEm).AddDays(ExpiracaoDias);

    public bool Vencida(DateTime? senhaAlteradaEm, DateTime criadoEm, DateTime agora)
        => VenceEm(senhaAlteradaEm, criadoEm) is { } vence && vence <= agora;

    /// <summary>Dias inteiros até o vencimento quando está dentro da janela de aviso (e ainda não venceu); senão nulo.</summary>
    public int? DiasParaAviso(DateTime? senhaAlteradaEm, DateTime criadoEm, DateTime agora)
    {
        if (VenceEm(senhaAlteradaEm, criadoEm) is not { } vence || vence <= agora) return null;
        var dias = (int)Math.Ceiling((vence - agora).TotalDays);
        return dias <= AvisoDias ? dias : null;
    }

    private static string Juntar(List<string> itens)
        => itens.Count == 1 ? itens[0] : string.Join(", ", itens.Take(itens.Count - 1)) + " e " + itens[^1];
}
