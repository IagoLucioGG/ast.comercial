using System.Text.Json;
using AST.Comercial.Application.Dtos;
using AST.Comercial.Application.FormulariosExternos;
using AST.Comercial.Application.IntegracoesProntas;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Servicos;

/// <summary>Administração das conexões do RD Station: funil/etapa, responsável (fixo ou rodízio), etiqueta e mapeamento de campos.</summary>
public class RdStationServico(AppDbContext db, IConfiguration configuracao) : IRdStationServico
{
    private const int MaxRodizio = 50;
    private const int MaxMapeamentos = 60;
    private const int MaxConexoes = 20;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private string? UrlBase()
    {
        var url = configuracao["App:UrlPublica"];
        return Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" ? uri.GetLeftPart(UriPartial.Authority) : null;
    }

    public async Task<(string? UrlBase, IReadOnlyList<ConexaoRdStationDto> Conexoes)> ListarAsync(CancellationToken ct = default)
    {
        var lista = await db.ConexoesRdStation.AsNoTracking().OrderBy(c => c.Nome).ThenBy(c => c.Id).ToListAsync(ct);
        return (UrlBase(), lista.Select(Montar).ToList());
    }

    public async Task<ConexaoRdStationDto?> ObterAsync(long id, CancellationToken ct = default)
        => await db.ConexoesRdStation.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct) is { } c ? Montar(c) : null;

    public async Task<ConexaoRdStationDto> CriarAsync(ConexaoRdStationEntradaDto entrada, CancellationToken ct = default)
    {
        if (await db.ConexoesRdStation.CountAsync(ct) >= MaxConexoes) throw new RegraNegocioException($"São permitidas até {MaxConexoes} conexões do RD Station.");
        var c = new ConexaoRdStation { EmpresaId = db.EmpresaIdAtual, Token = FormularioExternoServico.NovoToken() };
        await AplicarAsync(c, entrada, ct);
        db.ConexoesRdStation.Add(c);
        await db.SaveChangesAsync(ct);
        return Montar(c);
    }

    public async Task<ConexaoRdStationDto?> AtualizarAsync(long id, ConexaoRdStationEntradaDto entrada, CancellationToken ct = default)
    {
        var c = await db.ConexoesRdStation.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (c is null) return null;
        await AplicarAsync(c, entrada, ct);
        await db.SaveChangesAsync(ct);
        return Montar(c);
    }

    public async Task<ConexaoRdStationDto?> DefinirHabilitadoAsync(long id, bool habilitado, CancellationToken ct = default)
    {
        var c = await db.ConexoesRdStation.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (c is null) return null;
        c.Habilitado = habilitado;
        await db.SaveChangesAsync(ct);
        return Montar(c);
    }

    public async Task<ConexaoRdStationDto?> RegenerarTokenAsync(long id, CancellationToken ct = default)
    {
        var c = await db.ConexoesRdStation.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (c is null) return null;
        c.Token = FormularioExternoServico.NovoToken();
        await db.SaveChangesAsync(ct);
        return Montar(c);
    }

    public async Task<bool> RemoverAsync(long id, CancellationToken ct = default)
    {
        var c = await db.ConexoesRdStation.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (c is null) return false;
        db.ConexoesRdStation.Remove(c);
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<CamposRdStationDto> CamposAsync(CancellationToken ct = default)
    {
        var destinos = new List<OpcaoRdDto>();
        foreach (var s in ValidacaoFormularioExterno.CamposSistema)
            destinos.Add(new(s.Chave, $"{Entidade(s.Entidade)}: {s.Rotulo}"));
        var campos = await db.Campos.AsNoTracking().Where(c => !c.Nativo).OrderBy(c => c.EntidadeAlvo).ThenBy(c => c.Nome).ToListAsync(ct);
        foreach (var c in campos.Where(ValidacaoFormularioExterno.Oferecivel))
            destinos.Add(new($"Campo.{c.Id}", $"{Entidade(c.EntidadeAlvo)}: {c.Nome}"));
        return new CamposRdStationDto(RdStationPayload.Origens, destinos, RdStationPayload.Padrao);
    }

    private static string Entidade(EntidadeAlvo e) => e switch
    {
        EntidadeAlvo.Cliente => "Cliente",
        EntidadeAlvo.PessoaContato => "Contato",
        EntidadeAlvo.Negocio => "Negócio",
        _ => e.ToString(),
    };

    // ------------------------------------------------------------------ validação

    private async Task AplicarAsync(ConexaoRdStation c, ConexaoRdStationEntradaDto e, CancellationToken ct)
    {
        var nome = e.Nome?.Trim();
        if (string.IsNullOrEmpty(nome)) throw new RegraNegocioException("Informe o nome da conexão.");
        if (nome.Length > 150) throw new RegraNegocioException("O nome aceita até 150 caracteres.");
        if (ValidacaoFormularioExterno.ErroHtml("nome", nome) is { } html) throw new RegraNegocioException(html);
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

        var mapeamento = await ValidarMapeamentoAsync(e.Mapeamento, ct);

        c.Nome = nome; c.FunilId = e.FunilId; c.EtapaId = e.EtapaId; c.ResponsavelId = responsavel; c.UsuariosRodizio = rodizio;
        c.EtiquetaId = e.EtiquetaId; c.Duplicados = duplicados;
        c.MapeamentoJson = JsonSerializer.Serialize(mapeamento, Json);
    }

    private async Task<List<MapeamentoRdDto>> ValidarMapeamentoAsync(List<MapeamentoRdDto>? entrada, CancellationToken ct)
    {
        var lista = (entrada ?? []).Select(m => new MapeamentoRdDto(m.Origem?.Trim() ?? "", m.Destino?.Trim() ?? "")).ToList();
        if (lista.Count == 0) return [.. RdStationPayload.Padrao];
        if (lista.Count > MaxMapeamentos) throw new RegraNegocioException($"O mapeamento aceita até {MaxMapeamentos} campos.");
        var idsCampo = new List<long>();
        foreach (var m in lista)
        {
            if (!RdStationPayload.OrigemValida(m.Origem)) throw new RegraNegocioException($"Campo do RD inválido: \"{m.Origem}\".");
            if (ValidacaoFormularioExterno.ObterSistema(m.Destino) is not null) continue;
            if (ValidacaoFormularioExterno.IdCampoPersonalizado(m.Destino) is { } id) idsCampo.Add(id);
            else throw new RegraNegocioException($"Campo do CRM inválido: \"{m.Destino}\".");
        }
        if (lista.Select(m => m.Destino).Distinct().Count() != lista.Count)
            throw new RegraNegocioException("Cada campo do CRM pode receber só um campo do RD.");
        if (idsCampo.Count > 0)
        {
            var campos = await db.Campos.AsNoTracking().Where(c => idsCampo.Contains(c.Id)).ToListAsync(ct);
            foreach (var id in idsCampo)
                if (campos.FirstOrDefault(c => c.Id == id) is not { } c || !ValidacaoFormularioExterno.Oferecivel(c))
                    throw new RegraNegocioException("Um dos campos personalizados escolhidos não existe ou não aceita preenchimento externo.");
        }
        return lista;
    }

    public static List<MapeamentoRdDto> LerMapeamento(string json)
    {
        try { return JsonSerializer.Deserialize<List<MapeamentoRdDto>>(json, Json) is { Count: > 0 } l ? l : [.. RdStationPayload.Padrao]; }
        catch (JsonException) { return [.. RdStationPayload.Padrao]; }
    }

    private static ConexaoRdStationDto Montar(ConexaoRdStation c) => new()
    {
        Id = c.Id, Nome = c.Nome, Habilitado = c.Habilitado, Token = c.Token, Caminho = $"/api/publico/rd-station/{c.Token}",
        FunilId = c.FunilId, EtapaId = c.EtapaId, ResponsavelId = c.ResponsavelId, UsuariosRodizio = [.. c.UsuariosRodizio],
        EtiquetaId = c.EtiquetaId, Duplicados = c.Duplicados.ToString(), Mapeamento = LerMapeamento(c.MapeamentoJson),
        TotalRecebidos = c.TotalRecebidos, UltimoRecebimentoEm = c.UltimoRecebimentoEm, UltimoErro = c.UltimoErro, UltimoErroEm = c.UltimoErroEm,
        CriadoEm = c.CriadoEm,
    };
}
