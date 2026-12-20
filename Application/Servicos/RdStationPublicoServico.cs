using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AST.Comercial.Application.Clientes;
using AST.Comercial.Application.Dtos;
using AST.Comercial.Application.FormulariosExternos;
using AST.Comercial.Application.IntegracoesProntas;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AST.Comercial.Application.Servicos;

/// <summary>
/// Webhook público do RD Station. A empresa vem do token da conexão (não há usuário logado). Cria cliente, contato e negócio
/// pelos mesmos serviços das telas (regras, eventos de automação e auditoria de sempre), uma transação por lead.
/// </summary>
public partial class RdStationPublicoServico(
    AppDbContext db, IClienteServico clientes, IPessoaContatoServico contatos, INegocioServico negocios,
    IAtividadeServico atividades, IValorCampoRegistroServico valoresCampo, IFilaAutomacaoPublicador publicador,
    ILogger<RdStationPublicoServico> logger) : IRdStationPublicoServico
{
    [GeneratedRegex(@"^[A-Za-z0-9_\-]{20,100}$")]
    private static partial Regex TokenRegex();

    public async Task<EntradaRdResultado> ReceberAsync(string token, JsonElement corpo, string ip, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(token) || !TokenRegex().IsMatch(token)) return new(ResultadoEntradaRd.NaoEncontrado);
        var c = await db.ConexoesRdStation.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(x => x.Token == token && x.Ativo && x.Habilitado, ct);
        if (c is null) return new(ResultadoEntradaRd.NaoEncontrado);
        if (!await db.Empresas.IgnoreQueryFilters().AnyAsync(e => e.Id == c.EmpresaId && e.Ativo, ct)) return new(ResultadoEntradaRd.NaoEncontrado);

        // A partir daqui os filtros globais isolam a empresa da conexão.
        db.EmpresaIdAtual = c.EmpresaId;
        var origem = $"RD Station: {c.Nome}";
        db.UsuarioAtual = origem.Length > 100 ? origem[..100] : origem;

        if (!LimitadorWebhookPublico.Permitir("rd", c.Id, ip)) return new(ResultadoEntradaRd.LimiteExcedido);

        var leads = RdStationPayload.Ler(corpo, out var erroFormato);
        if (leads is null) return new(ResultadoEntradaRd.Invalido, Erro: erroFormato);

        var mapeamento = RdStationServico.LerMapeamento(c.MapeamentoJson);
        var campos = await CarregarCamposAsync(mapeamento, ct);
        int criados = 0, duplicados = 0;
        var avisos = new List<string>();
        string? ultimoErro = null;
        foreach (var lead in leads)
        {
            try
            {
                var r = await ProcessarAsync(c, lead, mapeamento, campos, origem, avisos, ct);
                if (r.Resultado == ResultadoLeadRd.Criado) criados++;
                else if (r.Resultado == ResultadoLeadRd.Duplicado) duplicados++;
                else if (r.Motivo is not null) { avisos.Add(r.Motivo); ultimoErro = r.Motivo; }
            }
            catch (RegraNegocioException ex)
            {
                // Lead recusado por uma regra (ex.: campo obrigatório): reenviar não resolve. Fica registrado na conexão.
                db.ChangeTracker.Clear();
                logger.LogWarning("RD Station {Conexao}: lead recusado: {Motivo}", c.Id, ex.Message);
                avisos.Add(ex.Message);
                ultimoErro = ex.Message;
            }
            catch
            {
                db.ChangeTracker.Clear();
                throw; // erro nosso: 500 e o RD reenvia (a idempotência evita duplicar o que já entrou)
            }
        }

        var agora = DateTime.UtcNow;
        var erroGravar = ultimoErro is null ? null : (ultimoErro.Length > 500 ? ultimoErro[..500] : ultimoErro);
        if (criados > 0)
            await db.ConexoesRdStation.Where(x => x.Id == c.Id).ExecuteUpdateAsync(s => s
                .SetProperty(x => x.TotalRecebidos, x => x.TotalRecebidos + criados)
                .SetProperty(x => x.UltimoRecebimentoEm, agora), ct);
        if (erroGravar is not null)
            await db.ConexoesRdStation.Where(x => x.Id == c.Id).ExecuteUpdateAsync(s => s
                .SetProperty(x => x.UltimoErro, erroGravar)
                .SetProperty(x => x.UltimoErroEm, agora), ct);
        if (criados == 0 && duplicados == 0 && avisos.Count > 0)
            return new(ResultadoEntradaRd.Invalido, Avisos: avisos, Erro: avisos[0]);
        return new(ResultadoEntradaRd.Ok, criados, duplicados, avisos);
    }

    private async Task<Dictionary<long, Campo>> CarregarCamposAsync(List<MapeamentoRdDto> mapeamento, CancellationToken ct)
    {
        var ids = mapeamento.Select(m => ValidacaoFormularioExterno.IdCampoPersonalizado(m.Destino)).Where(i => i is not null).Select(i => i!.Value).ToList();
        if (ids.Count == 0) return [];
        var lista = await db.Campos.AsNoTracking().Include(x => x.Opcoes).Where(x => ids.Contains(x.Id)).ToListAsync(ct);
        return lista.Where(ValidacaoFormularioExterno.Oferecivel).ToDictionary(x => x.Id);
    }

    private async Task<LeadRdResultado> ProcessarAsync(
        ConexaoRdStation c, LeadRd lead, List<MapeamentoRdDto> mapeamento, Dictionary<long, Campo> campos, string nomeOrigem,
        List<string> avisos, CancellationToken ct)
    {
        var chave = RdStationPayload.ChaveIdempotencia(lead);
        if (await db.EventosLeadRdStation.AnyAsync(e => e.ConexaoRdStationId == c.Id && e.Chave == chave, ct))
            return new(ResultadoLeadRd.Duplicado);

        var sistema = new Dictionary<EntidadeAlvo, Dictionary<string, object?>>();
        var personalizados = new Dictionary<EntidadeAlvo, Dictionary<long, JsonElement>>();
        foreach (var e in ValidacaoFormularioExterno.Entidades) { sistema[e] = []; personalizados[e] = []; }
        var respostas = new List<(string Rotulo, string Texto)>();

        foreach (var m in mapeamento)
        {
            if (RdStationPayload.Obter(lead.Dados, m.Origem) is not { } valor) continue;
            if (ValidacaoFormularioExterno.ObterSistema(m.Destino) is { } s)
            {
                var v = ValidacaoFormularioExterno.ValidarSistema(s, s.Rotulo, valor, out var erro);
                // Valor ruim de um campo não derruba o lead: o campo fica de fora e o aviso vai na resposta.
                if (erro is not null) { avisos.Add($"{m.Origem}: {erro}"); continue; }
                if (v is null) continue;
                sistema[s.Entidade][s.Nome] = v;
                respostas.Add((s.Rotulo, FormularioExternoPublicoServico.Exibir(v)));
            }
            else if (ValidacaoFormularioExterno.IdCampoPersonalizado(m.Destino) is { } id && campos.TryGetValue(id, out var campo))
            {
                var normalizado = FormularioExternoPublicoServico.ValidarPersonalizado(campo, campo.Nome, valor, out var erro);
                if (erro is not null) { avisos.Add($"{m.Origem}: {erro}"); continue; }
                personalizados[campo.EntidadeAlvo][campo.Id] = normalizado;
                respostas.Add((campo.Nome, FormularioExternoPublicoServico.Exibir(campo, normalizado)));
            }
        }

        var dadosCliente = sistema[EntidadeAlvo.Cliente];
        var dadosContato = sistema[EntidadeAlvo.PessoaContato];
        var emailLead = lead.Email is { Length: > 0 and <= 150 } e1 && ValidacaoFormularioExterno.ErroFormato(TipoCampo.Email, "e-mail", e1) is null ? e1 : null;
        var nomeContato = dadosContato.GetValueOrDefault("Nome") as string ?? Cortar(lead.Nome, 200) ?? Cortar(emailLead?.Split('@')[0], 200);
        if (nomeContato is null) return new(ResultadoLeadRd.Ignorado, "Lead sem nome nem e-mail: ignorado.");
        dadosContato["Nome"] = nomeContato;
        if (!dadosContato.ContainsKey("Email") && emailLead is not null && !mapeamento.Any(m => m.Destino == "PessoaContato.Email")) dadosContato["Email"] = emailLead;
        var nomeCliente = dadosCliente.GetValueOrDefault("Nome") as string ?? nomeContato;
        dadosCliente["Nome"] = nomeCliente;

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var responsavelId = await ApoioEntradaPublica.EscolherResponsavelAsync(
            db, c.ResponsavelId, c.UsuariosRodizio, 7_100_000_000_000L + c.Id,
            ct2 => db.ConexoesRdStation.AsNoTracking().Where(x => x.Id == c.Id).Select(x => x.ContadorRodizio).FirstAsync(ct2),
            ct2 => db.ConexoesRdStation.Where(x => x.Id == c.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.ContadorRodizio, x => x.ContadorRodizio + 1), ct2),
            ct);
        var reusar = c.Duplicados == DuplicadosFormularioExterno.UsarExistente;

        // ---- cliente
        Cliente? cliente = reusar ? await ApoioEntradaPublica.LocalizarClienteAsync(db, dadosCliente, dadosContato, ct) : null;
        if (cliente is null)
        {
            var props = dadosCliente.ToDictionary(kv => kv.Key, kv => kv.Value);
            props["OrigemId"] = await ApoioEntradaPublica.ObterOrigemAsync(db, nomeOrigem, ct);
            props["ResponsavelId"] = responsavelId;
            cliente = await clientes.CriarAsync(ApoioEntradaPublica.NovoDelta<Cliente>(props), ct, VerificacaoDuplicidade.Nenhuma);
            await GravarValoresAsync(EntidadeAlvo.Cliente, cliente.Id, personalizados[EntidadeAlvo.Cliente], ct);
        }

        // ---- contato
        PessoaContato? contato = reusar
            ? await ApoioEntradaPublica.LocalizarContatoAsync(db, cliente.Id, dadosContato.GetValueOrDefault("Email") as string, dadosContato.GetValueOrDefault("Documento") as string, ct)
            : null;
        if (contato is null)
        {
            var props = dadosContato.ToDictionary(kv => kv.Key, kv => kv.Value);
            props["ClienteId"] = cliente.Id;
            contato = await contatos.CriarAsync(ApoioEntradaPublica.NovoDelta<PessoaContato>(props), ct);
            await GravarValoresAsync(EntidadeAlvo.PessoaContato, contato.Id, personalizados[EntidadeAlvo.PessoaContato], ct);
        }

        // ---- negócio
        var propsNegocio = sistema[EntidadeAlvo.Negocio].ToDictionary(kv => kv.Key, kv => kv.Value);
        var titulo = propsNegocio.GetValueOrDefault("Titulo") as string ?? $"{cliente.Nome} - RD Station";
        propsNegocio["Titulo"] = titulo.Length > 300 ? titulo[..300] : titulo;
        propsNegocio["ClienteId"] = cliente.Id;
        propsNegocio["PessoaContatoId"] = contato.Id;
        propsNegocio["FunilId"] = c.FunilId;
        propsNegocio["EtapaId"] = c.EtapaId;
        propsNegocio["ResponsavelId"] = responsavelId;
        var negocio = await negocios.CriarAsync(ApoioEntradaPublica.NovoDelta<Negocio>(propsNegocio), ct);
        await GravarValoresAsync(EntidadeAlvo.Negocio, negocio.Id, personalizados[EntidadeAlvo.Negocio], ct);

        if (c.EtiquetaId is { } etiquetaId && await db.Etiquetas.AnyAsync(e => e.Id == etiquetaId, ct))
        {
            try { await new EtiquetasDoRegistro(db, publicador).AdicionarAsync(EntidadeAlvo.Negocio, negocio.Id, etiquetaId, ct); }
            catch (RegraNegocioException) { }
        }

        // ---- nota com a conversão
        var tipoNota = await db.TiposAtividade.AsNoTracking().Where(t => t.Nome == "Nota").Select(t => (long?)t.Id).FirstOrDefaultAsync(ct);
        var propsNota = new Dictionary<string, object?>
        {
            ["Titulo"] = nomeOrigem.Length > 200 ? nomeOrigem[..200] : nomeOrigem,
            ["Descricao"] = MontarNota(nomeOrigem, lead, respostas),
            ["TipoAtividadeId"] = tipoNota,
            ["ClienteId"] = cliente.Id, ["PessoaContatoId"] = contato.Id, ["NegocioId"] = negocio.Id,
            ["ResponsavelId"] = responsavelId, ["Concluida"] = true, ["ConcluidaEm"] = DateTime.UtcNow,
        };
        await atividades.CriarAsync(ApoioEntradaPublica.NovoDelta<Atividade>(propsNota), ct);

        db.EventosLeadRdStation.Add(new EventoLeadRdStation { EmpresaId = c.EmpresaId, ConexaoRdStationId = c.Id, Chave = chave, ClienteId = cliente.Id, NegocioId = negocio.Id });
        try
        {
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Mesmo lead chegou duas vezes ao mesmo tempo: a outra requisição venceu; esta desfaz o que fez.
            db.ChangeTracker.Clear();
            return new(ResultadoLeadRd.Duplicado);
        }
        db.ChangeTracker.Clear();
        return new(ResultadoLeadRd.Criado);
    }

    private async Task GravarValoresAsync(EntidadeAlvo entidade, long registroId, Dictionary<long, JsonElement> valores, CancellationToken ct)
    {
        if (valores.Count > 0) await valoresCampo.SalvarAsync(entidade, registroId, valores, ct);
    }

    private static string? Cortar(string? texto, int max)
    {
        texto = texto?.Trim();
        if (string.IsNullOrEmpty(texto)) return null;
        return texto.Length > max ? texto[..max] : texto;
    }

    /// <summary>Texto da nota: de onde veio, a conversão e os campos mapeados (a coluna aceita 2000 caracteres).</summary>
    private static string MontarNota(string origem, LeadRd lead, List<(string Rotulo, string Texto)> respostas)
    {
        var sb = new StringBuilder().Append("Origem: ").Append(origem);
        void Linha(string rotulo, string? valor)
        {
            if (!string.IsNullOrWhiteSpace(valor)) sb.Append('\n').Append(rotulo).Append(": ").Append(valor.Replace('\n', ' '));
        }
        Linha("Conversão", lead.IdentificadorConversao);
        Linha("Origem da conversão", lead.OrigemConversao);
        Linha("Data da conversão", lead.ConversaoEm);
        Linha("Lead no RD Station", RdStationPayload.Texto(lead.Dados, "public_url"));
        foreach (var (rotulo, texto) in respostas) Linha(rotulo, texto);
        var s = sb.ToString();
        return s.Length > 2000 ? s[..1999] + "…" : s;
    }
}
