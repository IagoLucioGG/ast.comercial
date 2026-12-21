using AST.Comercial.Application.Interfaces;
using AST.Comercial.Application.Negocios;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Servicos;

/// <summary>
/// Calcula saúde, próxima atividade e etiquetas de vários negócios com poucas consultas.
/// Todas as consultas passam pelos filtros globais (empresa e escopo de visibilidade do usuário).
/// </summary>
public class IndicadoresNegocioServico(AppDbContext db, IFilaAutomacaoPublicador publicador) : IIndicadoresNegocioServico
{
    public const int MaximoPorConsulta = 500;

    public async Task<IReadOnlyList<IndicadorNegocioDto>> ObterAsync(IReadOnlyCollection<long> ids, CancellationToken ct = default)
    {
        var lista = ids.Distinct().Take(MaximoPorConsulta).ToList();
        if (lista.Count == 0) return [];
        var agora = DateTime.UtcNow;

        var negocios = await db.Negocios.AsNoTracking()
            .Where(n => lista.Contains(n.Id))
            .Select(n => new
            {
                n.Id, n.CriadoEm, n.AtualizadoEm, n.PrevisaoFechamento, n.FechadoEm, n.EtapaDesde,
                Prazo = n.Etapa.DiasParaExpirar,
                Tipo = n.Status == null ? (TipoStatusNegocio?)null : n.Status.TipoBase,
            })
            .ToListAsync(ct);
        if (negocios.Count == 0) return [];
        var visiveis = negocios.Select(n => n.Id).ToList();

        // Atividades respeitam o escopo de visibilidade de atividades do usuário.
        var atividades = await db.Atividades.AsNoTracking()
            .Where(a => a.NegocioId != null && visiveis.Contains(a.NegocioId.Value))
            .Select(a => new { NegocioId = a.NegocioId!.Value, a.Id, a.Titulo, Tipo = a.TipoAtividade != null ? a.TipoAtividade.Nome : "", a.DataVencimento, a.Concluida, a.ConcluidaEm, a.CriadoEm })
            .ToListAsync(ct);
        var porNegocio = atividades.ToLookup(a => a.NegocioId);

        var propostas = await db.Propostas.AsNoTracking()
            .Where(p => p.NegocioId != null && visiveis.Contains(p.NegocioId.Value) && !p.IsTemplate && p.UltimaRevisao)
            .Select(p => new { NegocioId = p.NegocioId!.Value, p.StatusResposta, p.DataExpiracao })
            .ToListAsync(ct);
        var propostasPorNegocio = propostas.ToLookup(p => p.NegocioId);

        var etiquetas = await CarregarEtiquetasAsync(visiveis, ct);

        var resultado = new List<IndicadorNegocioDto>(negocios.Count);
        foreach (var n in negocios)
        {
            var ativ = porNegocio[n.Id].ToList();
            var pendentes = ativ.Where(a => !a.Concluida).ToList();
            var atrasadas = pendentes.Count(a => a.DataVencimento is { } d && d < agora);
            var proxima = pendentes
                .Where(a => a.DataVencimento is null || a.DataVencimento >= agora)
                .OrderBy(a => a.DataVencimento ?? DateTime.MaxValue).ThenBy(a => a.Id)
                .FirstOrDefault();
            var proximaDto = proxima is null ? null : new ProximaAtividadeDto(proxima.Id, proxima.Titulo, proxima.DataVencimento, proxima.Tipo);
            var etq = etiquetas.TryGetValue(n.Id, out var e) ? e : [];

            var situacao = n.Tipo ?? (n.FechadoEm is null ? TipoStatusNegocio.Aberto : TipoStatusNegocio.Ganho);
            if (situacao == TipoStatusNegocio.Ganho)
            {
                resultado.Add(new IndicadorNegocioDto(n.Id, "Ganho", 100, nameof(NivelSaude.Bom), ["Negócio ganho."], 0, 0, proximaDto, etq, PrazoEtapa.DiasNaEtapa(n.EtapaDesde, agora), n.Prazo));
                continue;
            }
            if (situacao == TipoStatusNegocio.Perdido)
            {
                resultado.Add(new IndicadorNegocioDto(n.Id, "Perdido", 0, nameof(NivelSaude.Risco), ["Negócio perdido."], 0, 0, proximaDto, etq, PrazoEtapa.DiasNaEtapa(n.EtapaDesde, agora), n.Prazo));
                continue;
            }

            var ultima = new[] { n.AtualizadoEm ?? n.CriadoEm, n.CriadoEm }
                .Concat(ativ.Select(a => a.CriadoEm))
                .Concat(ativ.Where(a => a.ConcluidaEm != null).Select(a => a.ConcluidaEm!.Value))
                .Max();
            var props = propostasPorNegocio[n.Id].ToList();
            var saude = SaudeNegocio.Calcular(new EntradaSaude(
                agora, ultima, n.Prazo, atrasadas, proxima is not null, n.PrevisaoFechamento,
                props.Any(p => p.StatusResposta == StatusRespostaProposta.Recusada),
                props.Any(p => p.StatusResposta == StatusRespostaProposta.Aguardando && p.DataExpiracao is { } d && d < agora)));

            resultado.Add(new IndicadorNegocioDto(n.Id, "Aberto", saude.Percentual, saude.Nivel.ToString(), saude.Motivos,
                saude.DiasParado, atrasadas, proximaDto, etq,
                PrazoEtapa.DiasNaEtapa(n.EtapaDesde, agora), n.Prazo, PrazoEtapa.Vencido(n.EtapaDesde, n.Prazo, agora)));
        }
        return resultado;
    }

