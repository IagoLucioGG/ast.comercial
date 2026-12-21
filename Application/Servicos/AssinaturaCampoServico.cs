using AST.Comercial.Application.Campos;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Arquivos;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Servicos;

/// <summary>
/// Campos do tipo Assinatura. O desenho (PNG) vai para o <see cref="IArmazenamentoArquivos"/> como um <see cref="ArquivoCampo"/>;
/// o <c>ValorCampo</c> guarda o id do arquivo (<c>OpcoesValorIds</c>), o momento (<c>ValorDataHora</c>) e quem assinou (<c>UsuarioValor*</c>).
/// </summary>
public class AssinaturaCampoServico(AppDbContext db, IArmazenamentoArquivos armazenamento) : IAssinaturaCampoServico
{
    public const int TamanhoMaximoBytes = 512 * 1024;
    private static readonly byte[] CabecalhoPng = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Confere pelo conteúdo: assinatura de arquivo PNG, bloco IHDR e dimensões razoáveis (até 4000 x 2000).</summary>
    public static void ValidarPng(byte[] png)
    {
        if (png.Length == 0) throw new RegraNegocioException("Desenhe a assinatura antes de salvar.");
        if (png.Length > TamanhoMaximoBytes) throw new RegraNegocioException("A imagem da assinatura passa de 512 KB.");
        if (png.Length < 33 || !png.AsSpan(0, 8).SequenceEqual(CabecalhoPng) || System.Text.Encoding.ASCII.GetString(png, 12, 4) != "IHDR")
            throw new RegraNegocioException("A assinatura precisa ser uma imagem PNG.");
        var largura = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16, 4));
        var altura = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20, 4));
        if (largura is < 1 or > 4000 || altura is < 1 or > 2000) throw new RegraNegocioException("As dimensões da imagem da assinatura são inválidas.");
    }

    private Task<ValorCampo?> ValorAsync(EntidadeAlvo entidade, long registroId, long campoId, CancellationToken ct)
        => db.ValoresCampo.IgnoreQueryFilters()
            .FirstOrDefaultAsync(v => v.EmpresaId == db.EmpresaIdAtual && v.CampoId == campoId && v.EntidadeAlvo == entidade && v.RegistroId == registroId, ct);

    public async Task<AssinaturaValor> AssinarAsync(EntidadeAlvo entidade, long registroId, long campoId, byte[] png, CancellationToken ct = default)
    {
        var campo = await AnexoCampoServico.ExigirAcessoAsync(db, entidade, registroId, campoId, TipoCampo.Assinatura, alterar: true, ct);
        ValidarPng(png);

        var chave = $"{db.EmpresaIdAtual}/{Guid.NewGuid():N}";
        await using (var fluxo = new MemoryStream(png)) await armazenamento.SalvarAsync(chave, fluxo, ct);
        var arquivo = new ArquivoCampo
        {
            EmpresaId = db.EmpresaIdAtual, CampoId = campoId, NomeOriginal = "assinatura.png", TipoConteudo = "image/png",
            Tamanho = png.Length, ChaveArmazenamento = chave, EnviadoPorUsuarioId = db.UsuarioIdAtual,
        };
        db.ArquivosCampo.Add(arquivo);
        var substituidos = new List<ArquivoCampo>();
        var agora = DateTime.UtcNow;
        try
        {
            await db.SaveChangesAsync(ct);
            var vc = await ValorAsync(entidade, registroId, campoId, ct);
            if (vc is null)
            {
                vc = new ValorCampo { EmpresaId = db.EmpresaIdAtual, CampoId = campoId, CampoChave = campo.Chave, RegistroId = registroId, EntidadeAlvo = entidade };
                db.ValoresCampo.Add(vc);
            }
            else if (vc.Ativo && vc.OpcoesValorIds.Count > 0)
            {
                var antigos = vc.OpcoesValorIds.ToList();
                substituidos = await db.ArquivosCampo.Where(a => antigos.Contains(a.Id)).ToListAsync(ct);
                foreach (var s in substituidos) s.Ativo = false;
            }
            ConversorValorCampo.Limpar(vc);
            vc.OpcoesValorIds = [arquivo.Id];
            vc.ValorDataHora = agora;
            vc.UsuarioValorId = db.UsuarioIdAtual;
            vc.UsuarioValorNome = db.UsuarioNomeAtual;
            vc.Ativo = true;
            vc.AtualizadoEm = agora;
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            await armazenamento.ExcluirAsync(chave, CancellationToken.None);
            throw;
        }
        foreach (var s in substituidos) await armazenamento.ExcluirAsync(s.ChaveArmazenamento, ct);
        return new AssinaturaValor(arquivo.Id, agora, db.UsuarioIdAtual, db.UsuarioNomeAtual);
    }

    public async Task<ArquivoBaixado?> BaixarAsync(EntidadeAlvo entidade, long registroId, long campoId, CancellationToken ct = default)
    {
        await AnexoCampoServico.ExigirAcessoAsync(db, entidade, registroId, campoId, TipoCampo.Assinatura, alterar: false, ct);
        var vc = await ValorAsync(entidade, registroId, campoId, ct);
        if (vc is not { Ativo: true } || vc.OpcoesValorIds.Count == 0) return null;
        var id = vc.OpcoesValorIds[0];
        var arquivo = await db.ArquivosCampo.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id && a.CampoId == campoId, ct);
        if (arquivo is null) return null;
        var fluxo = await armazenamento.AbrirAsync(arquivo.ChaveArmazenamento, ct);
        return fluxo is null ? null : new ArquivoBaixado(fluxo, arquivo.NomeOriginal, arquivo.TipoConteudo, arquivo.Tamanho);
    }

    public async Task<bool> RemoverAsync(EntidadeAlvo entidade, long registroId, long campoId, CancellationToken ct = default)
    {
        var campo = await AnexoCampoServico.ExigirAcessoAsync(db, entidade, registroId, campoId, TipoCampo.Assinatura, alterar: true, ct);
        var vc = await ValorAsync(entidade, registroId, campoId, ct);
        if (vc is not { Ativo: true } || vc.OpcoesValorIds.Count == 0) return false;
        if (campo.Obrigatorio) throw new RegraNegocioException($"O campo \"{campo.Nome}\" é obrigatório: assine de novo para substituir.");
        var ids = vc.OpcoesValorIds.ToList();
        var arquivos = await db.ArquivosCampo.Where(a => ids.Contains(a.Id)).ToListAsync(ct);
        foreach (var a in arquivos) a.Ativo = false;
        ConversorValorCampo.Limpar(vc);
        vc.UsuarioValorId = null;
        vc.UsuarioValorNome = null;
        vc.Ativo = false;
        vc.AtualizadoEm = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        foreach (var a in arquivos) await armazenamento.ExcluirAsync(a.ChaveArmazenamento, ct);
        return true;
    }
}
