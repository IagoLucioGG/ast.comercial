namespace AST.Comercial.Application.Interfaces;

/// <summary>Módulos habilitados para a empresa, derivados da configuração dela.</summary>
/// <param name="Desativados">Módulos que a empresa desligou (vale para todos, inclusive o Administrador).</param>
public sealed record ModulosEmpresa(bool VendasIntegradasErp, string? NomeErp, string[]? Desativados = null)
{
    /// <summary>Com as vendas integradas ao ERP, o pedido nasce no ERP e o módulo Pedidos fica desativado.</summary>
    public bool PedidosAtivos => Ativo(Domain.Autorizacao.ModulosSistema.Pedidos);

    /// <summary>Módulo ligado para a empresa. Pedidos também respeita a regra do ERP.</summary>
    public bool Ativo(string modulo)
        => !(modulo == Domain.Autorizacao.ModulosSistema.Pedidos && VendasIntegradasErp)
           && !(Desativados?.Contains(modulo) ?? false);
}

public interface IModulosEmpresaServico
{
    /// <summary>Módulos da empresa. Em cache por alguns segundos.</summary>
    Task<ModulosEmpresa> ObterAsync(long empresaId, CancellationToken ct = default);

    /// <summary>Descarta o cache (chamado ao salvar os dados da empresa).</summary>
    void Invalidar(long empresaId);
}
