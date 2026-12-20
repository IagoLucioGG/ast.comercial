using AST.Comercial.Application.Campos;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Arquivos;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Servicos;

/// <summary>
/// Campos do tipo Anexo. A ligação arquivo ↔ registro fica no <c>ValorCampo.OpcoesValorIds</c> do campo (como na MultiLista),
/// então mesclar registros (mover valores) leva os arquivos junto. Os bytes ficam no <see cref="IArmazenamentoArquivos"/>.
/// </summary>
public class AnexoCampoServico(AppDbContext db, IArmazenamentoArquivos armazenamento) : IAnexoCampoServico
{
    private static ArquivoCampoDto Dto(ArquivoCampo a) => new(a.Id, a.NomeOriginal, a.Tamanho, a.TipoConteudo);

    /// <summary>Registro visível, campo Anexo da entidade e permissão do usuário (ver e, se for alterar, editar e não estar bloqueado).</summary>
    private Task<Campo> ExigirAcessoAsync(EntidadeAlvo entidade, long registroId, long campoId, bool alterar, CancellationToken ct)
        => ExigirAcessoAsync(db, entidade, registroId, campoId, TipoCampo.Anexo, alterar, ct);

    /// <summary>Mesma conferência para os campos que guardam arquivo (Anexo e Assinatura).</summary>
    internal static async Task<Campo> ExigirAcessoAsync(AppDbContext db, EntidadeAlvo entidade, long registroId, long campoId, TipoCampo tipo, bool alterar, CancellationToken ct)
    {
        await ValorCampoRegistroServico.ExigirRegistroAsync(db, entidade, registroId, ct);
        await ValorCampoRegistroServico.ExigirAcessoUsuarioEquipeAsync(db, entidade, registroId, alterar, ct);
        var campo = await db.Campos.AsNoTracking().FirstOrDefaultAsync(c => c.Id == campoId && c.EntidadeAlvo == entidade && c.Tipo == tipo && !c.Nativo, ct)
            ?? throw new KeyNotFoundException($"Campo {campoId} não encontrado.");
        var quem = db.QuemAcessaAtual;
        if (!PermissoesCampo.PodeVer(campo, quem) || (await VisibilidadeSecoes.CamposOcultosAsync(db, entidade, quem, ct)).Contains(campoId))
            throw new AcessoNegadoException($"Você não tem acesso ao campo \"{campo.Nome}\".");
        if (!alterar) return campo;

        if (!PermissoesCampo.PodeEditar(campo, quem)) throw new AcessoNegadoException($"Você não pode editar o campo \"{campo.Nome}\".");
        if (entidade == EntidadeAlvo.Proposta) await Propostas.RevisoesProposta.ExigirUltimaAsync(db, registroId, ct);
        var estados = await new Infrastructure.Formulas.AvaliadorCondicoesCampo(db).AvaliarAsync(entidade, registroId, db.EmpresaIdAtual, ct);
        if (estados.TryGetValue(campo.Chave, out var estado) && estado.Bloqueado)
            throw new RegraNegocioException($"O campo \"{campo.Nome}\" está bloqueado para edição neste registro.");
        return campo;
    }

    private Task<ValorCampo?> ValorAsync(EntidadeAlvo entidade, long registroId, long campoId, CancellationToken ct)
        => db.ValoresCampo.IgnoreQueryFilters()
            .FirstOrDefaultAsync(v => v.EmpresaId == db.EmpresaIdAtual && v.CampoId == campoId && v.EntidadeAlvo == entidade && v.RegistroId == registroId, ct);

