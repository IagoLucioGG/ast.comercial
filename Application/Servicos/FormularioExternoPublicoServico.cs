using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AST.Comercial.Application.Campos;
using AST.Comercial.Application.Clientes;
using AST.Comercial.Application.Dtos;
using AST.Comercial.Application.FormulariosExternos;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Application.Negocios;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.AspNetCore.OData.Deltas;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Servicos;

/// <summary>
/// Página pública do formulário externo. A empresa vem do token do formulário (não há usuário logado).
/// Cria cliente, contato e negócio pelos mesmos serviços das telas, para valer as regras, os eventos de
/// automação ("Criado") e a auditoria de sempre, tudo numa transação.
/// </summary>
public partial class FormularioExternoPublicoServico(
    AppDbContext db, IClienteServico clientes, IPessoaContatoServico contatos, INegocioServico negocios,
    IAtividadeServico atividades, IValorCampoRegistroServico valoresCampo, IFilaAutomacaoPublicador publicador) : IFormularioExternoPublicoServico
{
    [GeneratedRegex(@"^[A-Za-z0-9_\-]{20,100}$")]
    private static partial Regex TokenRegex();

    private const string MensagemPadrao = "Recebemos suas informações. Obrigado!";

    /// <summary>Um campo do formulário já cruzado com o campo do sistema ou personalizado.</summary>
    private sealed record CampoResolvido(string Chave, string Rotulo, bool Obrigatorio, EntidadeAlvo Entidade, CampoSistema? Sistema, Campo? Personalizado)
    {
        public TipoCampo Tipo => Sistema?.Tipo ?? Personalizado!.Tipo;
    }

    private sealed record Contexto(FormularioExterno Formulario, Empresa Empresa, List<CampoResolvido> Campos);

    private async Task<Contexto?> ResolverAsync(string? token, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(token) || !TokenRegex().IsMatch(token)) return null;
        var f = await db.FormulariosExternos.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(x => x.Token == token && x.Ativo && x.Habilitado, ct);
        if (f is null) return null;
        var empresa = await db.Empresas.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(e => e.Id == f.EmpresaId && e.Ativo, ct);
        if (empresa is null) return null;

        // A partir daqui os filtros globais isolam a empresa do formulário.
        db.EmpresaIdAtual = f.EmpresaId;
        var origem = $"Formulário externo: {f.Nome}";
        db.UsuarioAtual = origem.Length > 100 ? origem[..100] : origem;

        var configurados = await db.CamposFormularioExterno.AsNoTracking()
            .Include(c => c.Campo).ThenInclude(c => c!.Opcoes)
            .Where(c => c.FormularioExternoId == f.Id).OrderBy(c => c.Ordem).ThenBy(c => c.Id).ToListAsync(ct);
        var campos = new List<CampoResolvido>();
        foreach (var c in configurados)
        {
            if (c.CampoId is not null)
            {
                if (c.Campo is null || !ValidacaoFormularioExterno.Oferecivel(c.Campo)) continue;
                campos.Add(new($"Campo.{c.CampoId}", c.Rotulo, c.Obrigatorio || c.Campo.Obrigatorio, c.Campo.EntidadeAlvo, null, c.Campo));
            }
            else if (ValidacaoFormularioExterno.ObterSistema($"{c.Entidade}.{c.NomeCampoFixo}") is { } s)
                campos.Add(new(s.Chave, c.Rotulo, c.Obrigatorio || s.Chave == "Cliente.Nome", s.Entidade, s, null));
        }
        return new Contexto(f, empresa, campos);
    }

    // ------------------------------------------------------------------ definição pública

    public async Task<FormularioExternoPublicoDto?> ObterAsync(string token, CancellationToken ct = default)
    {
        var ctx = await ResolverAsync(token, ct);
        if (ctx is null) return null;
        var logo = ctx.Empresa.LogoUrl;
        return new FormularioExternoPublicoDto
        {
            Titulo = ctx.Formulario.Titulo,
            Introducao = ctx.Formulario.Introducao,
            EmpresaNome = ctx.Empresa.Nome,
            // Só http/https absoluto (o front confere de novo).
            EmpresaLogoUrl = Uri.TryCreate(logo, UriKind.Absolute, out var u) && u.Scheme is "http" or "https" ? logo : null,
            Campos = ctx.Campos.Select(c => new CampoFormularioExternoPublicoDto
            {
                Chave = c.Chave, Rotulo = c.Rotulo, Obrigatorio = c.Obrigatorio, Tipo = c.Tipo.ToString(),
                Mascara = c.Sistema?.Mascara ?? (c.Personalizado?.Tipo == TipoCampo.Texto ? c.Personalizado.Mascara : null),
                TamanhoMaximo = c.Sistema is { Max: > 0 } s ? s.Max : c.Personalizado?.TamanhoMaximo,
                Descricao = c.Personalizado?.Descricao,
                ExibirComoInterruptor = c.Personalizado?.ExibirComoInterruptor ?? false,
                Opcoes = c.Personalizado?.Opcoes.OrderBy(o => o.Ordem).ThenBy(o => o.Id)
                    .Select(o => new OpcaoFormularioExternoPublicoDto(o.Id, o.Rotulo)).ToList() ?? [],
            }).ToList(),
        };
    }

    // ------------------------------------------------------------------ envio

    public async Task<EnvioFormularioExternoResultado> EnviarAsync(string token, EnvioFormularioExternoEntradaDto entrada, string ip, CancellationToken ct = default)
    {
        var ctx = await ResolverAsync(token, ct);
        if (ctx is null) return new(ResultadoEnvioFormularioExterno.NaoEncontrado);
        var f = ctx.Formulario;
        if (!LimitadorEnvioFormularioExterno.Permitir(f.Id, ip)) return new(ResultadoEnvioFormularioExterno.LimiteExcedido);

        var resposta = new RespostaEnvioFormularioExternoDto(true, string.IsNullOrWhiteSpace(f.MensagemAgradecimento) ? MensagemPadrao : f.MensagemAgradecimento, f.UrlRedirecionamento);
        // Honeypot: robô preenche o campo escondido. Responde como sucesso e não grava nada.
        if (!string.IsNullOrWhiteSpace(entrada.Website)) return new(ResultadoEnvioFormularioExterno.Ok, resposta);

        var valores = entrada.Valores ?? [];
        if (valores.Count > 200) return Invalido(null, "Envio inválido.");

        var erros = new List<ErroCampoFormularioExterno>();
        var sistema = new Dictionary<EntidadeAlvo, Dictionary<string, object?>>();
        var personalizados = new Dictionary<EntidadeAlvo, Dictionary<long, JsonElement>>();
        var respostas = new List<(string Rotulo, string Texto)>();
        foreach (var e in ValidacaoFormularioExterno.Entidades) { sistema[e] = []; personalizados[e] = []; }

        foreach (var c in ctx.Campos)
        {
            valores.TryGetValue(c.Chave, out var bruto);
            var vazio = Vazio(bruto);
            if (!vazio && c.Obrigatorio && c.Tipo == TipoCampo.Booleano && bruto.ValueKind == JsonValueKind.False) vazio = true;
            if (vazio)
            {
                if (c.Obrigatorio) erros.Add(new(c.Chave, $"Preencha o campo \"{c.Rotulo}\"."));
                continue;
            }
            if (c.Sistema is { } s)
            {
                var v = ValidacaoFormularioExterno.ValidarSistema(s, c.Rotulo, bruto, out var erro);
                if (erro is not null) { erros.Add(new(c.Chave, erro)); continue; }
                if (v is null) { if (c.Obrigatorio) erros.Add(new(c.Chave, $"Preencha o campo \"{c.Rotulo}\".")); continue; }
                sistema[c.Entidade][s.Nome] = v;
                respostas.Add((c.Rotulo, Exibir(v)));
            }
            else
            {
                var campo = c.Personalizado!;
                var normalizado = ValidarPersonalizado(campo, c.Rotulo, bruto, out var erro);
                if (erro is not null) { erros.Add(new(c.Chave, erro)); continue; }
                personalizados[c.Entidade][campo.Id] = normalizado;
                respostas.Add((c.Rotulo, Exibir(campo, normalizado)));
            }
        }

        var dadosContato = sistema[EntidadeAlvo.PessoaContato];
        var nomeContato = dadosContato.GetValueOrDefault("Nome") as string;
        var contatoTemDados = dadosContato.Any(kv => kv.Key != "Nome") || personalizados[EntidadeAlvo.PessoaContato].Count > 0;
        if (nomeContato is null && contatoTemDados)
        {
            var campoNome = ctx.Campos.FirstOrDefault(c => c.Chave == "PessoaContato.Nome");
            erros.Add(new("PessoaContato.Nome", $"Preencha o campo \"{campoNome?.Rotulo ?? "Nome do contato"}\"."));
        }
        if (erros.Count > 0) return new(ResultadoEnvioFormularioExterno.Invalido, Erros: erros);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var responsavelId = await EscolherResponsavelAsync(f, ct);
        var reusar = f.Duplicados == DuplicadosFormularioExterno.UsarExistente;
        var dadosCliente = sistema[EntidadeAlvo.Cliente];

        // ---- cliente
        Cliente? cliente = reusar ? await LocalizarClienteAsync(dadosCliente, dadosContato, ct) : null;
        var clienteNovo = cliente is null;
        var nomeOrigem = $"Formulário externo: {f.Nome}";
        if (cliente is null)
        {
            var props = dadosCliente.ToDictionary(kv => kv.Key, kv => kv.Value);
            props["OrigemId"] = await ObterOrigemAsync(nomeOrigem, ct);
            props["ResponsavelId"] = responsavelId;
            cliente = await clientes.CriarAsync(NovoDelta<Cliente>(props), ct, VerificacaoDuplicidade.Nenhuma);
            await GravarValoresAsync(EntidadeAlvo.Cliente, cliente.Id, personalizados[EntidadeAlvo.Cliente], ct);
        }

        // ---- contato
        PessoaContato? contato = null;
        var contatoNovo = false;
        if (nomeContato is not null)
        {
            if (reusar && dadosContato.GetValueOrDefault("Email") is string emailContato)
            {
                var minusculo = emailContato.ToLowerInvariant();
                contato = await db.PessoasContato.AsNoTracking()
                    .Where(p => p.ClienteId == cliente.Id && p.Email != null && p.Email.ToLower() == minusculo)
                    .OrderBy(p => p.Id).FirstOrDefaultAsync(ct);
            }
            if (contato is null)
            {
                var props = dadosContato.ToDictionary(kv => kv.Key, kv => kv.Value);
                props["ClienteId"] = cliente.Id;
                contato = await contatos.CriarAsync(NovoDelta<PessoaContato>(props), ct);
                contatoNovo = true;
                await GravarValoresAsync(EntidadeAlvo.PessoaContato, contato.Id, personalizados[EntidadeAlvo.PessoaContato], ct);
            }
        }

        // ---- negócio
        var dadosNegocio = sistema[EntidadeAlvo.Negocio];
        var propsNegocio = dadosNegocio.ToDictionary(kv => kv.Key, kv => kv.Value);
        var tituloNegocio = propsNegocio.GetValueOrDefault("Titulo") as string ?? cliente.Nome;
        propsNegocio["Titulo"] = tituloNegocio.Length > 300 ? tituloNegocio[..300] : tituloNegocio;
        propsNegocio["ClienteId"] = cliente.Id;
        propsNegocio["PessoaContatoId"] = contato?.Id;
        propsNegocio["FunilId"] = f.FunilId;
        propsNegocio["EtapaId"] = f.EtapaId;
        propsNegocio["ResponsavelId"] = responsavelId;
        var negocio = await negocios.CriarAsync(NovoDelta<Negocio>(propsNegocio), ct);
        await GravarValoresAsync(EntidadeAlvo.Negocio, negocio.Id, personalizados[EntidadeAlvo.Negocio], ct);

        // ---- etiqueta: pelo mesmo caminho da tela (confere o "Vale para" e emite "Etiqueta adicionada").
        // Etiqueta excluída ou que deixou de valer para negócio não impede o envio do visitante.
        if (f.EtiquetaId is { } etiquetaId && await db.Etiquetas.AnyAsync(e => e.Id == etiquetaId, ct))
        {
            try { await new EtiquetasDoRegistro(db, publicador).AdicionarAsync(EntidadeAlvo.Negocio, negocio.Id, etiquetaId, ct); }
            catch (RegraNegocioException) { }
        }

        // ---- nota com as respostas
        var tipoNota = await db.TiposAtividade.AsNoTracking().Where(t => t.Nome == "Nota").Select(t => (long?)t.Id).FirstOrDefaultAsync(ct);
        var propsNota = new Dictionary<string, object?>
        {
            ["Titulo"] = nomeOrigem.Length > 200 ? nomeOrigem[..200] : nomeOrigem,
            ["Descricao"] = MontarNota(nomeOrigem, respostas),
            ["TipoAtividadeId"] = tipoNota,
            ["ClienteId"] = cliente.Id, ["PessoaContatoId"] = contato?.Id, ["NegocioId"] = negocio.Id,
            ["ResponsavelId"] = responsavelId, ["Concluida"] = true, ["ConcluidaEm"] = DateTime.UtcNow,
        };
        await atividades.CriarAsync(NovoDelta<Atividade>(propsNota), ct);

        db.EnviosFormularioExterno.Add(new EnvioFormularioExterno
        {
            EmpresaId = f.EmpresaId, FormularioExternoId = f.Id, ClienteId = cliente.Id, ClienteNome = cliente.Nome, ClienteNovo = clienteNovo,
            PessoaContatoId = contato?.Id, NegocioId = negocio.Id, NegocioTitulo = negocio.Titulo,
        });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        _ = contatoNovo;
        return new(ResultadoEnvioFormularioExterno.Ok, resposta);
    }

    private static EnvioFormularioExternoResultado Invalido(string? chave, string mensagem)
        => new(ResultadoEnvioFormularioExterno.Invalido, Erros: [new ErroCampoFormularioExterno(chave, mensagem)]);

    // ------------------------------------------------------------------ passos

    private async Task<long?> EscolherResponsavelAsync(FormularioExterno f, CancellationToken ct)
    {
        if (f.UsuariosRodizio.Count == 0)
            return f.ResponsavelId is { } fixo && await db.Usuarios.AnyAsync(u => u.Id == fixo && u.Tipo == TipoUsuario.Normal, ct) ? fixo : null;

        // O bloqueio vale até o fim da transação: dois envios simultâneos não pegam o mesmo usuário.
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({7_000_000_000_000L + f.Id})", ct);
        var contador = await db.FormulariosExternos.AsNoTracking().Where(x => x.Id == f.Id).Select(x => x.ContadorRodizio).FirstAsync(ct);
        var ativos = await db.Usuarios.AsNoTracking().Where(u => f.UsuariosRodizio.Contains(u.Id) && u.Tipo == TipoUsuario.Normal).Select(u => u.Id).ToListAsync(ct);
        var ordem = f.UsuariosRodizio.Where(ativos.Contains).ToList();
        if (ordem.Count == 0) return null;
        await db.FormulariosExternos.Where(x => x.Id == f.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.ContadorRodizio, x => x.ContadorRodizio + 1), ct);
        return ordem[contador % ordem.Count];
    }

    private async Task<Cliente?> LocalizarClienteAsync(Dictionary<string, object?> cliente, Dictionary<string, object?> contato, CancellationToken ct)
    {
        if (cliente.GetValueOrDefault("Documento") is string documento)
        {
            var variantes = DocumentoFiscal.Variantes(documento);
            var porDocumento = await db.Clientes.AsNoTracking().Where(c => c.Documento != null && variantes.Contains(c.Documento)).OrderBy(c => c.Id).FirstOrDefaultAsync(ct);
            if (porDocumento is not null) return porDocumento;
        }
        if (cliente.GetValueOrDefault("Email") is string email)
        {
            var minusculo = email.ToLowerInvariant();
            var porEmail = await db.Clientes.AsNoTracking().Where(c => c.Email != null && c.Email.ToLower() == minusculo).OrderBy(c => c.Id).FirstOrDefaultAsync(ct);
            if (porEmail is not null) return porEmail;
        }
        if (contato.GetValueOrDefault("Email") is string emailContato)
        {
            var minusculo = emailContato.ToLowerInvariant();
            var clienteId = await db.PessoasContato.AsNoTracking().Where(p => p.Email != null && p.Email.ToLower() == minusculo)
                .OrderBy(p => p.Id).Select(p => (long?)p.ClienteId).FirstOrDefaultAsync(ct);
            if (clienteId is { } id) return await db.Clientes.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct);
        }
        return null;
    }

    /// <summary>Origem "Formulário externo: {nome}" nos cadastros de origem (criada na primeira vez).</summary>
    private async Task<long> ObterOrigemAsync(string nome, CancellationToken ct)
    {
        if (nome.Length > 150) nome = nome[..150];
        var id = await db.OrigensContato.AsNoTracking().Where(o => o.Nome == nome).Select(o => (long?)o.Id).FirstOrDefaultAsync(ct);
        if (id is not null) return id.Value;
        var ordem = (await db.OrigensContato.AsNoTracking().MaxAsync(o => (int?)o.Ordem, ct) ?? 0) + 1;
        var origem = new OrigemContato { EmpresaId = db.EmpresaIdAtual, Nome = nome, Ordem = ordem };
        db.OrigensContato.Add(origem);
        await db.SaveChangesAsync(ct);
        return origem.Id;
    }

    private async Task GravarValoresAsync(EntidadeAlvo entidade, long registroId, Dictionary<long, JsonElement> valores, CancellationToken ct)
    {
        if (valores.Count > 0) await valoresCampo.SalvarAsync(entidade, registroId, valores, ct);
    }

    private static Delta<T> NovoDelta<T>(IEnumerable<KeyValuePair<string, object?>> propriedades) where T : class
    {
        var delta = new Delta<T>();
        foreach (var (nome, valor) in propriedades)
        {
            if (valor is null) continue;
            if (!delta.TrySetPropertyValue(nome, valor))
                throw new InvalidOperationException($"Não foi possível definir {typeof(T).Name}.{nome}.");
        }
        return delta;
    }

    // ------------------------------------------------------------------ valores

    private static bool Vazio(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.Undefined or JsonValueKind.Null => true,
        JsonValueKind.String => string.IsNullOrWhiteSpace(v.GetString()),
        JsonValueKind.Array => v.GetArrayLength() == 0,
        _ => false,
    };

    private static readonly HashSet<TipoCampo> TiposTexto =
        [TipoCampo.Texto, TipoCampo.TextoLongo, TipoCampo.Email, TipoCampo.Telefone, TipoCampo.Cpf, TipoCampo.Cnpj, TipoCampo.Cep, TipoCampo.Endereco];

    /// <summary>Confere o valor de um campo personalizado como a tela interna (tipo, tamanho, máscara, opções) sem gravar nada.</summary>
    private static JsonElement ValidarPersonalizado(Campo campo, string rotulo, JsonElement valor, out string? erro)
    {
        erro = null;
        if (TiposTexto.Contains(campo.Tipo))
        {
            if (!ValidacaoFormularioExterno.TentarTexto(valor, out var texto) || texto is null) { erro = $"Valor inválido em \"{rotulo}\"."; return valor; }
            texto = ValidacaoFormularioExterno.Limpar(texto, campo.Tipo == TipoCampo.TextoLongo);
            var max = Math.Min(campo.TamanhoMaximo ?? (campo.Tipo == TipoCampo.TextoLongo ? ValidacaoFormularioExterno.MaxTextoLongo : ValidacaoFormularioExterno.MaxTextoPadrao),
                ValidacaoFormularioExterno.MaxTextoLongo);
            if (texto.Length > max) { erro = $"O campo \"{rotulo}\" aceita até {max} caracteres."; return valor; }
            if ((erro = ValidacaoFormularioExterno.ErroHtml(rotulo, texto)) is not null) return valor;
            if ((erro = ValidacaoFormularioExterno.ErroFormato(campo.Tipo, rotulo, texto)) is not null) return valor;
            valor = JsonSerializer.SerializeToElement(texto);
        }
        else if (valor.ValueKind == JsonValueKind.String && (valor.GetString()?.Length ?? 0) > 100)
        {
            erro = $"Valor inválido em \"{rotulo}\".";
            return valor;
        }
        try { ConversorValorCampo.Aplicar(new ValorCampo(), campo, valor, campo.Opcoes); }
        catch (RegraNegocioException ex) { erro = ex.Message; }
        catch (Exception) { erro = $"Valor inválido em \"{rotulo}\"."; }
        return valor;
    }

    private static string Exibir(object valor) => valor switch
    {
        decimal d => d.ToString("N2", CultureInfo.GetCultureInfo("pt-BR")),
        DateTime dt => dt.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
        _ => valor.ToString() ?? "",
    };

    private static string Exibir(Campo campo, JsonElement v)
    {
        string Rotulo(JsonElement e) => campo.Opcoes.FirstOrDefault(o => e.ValueKind == JsonValueKind.Number ? e.TryGetInt64(out var id) && o.Id == id : o.Id.ToString() == e.ToString())?.Rotulo ?? e.ToString();
        return v.ValueKind switch
        {
            JsonValueKind.True => "Sim",
            JsonValueKind.False => "Não",
            JsonValueKind.String => v.GetString() ?? "",
            JsonValueKind.Array => string.Join(", ", v.EnumerateArray().Select(Rotulo)),
            _ => campo.Tipo == TipoCampo.Lista ? Rotulo(v) : v.ToString(),
        };
    }

    /// <summary>Texto da nota: de onde veio e cada resposta (a coluna aceita 2000 caracteres).</summary>
    private static string MontarNota(string origem, List<(string Rotulo, string Texto)> respostas)
    {
        var sb = new StringBuilder().Append("Origem: ").Append(origem);
        foreach (var (rotulo, texto) in respostas) sb.Append('\n').Append(rotulo).Append(": ").Append(texto.Replace('\n', ' '));
        var s = sb.ToString();
        return s.Length > 2000 ? s[..1999] + "…" : s;
    }
}
