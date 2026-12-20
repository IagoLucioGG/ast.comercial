namespace AST.Comercial.Application.Dtos;

/// <summary>O que um usuário tem como responsável e ainda está em andamento (a "carteira" dele).</summary>
public record CarteiraUsuarioDto(int Clientes, int NegociosAbertos, int AtividadesAbertas, int PropostasAbertas)
{
    public int Total => Clientes + NegociosAbertos + AtividadesAbertas + PropostasAbertas;
}

/// <summary>Corpo da transferência: o usuário que recebe e quais tipos de registro passam para ele.</summary>
public class TransferirCarteiraRequest
{
    public long? DestinoId { get; set; }
    public bool Clientes { get; set; }
    public bool Negocios { get; set; }
    public bool Atividades { get; set; }
    public bool Propostas { get; set; }
}

public record ResultadoTransferenciaDto(int Clientes, int Negocios, int Atividades, int Propostas)
{
    public int Total => Clientes + Negocios + Atividades + Propostas;
}
