using AST.Comercial.Domain.Entidades;

namespace AST.Comercial.Application.Negocios;

/// <summary>
/// O que falta para um negócio poder ser ganho, conforme as regras do funil.
/// Função pura (sem banco): o serviço carrega os dados e chama aqui.
/// </summary>
public static class ValidadorGanharNegocio
{
    public static IReadOnlyList<string> Pendencias(Funil funil, Cliente cliente, bool temContatoPrincipal, int quantidadeItens)
    {
        var lista = new List<string>();

        if (funil.ExigirContatoAoGanhar && !temContatoPrincipal)
            lista.Add("Defina o contato principal do negócio.");

        if (funil.ExigirItensAoGanhar && quantidadeItens == 0)
            lista.Add("Adicione ao menos um produto ao negócio.");

        if (funil.ExigirDadosClienteAoGanhar)
        {
            if (!DocumentoFiscal.Valido(cliente.Documento))
                lista.Add(string.IsNullOrWhiteSpace(cliente.Documento)
                    ? "Informe o CNPJ do cliente."
                    : "O CNPJ/CPF do cliente é inválido.");

            var faltando = new List<string>();
            if (string.IsNullOrWhiteSpace(cliente.Endereco)) faltando.Add("endereço");
            if (string.IsNullOrWhiteSpace(cliente.Cidade)) faltando.Add("cidade");
            if (string.IsNullOrWhiteSpace(cliente.Estado)) faltando.Add("estado");
            if (string.IsNullOrWhiteSpace(cliente.Cep)) faltando.Add("CEP");
            if (faltando.Count > 0)
                lista.Add($"Complete o cadastro do cliente: {string.Join(", ", faltando)}.");
        }

        return lista;
    }
}
