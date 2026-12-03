using System.Reflection;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;

namespace AST.Comercial.Tests.Seeds;

/// <summary>
/// Todo campo semeado (nativo ou de formulário) vira o nome de uma propriedade no corpo do POST/PATCH.
/// Se a propriedade não existir na entidade, o servidor responde 400 e o cadastro falha.
/// </summary>
public class SeedsVersusEntidadesTests
{
    private static Type? TipoDe(EntidadeAlvo entidade)
        => typeof(Cliente).Assembly.GetType($"AST.Comercial.Domain.Entidades.{entidade}");

    private static bool EhEscalarGravavel(PropertyInfo p)
    {
        if (!p.CanWrite) return false;
        var t = Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType;
        return t.IsPrimitive || t.IsEnum || t == typeof(string) || t == typeof(decimal) || t == typeof(DateTime) || t == typeof(DateTimeOffset);
    }

    private static string? Problema(EntidadeAlvo entidade, string campo)
    {
        var tipo = TipoDe(entidade);
        if (tipo is null) return $"{entidade}.{campo}: entidade sem classe correspondente";
        var prop = tipo.GetProperty(campo, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
        if (prop is null) return $"{entidade}.{campo}: a entidade não tem essa propriedade";
        if (!EhEscalarGravavel(prop)) return $"{entidade}.{campo}: propriedade não é um valor simples gravável";
        return null;
    }

    [Fact]
    public void Campos_nativos_semeados_existem_como_propriedade_da_entidade()
    {
        var problemas = new List<string>();
        foreach (var (entidade, campos) in SeedCamposNativos.ObterCamposNativos())
            foreach (var c in campos)
                if (Problema(entidade, c.Chave) is { } p) problemas.Add(p);

        Assert.True(problemas.Count == 0, "Campos nativos sem propriedade:\n  " + string.Join("\n  ", problemas));
    }

    [Fact]
    public void Campos_dos_formularios_padrao_existem_como_propriedade_da_entidade()
    {
        var problemas = new List<string>();
        foreach (var form in SeedFormulariosPadrao.ObterFormulariosPadrao(1))
            foreach (var c in form.Campos.Where(c => c.NomeCampoFixo is not null))
                if (Problema(form.EntidadeAlvo, c.NomeCampoFixo!) is { } p) problemas.Add($"[{form.Nome}] {p}");

        Assert.True(problemas.Count == 0, "Campos de formulário sem propriedade:\n  " + string.Join("\n  ", problemas));
    }
}
