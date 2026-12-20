using AST.Comercial.Application.Clientes;

namespace AST.Comercial.Tests.Integracao;

/// <summary>
/// Consulta de CNPJ dos testes (sem internet): 11.222.333/0001-81 existe, 11.444.777/0001-61 não existe e
/// qualquer outro CNPJ válido simula o serviço externo fora do ar.
/// </summary>
public sealed class CnpjFalso : ICnpjConsulta
{
    public const string Existe = "11222333000181";
    public const string NaoExiste = "11444777000161";
    public const string ForaDoAr = "00000000000191";

    public Task<DadosCnpjDto?> ConsultarAsync(string cnpjSomenteDigitos, CancellationToken ct = default) => cnpjSomenteDigitos switch
    {
        Existe => Task.FromResult<DadosCnpjDto?>(new DadosCnpjDto("EMPRESA EXEMPLO LTDA", "Exemplo Tech", "contato@exemplo.com.br",
            "(11) 3333-4444", "01310-100", "AVENIDA PAULISTA, 1000", "SAO PAULO", "SP", "ATIVA")),
        NaoExiste => Task.FromResult<DadosCnpjDto?>(null),
        _ => throw new ConsultaCnpjIndisponivelException("Serviço de CNPJ fora do ar (teste)."),
    };
}