    public async Task<IReadOnlyDictionary<long, IReadOnlyDictionary<long, string>>> CamposCardAsync(
        IReadOnlyCollection<long> ids, IReadOnlyCollection<long> campoIds, CancellationToken ct = default)
    {
        var negocios = ids.Distinct().Take(MaximoPorConsulta).ToList();
        var campos = campoIds.Distinct().Take(CamposCardFunil.Maximo).ToList();
        if (negocios.Count == 0 || campos.Count == 0) return new Dictionary<long, IReadOnlyDictionary<long, string>>();
        var admin = db.PerfilAtual == PerfilUsuario.Administrador;
        // Campo com restrição de quem vê (usuários, equipes, perfis) não sai no card para quem não é administrador.
        var permitidos = await db.Campos.AsNoTracking()
            .Where(c => campos.Contains(c.Id) && c.EntidadeAlvo == EntidadeAlvo.Negocio && !c.Nativo && c.Visivel
                && (admin || c.VisivelParaUsuarios.Count + c.VisivelParaEquipes.Count + c.VisivelParaPerfis.Count == 0))
            .Select(c => new { c.Id, c.Tipo }).ToListAsync(ct);
        var tipos = permitidos.ToDictionary(c => c.Id, c => c.Tipo);
        if (tipos.Count == 0) return new Dictionary<long, IReadOnlyDictionary<long, string>>();
        var valores = await db.ValoresCampo.AsNoTracking()
            .Where(v => v.EntidadeAlvo == EntidadeAlvo.Negocio && negocios.Contains(v.RegistroId) && tipos.Keys.Contains(v.CampoId)
                && db.Negocios.Any(n => n.Id == v.RegistroId))
            .ToListAsync(ct);
        var cultura = System.Globalization.CultureInfo.GetCultureInfo("pt-BR");
        var resultado = new Dictionary<long, IReadOnlyDictionary<long, string>>();
        foreach (var porNegocio in valores.GroupBy(v => v.RegistroId))
        {
            var mapa = new Dictionary<long, string>();
            foreach (var porCampo in porNegocio.GroupBy(v => v.CampoId))
            {
                var textos = porCampo.Select(v => TextoDoValor(v, tipos[porCampo.Key], cultura)).Where(t => !string.IsNullOrWhiteSpace(t)).Distinct().ToList();
                if (textos.Count > 0) mapa[porCampo.Key] = string.Join(", ", textos);
            }
            if (mapa.Count > 0) resultado[porNegocio.Key] = mapa;
        }
        return resultado;
    }
    /// <summary>Texto curto do valor de um campo, para o card (listas e múltiplos valores viram "a, b").</summary>
    private static string? TextoDoValor(ValorCampo v, TipoCampo tipo, System.Globalization.CultureInfo cultura)
    {
        string? Curto(string? t) => t is { Length: > 120 } ? t[..119] + "…" : t;
        if (tipo is TipoCampo.Html or TipoCampo.Imagem) return null;
        if (v.ValorBooleano is { } b) return b ? "Sim" : "Não";
        if (v.ValorDataHora is { } d) return tipo == TipoCampo.DataHora ? d.ToString("dd/MM/yyyy HH:mm", cultura) : d.ToString("dd/MM/yyyy", cultura);
        if (v.ValorDecimal is { } m)
            return tipo switch
            {
                TipoCampo.Moeda => m.ToString("N2", cultura),
                TipoCampo.Percentagem => m.ToString("0.##", cultura) + "%",
                _ => m.ToString("0.##########", cultura),
            };
        if (v.ValorInteiro is { } i) return i.ToString(cultura);
        if (tipo == TipoCampo.MultiLista && !string.IsNullOrWhiteSpace(v.ValorTextoGrande))
        {
            try { return Curto(string.Join(", ", System.Text.Json.JsonSerializer.Deserialize<List<string>>(v.ValorTextoGrande) ?? [])); }
            catch (System.Text.Json.JsonException) { return Curto(v.ValorTextoGrande); }
        }
        return Curto(v.ValorTexto ?? v.ValorTextoGrande ?? v.OpcaoValorNome ?? v.UsuarioValorNome ?? v.ClienteValorNome ?? v.ProdutoValorNome);
    }
    public async Task<IReadOnlyList<EtiquetaResumoDto>> DefinirEtiquetasAsync(long negocioId, IReadOnlyCollection<long> etiquetaIds, CancellationToken ct = default)
    {
        var negocio = await db.Negocios.FirstOrDefaultAsync(n => n.Id == negocioId, ct)
            ?? throw new KeyNotFoundException($"Negócio {negocioId} não encontrado.");
        // Marca o negócio como editado: o escopo de edição do perfil vale também para as etiquetas (validado no SaveChanges).
        negocio.AtualizadoEm = DateTime.UtcNow;

        var desejadas = etiquetaIds.Distinct().ToList();
        if (desejadas.Count > 20) throw new RegraNegocioException("Um negócio pode ter no máximo 20 etiquetas.");
        // Confere "Vale para", grava os vínculos e emite "Etiqueta adicionada" / "Etiqueta removida".
        await new EtiquetasDoRegistro(db, publicador).DefinirAsync(EntidadeAlvo.Negocio, negocioId, desejadas, ct);
        return (await CarregarEtiquetasAsync([negocioId], ct)).GetValueOrDefault(negocioId) ?? [];
    }

    private async Task<Dictionary<long, IReadOnlyList<EtiquetaResumoDto>>> CarregarEtiquetasAsync(List<long> negocioIds, CancellationToken ct)
    {
        var linhas = await db.EtiquetasRegistro.AsNoTracking()
            .Where(r => r.EntidadeAlvo == EntidadeAlvo.Negocio && negocioIds.Contains(r.RegistroId) && r.Etiqueta.Ativo)
            .OrderBy(r => r.Etiqueta.Nome)
            .Select(r => new { r.RegistroId, r.EtiquetaId, r.Etiqueta.Nome, r.Etiqueta.Cor })
            .ToListAsync(ct);
        return linhas.GroupBy(l => l.RegistroId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<EtiquetaResumoDto>)g
                .DistinctBy(l => l.EtiquetaId)
                .Select(l => new EtiquetaResumoDto(l.EtiquetaId, l.Nome, l.Cor)).ToList());
    }
}
