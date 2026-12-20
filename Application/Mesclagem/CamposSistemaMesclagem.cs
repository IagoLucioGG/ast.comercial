using AST.Comercial.Domain.Entidades;

namespace AST.Comercial.Application.Mesclagem;

internal enum TipoValorMesclagem { Texto, Booleano, Decimal, Data, Referencia }

/// <summary>Campo do sistema que o usuário pode escolher na tela de mesclagem (a propriedade da entidade e como mostrar).</summary>
/// <param name="Referencia">Para chaves estrangeiras: cadastro cujo nome é exibido (StatusCliente, Origem, Ramo, Porte, Usuario, Cliente, PessoaContato, Moeda).</param>
internal sealed record CampoSistemaMesclagem(string Propriedade, string Rotulo, TipoValorMesclagem Tipo = TipoValorMesclagem.Texto, string? Referencia = null);

internal static class CamposSistemaMesclagem
{
    private static readonly IReadOnlyList<CampoSistemaMesclagem> Cliente =
    [
        new(nameof(Domain.Entidades.Cliente.Nome), "Nome"),
        new(nameof(Domain.Entidades.Cliente.RazaoSocial), "Razão social"),
        new(nameof(Domain.Entidades.Cliente.Documento), "CNPJ/CPF"),
        new(nameof(Domain.Entidades.Cliente.Email), "E-mail"),
        new(nameof(Domain.Entidades.Cliente.Telefone), "Telefone"),
        new(nameof(Domain.Entidades.Cliente.Site), "Site"),
        new(nameof(Domain.Entidades.Cliente.InscricaoEstadual), "Inscrição estadual"),
        new(nameof(Domain.Entidades.Cliente.CodigoCnae), "CNAE"),
        new(nameof(Domain.Entidades.Cliente.Cep), "CEP"),
        new(nameof(Domain.Entidades.Cliente.Endereco), "Endereço"),
        new(nameof(Domain.Entidades.Cliente.Bairro), "Bairro"),
        new(nameof(Domain.Entidades.Cliente.Complemento), "Complemento"),
        new(nameof(Domain.Entidades.Cliente.Cidade), "Cidade"),
        new(nameof(Domain.Entidades.Cliente.Estado), "Estado"),
        new(nameof(Domain.Entidades.Cliente.Pais), "País"),
        new(nameof(Domain.Entidades.Cliente.Observacoes), "Observações"),
        new(nameof(Domain.Entidades.Cliente.StatusClienteId), "Status", TipoValorMesclagem.Referencia, "StatusCliente"),
        new(nameof(Domain.Entidades.Cliente.OrigemId), "Origem", TipoValorMesclagem.Referencia, "Origem"),
        new(nameof(Domain.Entidades.Cliente.RamoAtividadeId), "Ramo de atividade", TipoValorMesclagem.Referencia, "Ramo"),
        new(nameof(Domain.Entidades.Cliente.PorteEmpresaId), "Porte", TipoValorMesclagem.Referencia, "Porte"),
        new(nameof(Domain.Entidades.Cliente.ResponsavelId), "Responsável", TipoValorMesclagem.Referencia, "Usuario"),
    ];

    private static readonly IReadOnlyList<CampoSistemaMesclagem> Contato =
    [
        new(nameof(PessoaContato.Nome), "Nome"),
        new(nameof(PessoaContato.Email), "E-mail"),
        new(nameof(PessoaContato.Telefone), "Telefone"),
        new(nameof(PessoaContato.Cargo), "Cargo"),
        new(nameof(PessoaContato.Documento), "CPF"),
        new(nameof(PessoaContato.Decisor), "Decisor", TipoValorMesclagem.Booleano),
        new(nameof(PessoaContato.Observacoes), "Observações"),
    ];

    private static readonly IReadOnlyList<CampoSistemaMesclagem> Negocio =
    [
        new(nameof(Domain.Entidades.Negocio.Titulo), "Título"),
        new(nameof(Domain.Entidades.Negocio.Valor), "Valor", TipoValorMesclagem.Decimal),
        new(nameof(Domain.Entidades.Negocio.MoedaId), "Moeda", TipoValorMesclagem.Referencia, "Moeda"),
        new(nameof(Domain.Entidades.Negocio.PrevisaoFechamento), "Previsão de fechamento", TipoValorMesclagem.Data),
        new(nameof(Domain.Entidades.Negocio.ClienteId), "Cliente", TipoValorMesclagem.Referencia, "Cliente"),
        new(nameof(Domain.Entidades.Negocio.PessoaContatoId), "Contato principal", TipoValorMesclagem.Referencia, "PessoaContato"),
        new(nameof(Domain.Entidades.Negocio.ResponsavelId), "Responsável", TipoValorMesclagem.Referencia, "Usuario"),
    ];

    public static IReadOnlyList<CampoSistemaMesclagem> De(EntidadeAlvo tipo) => tipo switch
    {
        EntidadeAlvo.Cliente => Cliente,
        EntidadeAlvo.PessoaContato => Contato,
        EntidadeAlvo.Negocio => Negocio,
        _ => [],
    };
}
