using AST.Comercial.Application.Interfaces;
using AST.Comercial.Application.Seguranca;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.AspNetCore.OData.Deltas;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Servicos;

public class EmpresaServico(AppDbContext db, IModulosEmpresaServico modulos) : IEmpresaServico
{
    // Empresa não tem filtro global de tenant: restringe sempre à empresa do usuário logado.
    public IQueryable<Empresa> ObterTodos()
        => db.Empresas.AsNoTracking().Where(e => e.Id == db.EmpresaIdAtual);

    public async Task<Empresa?> ObterPorIdAsync(long id, CancellationToken ct = default)
        => await db.Empresas.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id && e.Id == db.EmpresaIdAtual, ct);

    public async Task<Empresa?> AtualizarAsync(long id, Delta<Empresa> delta, CancellationToken ct = default)
    {
        // Só a própria empresa pode ser alterada.
        if (id != db.EmpresaIdAtual) return null;
        var empresa = await db.Empresas.FirstOrDefaultAsync(e => e.Id == id, ct);
        if (empresa is null) return null;

        var (idOriginal, empresaIdOriginal, criadoEm, ativo, chave) =
            (empresa.Id, empresa.EmpresaId, empresa.CriadoEm, empresa.Ativo, empresa.ChaveExterna);

        var fusoAntes = empresa.FusoHorario;

        var modulosDesativados = empresa.ModulosDesativados;
        var marca = (empresa.NomeSistema, empresa.CorPrincipal, empresa.CorDestaque, empresa.LogoChave, empresa.LogoTipo,
            empresa.FaviconChave, empresa.FaviconTipo, empresa.MarcaToken, empresa.MarcaVersao);
        var (copiaOculta, suportePolitica) = (empresa.EmailCopiaOculta, empresa.SuportePolitica);
        delta.Patch(empresa);
        empresa.ModulosDesativados = modulosDesativados; // só api/permissoes/modulos altera os módulos
        // Marca, cópia oculta e política do suporte têm telas e validações próprias: o PATCH da empresa não os altera.
        (empresa.NomeSistema, empresa.CorPrincipal, empresa.CorDestaque, empresa.LogoChave, empresa.LogoTipo,
            empresa.FaviconChave, empresa.FaviconTipo, empresa.MarcaToken, empresa.MarcaVersao) = marca;
        (empresa.EmailCopiaOculta, empresa.SuportePolitica) = (copiaOculta, suportePolitica);
        var idioma = Conta.FormatosRegionais.NormalizarIdioma(empresa.Idioma)
            ?? throw new RegraNegocioException("Idioma inválido. Use pt-BR, en-US ou es.");
        empresa.Idioma = idioma;
        var pais = Conta.FormatosRegionais.Pais(empresa.PaisPadrao)
            ?? throw new RegraNegocioException("País inválido para o formato de telefone.");
        empresa.PaisPadrao = pais.Codigo;

        // Campos de controle não podem ser alterados pelo cliente.
        empresa.Id = idOriginal;
        empresa.EmpresaId = empresaIdOriginal;
        empresa.CriadoEm = criadoEm;
        empresa.Ativo = ativo;
        empresa.ChaveExterna = chave;

        empresa.Nome = (empresa.Nome ?? "").Trim();
        if (empresa.Nome.Length == 0) throw new RegraNegocioException("O nome da empresa é obrigatório.");
        if (empresa.Nome.Length > 200) throw new RegraNegocioException("O nome da empresa deve ter no máximo 200 caracteres.");
        empresa.RazaoSocial = Limpar(empresa.RazaoSocial, 200, "Razão social");
        empresa.Cnpj = Limpar(empresa.Cnpj, 20, "CNPJ");
        empresa.Telefone = Limpar(empresa.Telefone, 30, "Telefone");
        empresa.Email = Limpar(empresa.Email, 150, "E-mail");
        empresa.Endereco = Limpar(empresa.Endereco, 300, "Endereço");
        empresa.Cidade = Limpar(empresa.Cidade, 100, "Cidade");
        empresa.Estado = Limpar(empresa.Estado, 50, "Estado");
        empresa.Cep = Limpar(empresa.Cep, 15, "CEP");
        empresa.LogoUrl = Limpar(empresa.LogoUrl, 500, "Logo");
        empresa.NomeErp = Limpar(empresa.NomeErp, 60, "Nome do ERP");
        var fusoNormalizado = Infrastructure.Fusos.FusoHorarioEmpresa.Normalizar(
            string.IsNullOrWhiteSpace(empresa.FusoHorario) ? Infrastructure.Fusos.FusoHorarioEmpresa.Padrao : empresa.FusoHorario);
        if (fusoNormalizado is null) throw new RegraNegocioException("Fuso horário inválido.");
        empresa.FusoHorario = fusoNormalizado;
        if (empresa.Email is not null && !empresa.Email.Contains('@'))
            throw new RegraNegocioException("E-mail da empresa inválido.");
        if (empresa.LogoUrl is not null && !(empresa.LogoUrl.StartsWith("https://") || empresa.LogoUrl.StartsWith("http://") || empresa.LogoUrl.StartsWith('/')))
            throw new RegraNegocioException("A URL da logo deve começar com http://, https:// ou /.");

        PoliticaSenha.De(empresa).ValidarConfiguracao();

        empresa.AtualizadoEm = DateTime.UtcNow;
        if (!string.Equals(fusoAntes, empresa.FusoHorario, StringComparison.Ordinal))
            await RecalcularAutomacoesPeriodicasAsync(empresa, ct);
        await db.SaveChangesAsync(ct);
        Infrastructure.Fusos.FusoHorarioEmpresa.Invalidar(empresa.Id);
        modulos.Invalidar(empresa.Id); // a mudança de "vendas integradas ao ERP" vale já na próxima requisição
        return empresa;
    }

    /// <summary>
    /// O horário do gatilho "Periodicamente" é o relógio da conta: ao trocar o fuso, o mesmo HH:mm cai em outro instante
    /// e a próxima execução precisa ser recalculada.
    /// </summary>
    private async Task RecalcularAutomacoesPeriodicasAsync(Empresa empresa, CancellationToken ct)
    {
        var fuso = Infrastructure.Fusos.FusoHorarioEmpresa.Resolver(empresa.FusoHorario);
        var automacoes = await db.Automacoes.IgnoreQueryFilters()
            .Where(a => a.EmpresaId == empresa.Id && a.Ativo && !a.Excluida
                && a.Gatilho == TipoGatilho.Periodicamente && a.HorarioExecucao != null)
            .ToListAsync(ct);
        foreach (var a in automacoes)
            a.ProximaExecucao = Infrastructure.Fusos.FusoHorarioEmpresa.ProximaOcorrencia(a.HorarioExecucao!.Value, fuso);
    }

    private static string? Limpar(string? valor, int max, string campo)
    {
        var v = valor?.Trim();
        if (string.IsNullOrEmpty(v)) return null;
        if (v.Length > max) throw new RegraNegocioException($"{campo} deve ter no máximo {max} caracteres.");
        return v;
    }
}
