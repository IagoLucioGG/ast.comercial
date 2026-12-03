namespace AST.Comercial.Application.Interfaces;

/// <summary>Módulos habilitados para a empresa, derivados da configuração dela.</summary>
public sealed record ModulosEmpresa(bool VendasIntegradasErp, string? NomeErp)
{
    /// <summary>Com as vendas integradas ao ERP, o pedido nasce no ERP e o módulo Pedidos fica desativado.</summary>
    public bool PedidosAtivos => !VendasIntegradasErp;
}

public interface IModulosEmpresaServico
{
    /// <summary>Módulos da empresa. Em cache por alguns segundos.</summary>
    Task<ModulosEmpresa> ObterAsync(long empresaId, CancellationToken ct = default);

    /// <summary>Descarta o cache (chamado ao salvar os dados da empresa).</summary>
    void Invalidar(long empresaId);
}
