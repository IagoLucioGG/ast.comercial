using AST.Comercial.Domain.Entidades;

namespace AST.Comercial.Application.Negocios;

/// <summary>
/// Regras de transição entre aberto, ganho e perdido.
/// Funções puras (sem banco): o serviço carrega os dados e chama aqui.
/// Cada função devolve a mensagem do bloqueio, ou null quando a operação é permitida.
/// </summary>
public static class RegrasFechamentoNegocio
{
    public const string UseAsAcoes =
        "Para ganhar, perder ou reabrir um negócio, use as ações Ganhar, Perder e Reabrir.";

    /// <summary>
    /// Situação do negócio. O tipo do status manda; sem status, FechadoEm decide.
    /// </summary>
    public static TipoStatusNegocio Situacao(TipoStatusNegocio? tipoStatus, DateTime? fechadoEm)
        => tipoStatus ?? (fechadoEm is null ? TipoStatusNegocio.Aberto : TipoStatusNegocio.Ganho);

    public static bool EstaAberto(TipoStatusNegocio? tipoStatus, DateTime? fechadoEm)
        => Situacao(tipoStatus, fechadoEm) == TipoStatusNegocio.Aberto;

    public static string? ValidarGanhar(TipoStatusNegocio situacao) => situacao switch
    {
        TipoStatusNegocio.Ganho => "Este negócio já está ganho.",
        TipoStatusNegocio.Perdido => "Este negócio está perdido. Reabra o negócio antes de ganhá-lo.",
        _ => null,
    };

    public static string? ValidarPerder(TipoStatusNegocio situacao, long? motivoPerdaId, bool funilExigeMotivo) => situacao switch
    {
        TipoStatusNegocio.Perdido => "Este negócio já está perdido.",
        TipoStatusNegocio.Ganho => "Este negócio está ganho. Reabra o negócio antes de perdê-lo.",
        _ when funilExigeMotivo && motivoPerdaId is null => "Este funil exige informar o motivo da perda.",
        _ => null,
    };

    /// <summary>O funil pode desligar "ganhar" e "perder" (opções do funil).</summary>
    public static string? ValidarPermissaoDoFunil(string? nomeFunil, bool podeGanhar, bool podePerder, bool ganhar)
    {
        if (ganhar && !podeGanhar) return $"O funil \"{nomeFunil}\" não permite ganhar negócios.";
        if (!ganhar && !podePerder) return $"O funil \"{nomeFunil}\" não permite perder negócios.";
        return null;
    }

    public static string? ValidarReabrir(TipoStatusNegocio situacao)
        => situacao == TipoStatusNegocio.Aberto ? "Este negócio já está aberto." : null;

    /// <summary>
    /// Confere uma edição comum (PATCH) do negócio. Ganhar, perder e reabrir só pelas ações próprias,
    /// para que as regras do funil, as automações e o envio ao ERP não sejam contornados.
    /// </summary>
    /// <param name="situacaoAntes">Situação antes da edição.</param>
    /// <param name="tipoStatusDepois">Tipo base do status depois da edição (null se ficou sem status).</param>
    public static string? ValidarEdicao(
        TipoStatusNegocio situacaoAntes, TipoStatusNegocio? tipoStatusDepois,
        DateTime? fechadoEmAntes, DateTime? fechadoEmDepois,
        long? motivoPerdaAntes, long? motivoPerdaDepois,
        bool etapaOuFunilMudou)
    {
        // Trocar entre status do mesmo tipo (ex.: dois status "abertos") é edição comum.
        if (tipoStatusDepois is not null && tipoStatusDepois != situacaoAntes)
            return UseAsAcoes;

        if (fechadoEmDepois != fechadoEmAntes)
            return UseAsAcoes;

        // O motivo pode ser corrigido num negócio perdido; nos outros casos, não se aplica.
        if (motivoPerdaDepois != motivoPerdaAntes && situacaoAntes != TipoStatusNegocio.Perdido)
            return "O motivo de perda só pode ser informado em negócio perdido.";

        if (etapaOuFunilMudou && situacaoAntes != TipoStatusNegocio.Aberto)
            return "Negócio fechado não muda de etapa nem de funil. Reabra o negócio antes.";

        return null;
    }
}
