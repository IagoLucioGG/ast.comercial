using System.Globalization;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Campos;

/// <summary>
/// Campo chave ("Valor único"): o valor não se repete entre os registros da mesma entidade e empresa.
/// Comparação normalizada: sem espaços nas pontas e sem diferença de maiúsculas; CPF, CNPJ, CEP e telefone só pelos dígitos.
/// </summary>
public static class UnicidadeCampo
{
    private static readonly TipoCampo[] TiposDigitos = [TipoCampo.Cpf, TipoCampo.Cnpj, TipoCampo.Cep, TipoCampo.Telefone];
    private static readonly TipoCampo[] TiposTexto = [TipoCampo.Texto, TipoCampo.Email, .. TiposDigitos];

    /// <summary>Tipos em que "Valor único" faz sentido.</summary>
    public static bool TipoAceita(TipoCampo tipo)
        => tipo is TipoCampo.Texto or TipoCampo.Email or TipoCampo.Cpf or TipoCampo.Cnpj or TipoCampo.Cep or TipoCampo.Telefone
            or TipoCampo.Numero or TipoCampo.Decimal;

    private static string Digitos(string? s) => new((s ?? "").Where(char.IsDigit).ToArray());

    /// <summary>Forma normalizada do valor já gravado (null se vazio).</summary>
    public static string? Chave(Campo campo, ValorCampo v)
    {
        string? chave = campo.Tipo switch
        {
            var t when TiposDigitos.Contains(t) => Digitos(v.ValorTexto),
            var t when TiposTexto.Contains(t) => v.ValorTexto?.Trim().ToLowerInvariant(),
            TipoCampo.Numero => v.ValorInteiro?.ToString(CultureInfo.InvariantCulture),
            TipoCampo.Decimal => v.ValorDecimal?.ToString("0.####", CultureInfo.InvariantCulture),
            _ => null
        };
        return string.IsNullOrEmpty(chave) ? null : chave;
    }

    private static string NomeEntidade(EntidadeAlvo e) => e switch
    {
        EntidadeAlvo.Cliente => "cliente",
        EntidadeAlvo.Negocio => "negócio",
        EntidadeAlvo.PessoaContato => "contato",
        EntidadeAlvo.Produto => "produto",
        EntidadeAlvo.Proposta => "proposta",
        EntidadeAlvo.Atividade => "atividade",
        _ => e.ToString().ToLowerInvariant()
    };

    /// <summary>Ids dos registros ativos da entidade na empresa (sem o escopo de visibilidade do usuário: a regra vale para todos).</summary>
    private static IQueryable<long> IdsAtivos(AppDbContext db, EntidadeAlvo entidade)
    {
        var empresa = db.EmpresaIdAtual;
        IQueryable<EntidadeBase> q = entidade switch
        {
            EntidadeAlvo.Cliente => db.Clientes.IgnoreQueryFilters(),
            EntidadeAlvo.Negocio => db.Negocios.IgnoreQueryFilters(),
            EntidadeAlvo.PessoaContato => db.PessoasContato.IgnoreQueryFilters(),
            EntidadeAlvo.Produto => db.Produtos.IgnoreQueryFilters(),
            EntidadeAlvo.Proposta => db.Propostas.IgnoreQueryFilters(),
            EntidadeAlvo.Atividade => db.Atividades.IgnoreQueryFilters(),
            _ => throw new RegraNegocioException("Campos personalizados não estão disponíveis para esta entidade.")
        };
        return q.Where(r => r.EmpresaId == empresa && r.Ativo).Select(r => r.Id);
    }

    /// <summary>Valores ativos do campo, de registros que ainda existem, exceto os do registro informado.</summary>
    private static IQueryable<ValorCampo> ValoresDoCampo(AppDbContext db, Campo campo, long? exceto)
    {
        var empresa = db.EmpresaIdAtual;
        var ids = IdsAtivos(db, campo.EntidadeAlvo);
        return db.ValoresCampo.IgnoreQueryFilters().AsNoTracking()
            .Where(v => v.EmpresaId == empresa && v.CampoId == campo.Id && v.Ativo && v.EntidadeAlvo == campo.EntidadeAlvo
                        && ids.Contains(v.RegistroId) && (exceto == null || v.RegistroId != exceto));
    }

    /// <summary>
    /// Recusa o valor se outro registro da entidade já usa o mesmo. Chamado com o valor já aplicado em <paramref name="gravado"/>.
    /// </summary>
    public static async Task ExigirAsync(AppDbContext db, Campo campo, ValorCampo gravado, long registroId, CancellationToken ct)
    {
        if (!campo.ValorUnico) return;
        var chave = Chave(campo, gravado);
        if (chave is null) return;

        var q = ValoresDoCampo(db, campo, registroId);
        long? outro;
        if (TiposDigitos.Contains(campo.Tipo))
        {
            // Telefone/CPF/CNPJ/CEP podem estar gravados com pontuação: compara só os dígitos.
            outro = await q.Where(v => v.ValorTexto != null && v.ValorTexto
                    .Replace(" ", "").Replace(".", "").Replace("-", "").Replace("/", "").Replace("(", "").Replace(")", "").Replace("+", "") == chave)
                .OrderBy(v => v.RegistroId).Select(v => (long?)v.RegistroId).FirstOrDefaultAsync(ct);
        }
        else if (TiposTexto.Contains(campo.Tipo))
        {
            outro = await q.Where(v => v.ValorTexto != null && v.ValorTexto.Trim().ToLower() == chave)
                .OrderBy(v => v.RegistroId).Select(v => (long?)v.RegistroId).FirstOrDefaultAsync(ct);
        }
        else if (campo.Tipo == TipoCampo.Numero)
        {
            var n = gravado.ValorInteiro!.Value;
            outro = await q.Where(v => v.ValorInteiro == n).OrderBy(v => v.RegistroId).Select(v => (long?)v.RegistroId).FirstOrDefaultAsync(ct);
        }
        else
        {
            var d = gravado.ValorDecimal!.Value;
            outro = await q.Where(v => v.ValorDecimal == d).OrderBy(v => v.RegistroId).Select(v => (long?)v.RegistroId).FirstOrDefaultAsync(ct);
        }

        if (outro is { } id)
            throw new RegraNegocioException($"Já existe {NomeEntidade(campo.EntidadeAlvo)} com {campo.Nome} = {Exibicao(campo, gravado)}. Registro #{id}.");
    }

    private static string Exibicao(Campo campo, ValorCampo v) => campo.Tipo switch
    {
        TipoCampo.Numero => v.ValorInteiro?.ToString(CultureInfo.InvariantCulture) ?? "",
        TipoCampo.Decimal => v.ValorDecimal?.ToString("0.####", CultureInfo.GetCultureInfo("pt-BR")) ?? "",
        _ => v.ValorTexto ?? ""
    };

    /// <summary>Quantos valores se repetem hoje entre os registros do campo: (valores repetidos, registros envolvidos).</summary>
    public static async Task<(int Valores, int Registros)> ContarRepetidosAsync(AppDbContext db, Campo campo, CancellationToken ct)
    {
        var valores = await ValoresDoCampo(db, campo, null).ToListAsync(ct);
        var grupos = valores.Select(v => Chave(campo, v)).Where(c => c is not null).GroupBy(c => c).Where(g => g.Count() > 1).ToList();
        return (grupos.Count, grupos.Sum(g => g.Count()));
    }
}