    public async Task<ArquivoCampoDto> EnviarAsync(EntidadeAlvo entidade, long registroId, long campoId, string? nomeOriginal, Stream conteudo, CancellationToken ct = default)
    {
        var campo = await ExigirAcessoAsync(entidade, registroId, campoId, alterar: true, ct);

        // Validação pelo conteúdo real: lê o início do arquivo e confere o formato contra a extensão.
        var cabecalho = new byte[ValidadorArquivo.BytesDeCabecalho];
        conteudo.Position = 0;
        var lidos = 0;
        while (lidos < cabecalho.Length)
        {
            var n = await conteudo.ReadAsync(cabecalho.AsMemory(lidos), ct);
            if (n == 0) break;
            lidos += n;
        }
        var aprovado = ValidadorArquivo.Validar(nomeOriginal, cabecalho.AsSpan(0, lidos), conteudo.Length, conteudo, campo.ArquivoTamanhoMaximoMb, campo.ArquivoTiposPermitidos);

        var vc = await ValorAsync(entidade, registroId, campoId, ct);
        var atuais = vc is { Ativo: true } ? vc.OpcoesValorIds.ToList() : [];
        if (campo.PermiteMultiplosValores && atuais.Count >= ConversorValorCampo.MaximoValoresPorCampo)
            throw new RegraNegocioException($"O campo \"{campo.Nome}\" aceita no máximo {ConversorValorCampo.MaximoValoresPorCampo} arquivos.");

        var chave = $"{db.EmpresaIdAtual}/{Guid.NewGuid():N}";
        conteudo.Position = 0;
        await armazenamento.SalvarAsync(chave, conteudo, ct);
        var arquivo = new ArquivoCampo
        {
            EmpresaId = db.EmpresaIdAtual, CampoId = campoId, NomeOriginal = aprovado.NomeOriginal, TipoConteudo = aprovado.TipoConteudo,
            Tamanho = conteudo.Length, ChaveArmazenamento = chave, EnviadoPorUsuarioId = db.UsuarioIdAtual,
        };
        db.ArquivosCampo.Add(arquivo);
        var substituidos = new List<ArquivoCampo>();
        try
        {
            await db.SaveChangesAsync(ct); // precisa do id do arquivo para ligar ao valor

            if (!campo.PermiteMultiplosValores && atuais.Count > 0)
            {
                // Campo de um arquivo só: o novo substitui o antigo.
                substituidos = await db.ArquivosCampo.Where(a => atuais.Contains(a.Id)).ToListAsync(ct);
                foreach (var s in substituidos) s.Ativo = false;
                atuais.Clear();
            }
            atuais.Add(arquivo.Id);
            if (vc is null)
            {
                vc = new ValorCampo { EmpresaId = db.EmpresaIdAtual, CampoId = campoId, CampoChave = campo.Chave, RegistroId = registroId, EntidadeAlvo = entidade };
                db.ValoresCampo.Add(vc);
            }
            await GravarListaAsync(vc, atuais, ct);
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            await armazenamento.ExcluirAsync(chave, CancellationToken.None);
            throw;
        }
        foreach (var s in substituidos) await armazenamento.ExcluirAsync(s.ChaveArmazenamento, ct);
        return Dto(arquivo);
    }

    /// <summary>Guarda a lista de ids no valor e os nomes (JSON) para fórmulas e integrações; lista vazia desativa o valor.</summary>
    private async Task GravarListaAsync(ValorCampo vc, List<long> ids, CancellationToken ct)
    {
        ConversorValorCampo.Limpar(vc);
        if (ids.Count == 0) { vc.Ativo = false; vc.AtualizadoEm = DateTime.UtcNow; return; }
        var nomes = await db.ArquivosCampo.Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => a.NomeOriginal, ct);
        vc.OpcoesValorIds = ids;
        vc.ValorTextoGrande = ConversorValorCampo.RotulosJson(ids.Where(nomes.ContainsKey).Select(i => nomes[i]));
        vc.Ativo = true;
        vc.AtualizadoEm = DateTime.UtcNow;
    }

    public async Task<ArquivoBaixado?> BaixarAsync(EntidadeAlvo entidade, long registroId, long campoId, long arquivoId, CancellationToken ct = default)
    {
        await ExigirAcessoAsync(entidade, registroId, campoId, alterar: false, ct);
        var vc = await ValorAsync(entidade, registroId, campoId, ct);
        if (vc is not { Ativo: true } || !vc.OpcoesValorIds.Contains(arquivoId)) return null;
        var arquivo = await db.ArquivosCampo.AsNoTracking().FirstOrDefaultAsync(a => a.Id == arquivoId && a.CampoId == campoId, ct);
        if (arquivo is null) return null;
        var fluxo = await armazenamento.AbrirAsync(arquivo.ChaveArmazenamento, ct);
        return fluxo is null ? null : new ArquivoBaixado(fluxo, arquivo.NomeOriginal, arquivo.TipoConteudo, arquivo.Tamanho);
    }

    public async Task<bool> RemoverAsync(EntidadeAlvo entidade, long registroId, long campoId, long arquivoId, CancellationToken ct = default)
    {
        var campo = await ExigirAcessoAsync(entidade, registroId, campoId, alterar: true, ct);
        var vc = await ValorAsync(entidade, registroId, campoId, ct);
        if (vc is not { Ativo: true } || !vc.OpcoesValorIds.Contains(arquivoId)) return false;
        if (campo.Obrigatorio && vc.OpcoesValorIds.Count == 1)
            throw new RegraNegocioException($"O campo \"{campo.Nome}\" é obrigatório: envie o novo arquivo para substituir este.");
        var arquivo = await db.ArquivosCampo.FirstOrDefaultAsync(a => a.Id == arquivoId, ct);
        await GravarListaAsync(vc, vc.OpcoesValorIds.Where(i => i != arquivoId).ToList(), ct);
        if (arquivo is not null) arquivo.Ativo = false;
        await db.SaveChangesAsync(ct);
        if (arquivo is not null) await armazenamento.ExcluirAsync(arquivo.ChaveArmazenamento, ct);
        return true;
    }
}
