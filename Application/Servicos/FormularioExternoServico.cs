using System.Security.Cryptography;
using AST.Comercial.Application.Dtos;
using AST.Comercial.Application.FormulariosExternos;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Servicos;

/// <summary>Administração dos formulários externos: cadastro, ativação, campos disponíveis e lista de envios.</summary>
public class FormularioExternoServico(AppDbContext db, IConfiguration configuracao) : IFormularioExternoServico
{
    private const int MaxRodizio = 50;

    /// <summary>256 bits aleatórios em base64url (43 caracteres): impossível de adivinhar, seguro em URL.</summary>
    public static string NovoToken()
        => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).Replace('+', '-').Replace('/', '_').TrimEnd('=');

    private string? UrlBase()
    {
        var url = configuracao["App:UrlPublica"];
        return Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" ? uri.GetLeftPart(UriPartial.Authority) : null;
    }

    public async Task<FormulariosExternosListaDto> ListarAsync(CancellationToken ct = default)
    {
        var formularios = await db.FormulariosExternos.AsNoTracking().Include(f => f.Campos.OrderBy(c => c.Ordem))
            .OrderBy(f => f.Nome).ThenBy(f => f.Id).ToListAsync(ct);
        return new FormulariosExternosListaDto(UrlBase(), await MontarAsync(formularios, ct));
    }

    public async Task<FormularioExternoDto?> ObterAsync(long id, CancellationToken ct = default)
    {
        var f = await db.FormulariosExternos.AsNoTracking().Include(x => x.Campos.OrderBy(c => c.Ordem)).FirstOrDefaultAsync(x => x.Id == id, ct);
        return f is null ? null : (await MontarAsync([f], ct))[0];
    }

    public async Task<FormularioExternoDto> CriarAsync(FormularioExternoEntradaDto entrada, CancellationToken ct = default)
    {
        var f = new FormularioExterno { EmpresaId = db.EmpresaIdAtual, Token = NovoToken() };
        await AplicarAsync(f, entrada, ct);
        db.FormulariosExternos.Add(f);
        await db.SaveChangesAsync(ct);
        return (await ObterAsync(f.Id, ct))!;
    }

    public async Task<FormularioExternoDto?> AtualizarAsync(long id, FormularioExternoEntradaDto entrada, CancellationToken ct = default)
    {
        var f = await db.FormulariosExternos.Include(x => x.Campos).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (f is null) return null;
        await AplicarAsync(f, entrada, ct);
        await db.SaveChangesAsync(ct);
        return await ObterAsync(id, ct);
    }

    public async Task<FormularioExternoDto?> DefinirHabilitadoAsync(long id, bool habilitado, CancellationToken ct = default)
    {
        var f = await db.FormulariosExternos.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (f is null) return null;
        f.Habilitado = habilitado;
        await db.SaveChangesAsync(ct);
        return await ObterAsync(id, ct);
    }

    public async Task<bool> RemoverAsync(long id, CancellationToken ct = default)
    {
        var f = await db.FormulariosExternos.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (f is null) return false;
        // Exclusão lógica, como nos demais cadastros: o link público para de responder na hora.
        f.Ativo = false;
        f.Habilitado = false;
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<IReadOnlyList<CampoDisponivelFormularioExternoDto>> CamposDisponiveisAsync(CancellationToken ct = default)
    {
        var lista = ValidacaoFormularioExterno.CamposSistema
            .Select(c => new CampoDisponivelFormularioExternoDto(c.Chave, c.Entidade.ToString(), c.Rotulo, c.Tipo.ToString(), false,
                c.Chave == "Cliente.Nome", c.Chave == "Cliente.Nome"))
            .ToList();
        var campos = await db.Campos.AsNoTracking()
            .Where(c => !c.Nativo && c.Formula == null
                && (c.EntidadeAlvo == EntidadeAlvo.Cliente || c.EntidadeAlvo == EntidadeAlvo.PessoaContato || c.EntidadeAlvo == EntidadeAlvo.Negocio))
            .OrderBy(c => c.EntidadeAlvo).ThenBy(c => c.Ordem).ThenBy(c => c.Id).ToListAsync(ct);
        lista.AddRange(campos.Where(ValidacaoFormularioExterno.Oferecivel)
            .Select(c => new CampoDisponivelFormularioExternoDto($"Campo.{c.Id}", c.EntidadeAlvo.ToString(), c.Nome, c.Tipo.ToString(), true, c.Obrigatorio, false)));
        return lista;
    }

    public async Task<IReadOnlyList<EnvioFormularioExternoDto>?> EnviosAsync(long id, int top, CancellationToken ct = default)
    {
        if (!await db.FormulariosExternos.AnyAsync(f => f.Id == id, ct)) return null;
        top = Math.Clamp(top, 1, 200);
        return await db.EnviosFormularioExterno.AsNoTracking().Where(e => e.FormularioExternoId == id)
            .OrderByDescending(e => e.CriadoEm).ThenByDescending(e => e.Id).Take(top)
            .Select(e => new EnvioFormularioExternoDto(e.Id, e.CriadoEm, e.ClienteId, e.ClienteNome, e.ClienteNovo, e.PessoaContatoId, e.NegocioId, e.NegocioTitulo))
            .ToListAsync(ct);
    }

    // ------------------------------------------------------------------ montagem

    private async Task<IReadOnlyList<FormularioExternoDto>> MontarAsync(IReadOnlyList<FormularioExterno> formularios, CancellationToken ct)
    {
        if (formularios.Count == 0) return [];
        var ids = formularios.Select(f => f.Id).ToList();
        var campoIds = formularios.SelectMany(f => f.Campos).Where(c => c.CampoId != null).Select(c => c.CampoId!.Value).Distinct().ToList();
        var personalizados = await db.Campos.AsNoTracking().Where(c => campoIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
        var totais = await db.EnviosFormularioExterno.AsNoTracking().Where(e => ids.Contains(e.FormularioExternoId))
            .GroupBy(e => e.FormularioExternoId)
            .Select(g => new { Id = g.Key, Total = g.Count(), Ultimo = g.Max(e => e.CriadoEm) })
            .ToDictionaryAsync(x => x.Id, ct);

        return formularios.Select(f =>
        {
            var campos = new List<CampoFormularioExternoDto>();
            foreach (var c in f.Campos.OrderBy(c => c.Ordem).ThenBy(c => c.Id))
            {
                if (c.CampoId is { } cid)
                {
                    if (!personalizados.TryGetValue(cid, out var pc)) continue;
                    campos.Add(new($"Campo.{cid}", c.Entidade.ToString(), pc.Nome, c.Rotulo, pc.Tipo.ToString(), c.Obrigatorio || pc.Obrigatorio, pc.Obrigatorio));
                }
                else if (ValidacaoFormularioExterno.ObterSistema($"{c.Entidade}.{c.NomeCampoFixo}") is { } s)
                    campos.Add(new(s.Chave, c.Entidade.ToString(), s.Rotulo, c.Rotulo, s.Tipo.ToString(), c.Obrigatorio, s.Chave == "Cliente.Nome"));
            }
            totais.TryGetValue(f.Id, out var t);
            return new FormularioExternoDto
            {
                Id = f.Id, Nome = f.Nome, Token = f.Token, Habilitado = f.Habilitado, Titulo = f.Titulo, Introducao = f.Introducao,
                MensagemAgradecimento = f.MensagemAgradecimento, UrlRedirecionamento = f.UrlRedirecionamento,
                FunilId = f.FunilId, EtapaId = f.EtapaId, ResponsavelId = f.ResponsavelId, UsuariosRodizio = [.. f.UsuariosRodizio],
                EtiquetaId = f.EtiquetaId, Duplicados = f.Duplicados.ToString(), Campos = campos,
                TotalEnvios = t?.Total ?? 0, UltimoEnvioEm = t?.Ultimo, CriadoEm = f.CriadoEm,
            };
        }).ToList();
    }

    // ------------------------------------------------------------------ validação do cadastro

    private async Task AplicarAsync(FormularioExterno f, FormularioExternoEntradaDto e, CancellationToken ct)
    {
        var nome = Texto(e.Nome);
        if (nome is null) throw new RegraNegocioException("Informe o nome do formulário.");
        if (nome.Length > 150) throw new RegraNegocioException("O nome aceita até 150 caracteres.");
        var titulo = Texto(e.Titulo) ?? nome;
        if (titulo.Length > 200) throw new RegraNegocioException("O título aceita até 200 caracteres.");
        var introducao = Texto(e.Introducao, true);
        var agradecimento = Texto(e.MensagemAgradecimento, true);
        if (introducao?.Length > 2000 || agradecimento?.Length > 2000) throw new RegraNegocioException("Os textos aceitam até 2000 caracteres.");
        foreach (var (rot, t) in new[] { ("título", titulo), ("introdução", introducao), ("mensagem de agradecimento", agradecimento), ("nome", nome) })
            if (t is not null && ValidacaoFormularioExterno.ErroHtml(rot, t) is { } h) throw new RegraNegocioException(h);

        var redireciona = Texto(e.UrlRedirecionamento);
        if (redireciona is not null
            && (redireciona.Length > 500 || !Uri.TryCreate(redireciona, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https")))
            throw new RegraNegocioException("O endereço de redirecionamento precisa começar com http:// ou https://.");

        if (!await db.Funis.AnyAsync(x => x.Id == e.FunilId, ct)) throw new RegraNegocioException("Escolha o funil do negócio.");
        if (!await db.EtapasFunil.AnyAsync(x => x.Id == e.EtapaId && x.FunilId == e.FunilId, ct))
            throw new RegraNegocioException("A etapa escolhida não pertence ao funil.");
        if (e.EtiquetaId is { } etq && !await db.Etiquetas.AnyAsync(x => x.Id == etq, ct))
            throw new RegraNegocioException("A etiqueta escolhida não existe.");

        var rodizio = (e.UsuariosRodizio ?? []).Distinct().ToList();
        long? responsavel = null;
        if (rodizio.Count > MaxRodizio) throw new RegraNegocioException($"O rodízio aceita até {MaxRodizio} usuários.");
        if (rodizio.Count > 0)
        {
            var validos = await db.Usuarios.Where(u => rodizio.Contains(u.Id) && u.Ativo && u.Tipo == TipoUsuario.Normal).Select(u => u.Id).ToListAsync(ct);
            if (validos.Count != rodizio.Count) throw new RegraNegocioException("Há usuário do rodízio inexistente ou inativo.");
        }
        else
        {
            if (e.ResponsavelId is not { } r) throw new RegraNegocioException("Escolha o responsável ou os usuários do rodízio.");
            if (!await db.Usuarios.AnyAsync(u => u.Id == r && u.Ativo && u.Tipo == TipoUsuario.Normal, ct))
                throw new RegraNegocioException("O responsável escolhido não existe ou está inativo.");
            responsavel = r;
        }

        var duplicados = DuplicadosFormularioExterno.UsarExistente;
        if (!string.IsNullOrWhiteSpace(e.Duplicados) && !Enum.TryParse(e.Duplicados, true, out duplicados))
            throw new RegraNegocioException("Escolha o que fazer com cadastros duplicados.");

        var campos = await ValidarCamposAsync(e.Campos ?? [], ct);

        f.Nome = nome; f.Titulo = titulo; f.Introducao = introducao; f.MensagemAgradecimento = agradecimento; f.UrlRedirecionamento = redireciona;
        f.FunilId = e.FunilId; f.EtapaId = e.EtapaId; f.ResponsavelId = responsavel; f.UsuariosRodizio = rodizio;
        f.EtiquetaId = e.EtiquetaId; f.Duplicados = duplicados;
        if (e.Habilitado is { } h2) f.Habilitado = h2;

        if (f.Id != 0) db.CamposFormularioExterno.RemoveRange(f.Campos);
        f.Campos = campos;
        foreach (var c in campos) c.EmpresaId = db.EmpresaIdAtual;
    }

    private async Task<List<CampoFormularioExterno>> ValidarCamposAsync(List<CampoFormularioExternoEntradaDto> entrada, CancellationToken ct)
    {
        if (entrada.Count == 0) throw new RegraNegocioException("Escolha ao menos um campo para o formulário.");
        if (entrada.Count > ValidacaoFormularioExterno.MaxCampos)
            throw new RegraNegocioException($"O formulário aceita até {ValidacaoFormularioExterno.MaxCampos} campos.");
        var chaves = entrada.Select(c => c.Chave?.Trim() ?? "").ToList();
        if (chaves.Distinct().Count() != chaves.Count) throw new RegraNegocioException("Há campo repetido no formulário.");

        var idsPersonalizados = chaves.Select(ValidacaoFormularioExterno.IdCampoPersonalizado).Where(i => i != null).Select(i => i!.Value).ToList();
        var personalizados = await db.Campos.AsNoTracking().Where(c => idsPersonalizados.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);

        var resultado = new List<CampoFormularioExterno>();
        for (var i = 0; i < entrada.Count; i++)
        {
            var chave = chaves[i];
            var rotulo = Texto(entrada[i].Rotulo);
            if (rotulo?.Length > 150) throw new RegraNegocioException("O rótulo de um campo aceita até 150 caracteres.");
            if (rotulo is not null && ValidacaoFormularioExterno.ErroHtml("rótulo", rotulo) is { } h) throw new RegraNegocioException(h);

            if (ValidacaoFormularioExterno.IdCampoPersonalizado(chave) is { } id)
            {
                if (!personalizados.TryGetValue(id, out var pc) || !ValidacaoFormularioExterno.Oferecivel(pc))
                    throw new RegraNegocioException("Há campo que não existe ou não pode ser usado em formulário externo.");
                resultado.Add(new CampoFormularioExterno
                {
                    Entidade = pc.EntidadeAlvo, CampoId = pc.Id, Rotulo = rotulo ?? pc.Nome,
                    Obrigatorio = entrada[i].Obrigatorio || pc.Obrigatorio, Ordem = i,
                });
            }
            else if (ValidacaoFormularioExterno.ObterSistema(chave) is { } s)
            {
                resultado.Add(new CampoFormularioExterno
                {
                    Entidade = s.Entidade, NomeCampoFixo = s.Nome, Rotulo = rotulo ?? s.Rotulo,
                    Obrigatorio = entrada[i].Obrigatorio || chave == "Cliente.Nome", Ordem = i,
                });
            }
            else throw new RegraNegocioException("Há campo que não existe ou não pode ser usado em formulário externo.");
        }

        if (!chaves.Contains("Cliente.Nome")) throw new RegraNegocioException("O nome do cliente é obrigatório no formulário.");
        if (chaves.Any(c => c.StartsWith("PessoaContato.", StringComparison.Ordinal)) && !chaves.Contains("PessoaContato.Nome"))
            throw new RegraNegocioException("Para pedir dados do contato, inclua o nome do contato.");

        // Campo obrigatório no cadastro e fora do formulário faria todo envio falhar.
        var obrigatorios = await db.Campos.AsNoTracking()
            .Where(c => !c.Nativo && c.Obrigatorio && c.Formula == null
                && (c.EntidadeAlvo == EntidadeAlvo.Cliente || c.EntidadeAlvo == EntidadeAlvo.PessoaContato || c.EntidadeAlvo == EntidadeAlvo.Negocio))
            .ToListAsync(ct);
        var faltando = obrigatorios.Where(ValidacaoFormularioExterno.Oferecivel).Where(c => !idsPersonalizados.Contains(c.Id)).Select(c => c.Nome).ToList();
        if (faltando.Count > 0)
            throw new RegraNegocioException($"O campo \"{faltando[0]}\" é obrigatório no cadastro e precisa estar no formulário.");
        return resultado;
    }

    private static string? Texto(string? s, bool multilinha = false)
    {
        if (s is null) return null;
        var t = ValidacaoFormularioExterno.Limpar(s, multilinha);
        return t.Length == 0 ? null : t;
    }
}
