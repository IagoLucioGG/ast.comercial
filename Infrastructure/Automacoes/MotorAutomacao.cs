using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace AST.Comercial.Infrastructure.Automacoes;

/// <summary>
/// Motor de execução de automações.
/// Processa um item da fila: define o tenant do item, carrega a automação, avalia filtros, executa ações, registra log.
/// O que o motor realmente suporta está descrito em <see cref="CatalogoAutomacao"/>.
/// </summary>
public class MotorAutomacao(
    AppDbContext db, ILogger<MotorAutomacao> logger, ContextoExecucaoAutomacao contexto, IFilaAutomacaoPublicador publicador,
    INegocioServico negocios, IColaboradorServico colaboradores, IValorCampoRegistroServico valoresCampo,
    Email.IEnvioEmail email) : IMotorAutomacao
{
    /// <summary>
    /// E-mails das ações "Enviar e-mail" do item em execução. Montados dentro da transação, mas só enviados depois do commit:
    /// e-mail não se desfaz, então uma nova tentativa (por falha de outra ação) nunca reenvia o que já saiu.
    /// </summary>
    private readonly List<(int Indice, Email.MensagemEmail Mensagem)> emailsPendentes = [];

    /// <summary>Recusa das regras do sistema (funil, checklist, aprovação...): repetir não muda o resultado.</summary>
    private static bool EhRecusaDeRegra(Exception ex)
        => ex is Application.RegraNegocioException or Application.AcessoNegadoException or KeyNotFoundException;

    public async Task ProcessarItemFilaAsync(long filaAutomacaoId, CancellationToken cancellationToken = default)
    {
        var sw = Stopwatch.StartNew();

        // FilaAutomacao não é EntidadeBase (sem filtro de tenant): carrega sem includes para descobrir a empresa
        var fila = await db.FilaAutomacao.FirstOrDefaultAsync(f => f.Id == filaAutomacaoId, cancellationToken);
        if (fila is null) return;

        // TENANT: o escopo dos serviços de fundo nasce com EmpresaIdAtual = 0. Define a empresa do item
        // para que os filtros globais (EmpresaId + Ativo) enxerguem apenas os dados dessa empresa.
        db.EmpresaIdAtual = fila.EmpresaId;
        db.UsuarioAtual = string.IsNullOrWhiteSpace(fila.DisparadoPor) ? "Automação" : $"Automação ({fila.DisparadoPor})";
        await AplicarUsuarioAutomacaoDoFunilAsync(fila, cancellationToken);

        var automacao = await db.Automacoes
            .Include(a => a.Filtros)
            .Include(a => a.Acoes.OrderBy(ac => ac.Ordem))
            .AsSplitQuery()
            .FirstOrDefaultAsync(a => a.Id == fila.AutomacaoId && a.EmpresaId == fila.EmpresaId, cancellationToken);

        if (automacao is null)
        {
            // Excluída, desativada ou de outra empresa: não executa
            fila.Status = StatusFila.Cancelado;
            fila.FinalizadoEm = DateTime.UtcNow;
            fila.UltimoErro = "Automação inexistente, desativada ou excluída.";
            await db.SaveChangesAsync(cancellationToken);
            return;
        }

        var execucao = new ExecucaoAutomacao
        {
            EmpresaId = fila.EmpresaId,
            AutomacaoId = automacao.Id,
            RegistroId = fila.RegistroId,
            EntidadeAlvo = fila.EntidadeAlvo,
            DisparadoPor = fila.DisparadoPor
        };

        // Eventos que as ações gerarem saem marcados com esta automação (cascata e profundidade).
        contexto.AutomacaoId = automacao.Id;
        contexto.Profundidade = fila.Profundidade;
        var detalhes = new List<string>();

        try
        {
            var dados = await MontarDadosAsync(fila, cancellationToken);
            var (passou, errosFormula) = await AvaliarFiltrosAsync(automacao.Filtros.Where(f => f.Ativo).ToList(), dados, fila, cancellationToken);
            if (!passou)
            {
                execucao.Status = StatusExecucao.FalhaFiltro;
                execucao.Detalhes = errosFormula.Count == 0
                    ? "{\"motivo\": \"Filtros não satisfeitos\"}"
                    : JsonSerializer.Serialize(new { motivo = "Filtros não satisfeitos", errosFormula });
                // Erro de avaliação conta como filtro falso, mas a mensagem fica à vista na execução.
                if (errosFormula.Count > 0) execucao.Erro = Truncar($"Erro na fórmula do filtro: {string.Join(" | ", errosFormula)}");
                return;
            }

            // Tudo ou nada: se uma ação falhar, as anteriores são desfeitas (a nova tentativa não duplica tarefa).
            emailsPendentes.Clear();
            await using (var transacao = await db.Database.BeginTransactionAsync(cancellationToken))
            {
                foreach (var acao in automacao.Acoes.Where(a => a.Ativo).OrderBy(a => a.Ordem))
                {
                    var resultado = await ExecutarAcaoAsync(acao, fila, cancellationToken);
                    detalhes.Add($"{acao.Tipo}: {resultado}");
                    if (acao.Tipo == TipoAcao.EnviarEmail && emailsPendentes.Count > 0 && emailsPendentes[^1].Indice < 0)
                        emailsPendentes[^1] = (detalhes.Count - 1, emailsPendentes[^1].Mensagem);
                }
                await transacao.CommitAsync(cancellationToken);
            }

            // E-mails saem só depois do commit. Falha de envio aqui não repete a automação (repetir refaria as ações já gravadas).
            var erroEmail = await EnviarEmailsPendentesAsync(detalhes, cancellationToken);
            execucao.Status = erroEmail is null ? StatusExecucao.Sucesso : StatusExecucao.Falha;
            execucao.Erro = erroEmail;
            execucao.Detalhes = JsonSerializer.Serialize(detalhes);
            if (erroEmail is not null) await MarcarFalhaDefinitivaAsync(fila.Id, erroEmail, cancellationToken);
        }
        catch (Exception ex) when (EhRecusaDeRegra(ex))
        {
            // A regra do sistema recusou (ex.: checklist obrigatório, motivo de perda exigido): registra e não repete.
            db.ChangeTracker.Clear();
            execucao.Status = StatusExecucao.Falha;
            execucao.Erro = Truncar($"Recusada pela regra: {ex.Message}");
            execucao.Detalhes = JsonSerializer.Serialize(detalhes);
            var agora = DateTime.UtcNow;
            await db.FilaAutomacao.Where(f => f.Id == fila.Id).ExecuteUpdateAsync(s => s
                .SetProperty(f => f.Status, StatusFila.FalhaDefinitiva)
                .SetProperty(f => f.UltimoErro, execucao.Erro)
                .SetProperty(f => f.FinalizadoEm, agora)
                .SetProperty(f => f.ProximaTentativa, (DateTime?)null), cancellationToken);
        }
        catch (Exception ex)
        {
            execucao.Status = StatusExecucao.Falha;
            execucao.Erro = Truncar(ex.Message);

            // Descarta alterações pendentes da ação que falhou para o log da execução conseguir ser salvo.
            // (O status da fila é gravado pelo processador, em outro DbContext.)
            db.ChangeTracker.Clear();

            throw;
        }
        finally
        {
            sw.Stop();
            execucao.DuracaoMs = (int)sw.ElapsedMilliseconds;
            execucao.FinalizadaEm = DateTime.UtcNow;
            db.ExecucoesAutomacao.Add(execucao);
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    private static string Truncar(string s) => s[..Math.Min(s.Length, 2000)];

    // ---------------- Dados do registro ----------------

    /// <summary>
    /// Os publicadores de evento não enviam DadosEvento, então o motor monta o snapshot atual do registro
    /// (campos escalares) para os filtros. DadosEvento, quando existir, sobrescreve as chaves coincidentes.
    /// </summary>
    /// <summary>
    /// Funil com a opção "Executar automações com o usuário de automação": as alterações do item (histórico, "alterado por",
    /// não lido) saem no nome do usuário de automação da empresa. Sem a opção, segue "Automação" / "Automação (quem disparou)".
    /// O funil vem do negócio do item (ou do negócio da atividade/proposta); itens de outras entidades não mudam.
    /// </summary>
    private async Task AplicarUsuarioAutomacaoDoFunilAsync(FilaAutomacao fila, CancellationToken ct)
    {
        if (fila.RegistroId is not long rid) return;
        long? negocioId = fila.EntidadeAlvo switch
        {
            EntidadeAlvo.Negocio => rid,
            EntidadeAlvo.Atividade => await db.Atividades.IgnoreQueryFilters().Where(a => a.Id == rid && a.EmpresaId == fila.EmpresaId)
                .Select(a => a.NegocioId).FirstOrDefaultAsync(ct),
            EntidadeAlvo.Proposta => await db.Propostas.IgnoreQueryFilters().Where(p => p.Id == rid && p.EmpresaId == fila.EmpresaId)
                .Select(p => p.NegocioId).FirstOrDefaultAsync(ct),
            _ => null,
        };
        if (negocioId is null) return;
        var ligado = await db.Negocios.IgnoreQueryFilters()
            .Where(n => n.Id == negocioId && n.EmpresaId == fila.EmpresaId && n.Funil.AutomacoesComUsuarioAutomacao)
            .AnyAsync(ct);
        if (!ligado) return;
        db.UsuarioIdAtual = await Application.Servicos.UsuarioAutomacaoEmpresa.ObterOuCriarAsync(db, fila.EmpresaId, ct);
        db.UsuarioNomeAtual = Application.Servicos.UsuarioAutomacaoEmpresa.Nome;
        db.UsuarioAtual = Application.Servicos.UsuarioAutomacaoEmpresa.Nome;
    }
    private async Task<Dictionary<string, string?>> MontarDadosAsync(FilaAutomacao fila, CancellationToken ct)
    {
        var dados = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

        if (fila.RegistroId is long id)
        {
            var entidade = await CarregarParaLeituraAsync(fila.EntidadeAlvo, id, fila.EmpresaId, ct);
            if (entidade is not null)
            {
                foreach (var campo in CatalogoAutomacao.Campos(fila.EntidadeAlvo))
                {
                    var valor = entidade.GetType().GetProperty(campo.Nome)?.GetValue(entidade);
                    dados[campo.Nome] = FormatarValor(valor);
                }
            }
        }

        foreach (var (k, v) in ParseDadosEvento(fila.DadosEvento))
            dados[k] = v;

        return dados;
    }

    // IgnoreQueryFilters para o gatilho Removido (registro já inativo), sempre com filtro explícito de empresa
    private async Task<object?> CarregarParaLeituraAsync(EntidadeAlvo tipo, long id, long empresaId, CancellationToken ct) => tipo switch
    {
        EntidadeAlvo.Cliente => await db.Clientes.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(e => e.Id == id && e.EmpresaId == empresaId, ct),
        EntidadeAlvo.PessoaContato => await db.PessoasContato.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(e => e.Id == id && e.EmpresaId == empresaId, ct),
        EntidadeAlvo.Negocio => await db.Negocios.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(e => e.Id == id && e.EmpresaId == empresaId, ct),
        EntidadeAlvo.Atividade => await db.Atividades.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(e => e.Id == id && e.EmpresaId == empresaId, ct),
        EntidadeAlvo.Proposta => await db.Propostas.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(e => e.Id == id && e.EmpresaId == empresaId, ct),
        EntidadeAlvo.Funil => await db.Funis.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(e => e.Id == id && e.EmpresaId == empresaId, ct),
        _ => null
    };

    private static string? FormatarValor(object? valor) => valor switch
    {
        null => null,
        bool b => b ? "true" : "false",
        DateTime dt => dt.ToString("O", CultureInfo.InvariantCulture),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => valor.ToString()
    };

    // ---------------- Filtros ----------------

    /// <summary>
    /// Mesmo Grupo = AND; grupos diferentes = OR. Condição por fórmula é avaliada com o motor das fórmulas de campo;
    /// erro na avaliação (sintaxe, campo vazio, tempo esgotado) conta como falsa e a mensagem volta em <c>Erros</c>.
    /// </summary>
    private async Task<(bool Passou, List<string> Erros)> AvaliarFiltrosAsync(
        IReadOnlyCollection<FiltroAutomacao> filtros, Dictionary<string, string?> dados, FilaAutomacao fila, CancellationToken ct)
    {
        var erros = new List<string>();
        if (filtros.Count == 0) return (true, erros);

        Dictionary<string, object?>? variaveis = null;
        TimeZoneInfo? fuso = null;
        foreach (var grupo in filtros.GroupBy(f => f.Grupo))
        {
            var todos = true;
            foreach (var f in grupo.OrderBy(f => f.Ordem))
            {
                bool ok;
                if (f.Operador == OperadorFiltro.Formula)
                {
                    // O contexto do registro é montado uma vez por execução, só se houver condição por fórmula.
                    variaveis ??= await MontarVariaveisFormulaAsync(fila, ct);
                    fuso ??= await Fusos.FusoHorarioEmpresa.ObterAsync(db, fila.EmpresaId, ct);
                    var r = Infrastructure.Formulas.AvaliadorFormula.Avaliar(f.Valor ?? "", variaveis, fuso);
                    if (!r.Sucesso) { erros.Add(r.Erro ?? "erro ao avaliar a fórmula."); ok = false; }
                    else ok = r.Valor switch { bool b => b, decimal d => d != 0, string s => s.Length > 0, null => false, _ => true };
                }
                else ok = AvaliarFiltro(f, dados);
                if (!ok) { todos = false; break; }
            }
            if (todos) return (true, erros);
        }
        return (false, erros);
    }

    /// <summary>
    /// Variáveis da fórmula ($registro, $campos, $cliente...) como nas fórmulas de campo. Sem registro (gatilho periódico) ou
    /// com o registro excluído, a fórmula roda com $registro vazio.
    /// </summary>
    private async Task<Dictionary<string, object?>> MontarVariaveisFormulaAsync(FilaAutomacao fila, CancellationToken ct)
    {
        var vazio = new Dictionary<string, object?> { ["$registro"] = new Dictionary<string, object?>(), ["$campos"] = new Dictionary<string, object?>() };
        if (fila.RegistroId is not long id) return vazio;

        var personalizados = new List<Campo>();
        var valores = new List<ValorCampo>();
        if (Formulas.RecalculadorFormulas.Entidades.Contains(fila.EntidadeAlvo))
        {
            personalizados = await db.Campos.IgnoreQueryFilters().AsNoTracking()
                .Where(c => c.EmpresaId == fila.EmpresaId && c.Ativo && c.EntidadeAlvo == fila.EntidadeAlvo && !c.Nativo)
                .OrderBy(c => c.Ordem).ThenBy(c => c.Id).ToListAsync(ct);
            valores = await db.ValoresCampo.IgnoreQueryFilters().AsNoTracking()
                .Where(v => v.EmpresaId == fila.EmpresaId && v.EntidadeAlvo == fila.EntidadeAlvo && v.RegistroId == id).ToListAsync(ct);
        }
        return await new Formulas.MontadorContextoFormula(db).MontarAsync(fila.EntidadeAlvo, id, fila.EmpresaId, personalizados, valores, ct) ?? vazio;
    }

    private static Dictionary<string, string?> ParseDadosEvento(string? dadosEvento)
    {
        var resultado = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(dadosEvento)) return resultado;

        try
        {
            using var doc = JsonDocument.Parse(dadosEvento);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return resultado;
            foreach (var prop in doc.RootElement.EnumerateObject())
                resultado[prop.Name] = prop.Value.ValueKind == JsonValueKind.Null ? null : prop.Value.ToString();
        }
        catch (JsonException) { }

        return resultado;
    }

    private static bool AvaliarFiltro(FiltroAutomacao filtro, Dictionary<string, string?> dados)
    {
        dados.TryGetValue(filtro.CampoReferencia, out var valorCampo);
        var valorFiltro = filtro.Valor;

        return filtro.Operador switch
        {
            OperadorFiltro.Igual => string.Equals(valorCampo, valorFiltro, StringComparison.OrdinalIgnoreCase),
            OperadorFiltro.Diferente => !string.Equals(valorCampo, valorFiltro, StringComparison.OrdinalIgnoreCase),
            OperadorFiltro.Contem => valorCampo?.Contains(valorFiltro ?? "", StringComparison.OrdinalIgnoreCase) == true,
            OperadorFiltro.NaoContem => valorCampo?.Contains(valorFiltro ?? "", StringComparison.OrdinalIgnoreCase) != true,
            OperadorFiltro.Maior => valorCampo is not null && CompararNumerico(valorCampo, valorFiltro) > 0,
            OperadorFiltro.Menor => valorCampo is not null && CompararNumerico(valorCampo, valorFiltro) < 0,
            OperadorFiltro.MaiorOuIgual => valorCampo is not null && CompararNumerico(valorCampo, valorFiltro) >= 0,
            OperadorFiltro.MenorOuIgual => valorCampo is not null && CompararNumerico(valorCampo, valorFiltro) <= 0,
            OperadorFiltro.Vazio => string.IsNullOrWhiteSpace(valorCampo),
            OperadorFiltro.NaoVazio => !string.IsNullOrWhiteSpace(valorCampo),
            OperadorFiltro.ComecaCom => valorCampo?.StartsWith(valorFiltro ?? "", StringComparison.OrdinalIgnoreCase) == true,
            OperadorFiltro.TerminaCom => valorCampo?.EndsWith(valorFiltro ?? "", StringComparison.OrdinalIgnoreCase) == true,
            // MudouPara/MudouDe não são suportados (o evento não traz o valor anterior): nunca satisfeitos
            _ => false
        };
    }

    private static int CompararNumerico(string? valorCampo, string? valorFiltro)
    {
        if (decimal.TryParse(valorCampo, NumberStyles.Number, CultureInfo.InvariantCulture, out var numCampo)
            && decimal.TryParse(valorFiltro, NumberStyles.Number, CultureInfo.InvariantCulture, out var numFiltro))
            return numCampo.CompareTo(numFiltro);

        // Datas ISO (comparação cronológica) ou, no limite, texto
        if (DateTime.TryParse(valorCampo, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dtCampo)
            && DateTime.TryParse(valorFiltro, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dtFiltro))
            return dtCampo.CompareTo(dtFiltro);

        return string.Compare(valorCampo, valorFiltro, StringComparison.OrdinalIgnoreCase);
    }

    // ---------------- Ações ----------------

    private async Task<string> ExecutarAcaoAsync(AcaoAutomacao acao, FilaAutomacao fila, CancellationToken ct)
    {
        logger.LogDebug("Executando {Tipo} automação {Id}", acao.Tipo, acao.AutomacaoId);
        using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(acao.Configuracao) ? "{}" : acao.Configuracao);
        var config = doc.RootElement;

        switch (acao.Tipo)
        {
            case TipoAcao.EditarDados: return await ExecutarEditarDadosAsync(config, fila, ct);
            case TipoAcao.CriarTarefa: return await ExecutarCriarTarefaAsync(config, fila, ct);
            case TipoAcao.AlterarStatus: return await ExecutarAlterarStatusAsync(config, fila, ct);
            case TipoAcao.MoverEtapa: return await ExecutarMoverEtapaAsync(config, fila, ct);
            case TipoAcao.ConcluirTarefa: return await ExecutarConcluirTarefaAsync(config, fila, ct);
            case TipoAcao.PerderNegocio: return await ExecutarPerderNegocioAsync(config, fila, ct);
            case TipoAcao.GanharNegocio: return await ExecutarGanharNegocioAsync(fila, ct);
            case TipoAcao.AdicionarColaborador: return await ExecutarAdicionarColaboradorAsync(config, fila, ct);
            case TipoAcao.AlterarResponsavel: return await ExecutarAlterarResponsavelAsync(config, fila, ct);
            case TipoAcao.AdicionarEtiqueta: return await ExecutarAdicionarEtiquetaAsync(config, fila, ct);
            case TipoAcao.RemoverEtiqueta: return await ExecutarRemoverEtiquetaAsync(config, fila, ct);
            case TipoAcao.CriarRegistroInteracao: return await ExecutarCriarRegistroInteracaoAsync(config, fila, ct);
            case TipoAcao.ExecutarWebhook: return await ExecutarWebhookAsync(config, ct);
            case TipoAcao.EnviarEmail: return await ExecutarEnviarEmailAsync(config, fila, ct);
            default:
                // NotificarUsuario, CriarContato, CriarProposta, ... não implementadas
                logger.LogWarning("Ação {Tipo} não implementada; ignorada (automação {Id})", acao.Tipo, acao.AutomacaoId);
                return "ignorada (não implementada)";
        }
    }

    private async Task<string> ExecutarEditarDadosAsync(JsonElement config, FilaAutomacao fila, CancellationToken ct)
    {
        if (fila.RegistroId is null) return "ignorada (sem registro)";
        if (!config.TryGetProperty("alteracoes", out var alteracoes) || alteracoes.ValueKind != JsonValueKind.Array)
            throw new InvalidOperationException("Configuração inválida: 'alteracoes' ausente.");

        var entidade = await BuscarEntidadeAsync(fila.EntidadeAlvo, fila.RegistroId.Value, ct);
        if (entidade is null) return "ignorada (registro não encontrado)";
        if (entidade is Proposta { UltimaRevisao: false }) return "ignorada (revisão antiga da proposta)";

        var tipo = entidade.GetType();
        var nativos = new Dictionary<System.Reflection.PropertyInfo, object?>();
        var personalizados = new Dictionary<long, JsonElement>();
        foreach (var alteracao in alteracoes.EnumerateArray())
        {
            var valorJson = alteracao.GetProperty("valor");

            // Campo personalizado: { "campoId": 12, "valor": ... } (gravado com as regras do campo).
            if (alteracao.TryGetProperty("campoId", out var cid) && cid.TryGetInt64(out var campoId))
            {
                personalizados[campoId] = valorJson.Clone();
                continue;
            }

            var campo = alteracao.TryGetProperty("campo", out var c) ? c.GetString() : null;
            if (string.IsNullOrWhiteSpace(campo)) continue;

            // Apenas campos escalares graváveis e nunca os protegidos (Id, EmpresaId, Ativo, status do negócio...)
            var prop = CatalogoAutomacao.PropriedadeEditavel(tipo, campo)
                ?? throw new InvalidOperationException($"O campo '{campo}' não pode ser alterado.");

            var texto = valorJson.ValueKind switch
            {
                JsonValueKind.Null => null,
                JsonValueKind.String => valorJson.GetString(),
                JsonValueKind.True => "true",
                JsonValueKind.False => "false",
                _ => valorJson.GetRawText()
            };
            nativos[prop] = ConverterValor(texto, prop.PropertyType, campo);
        }

        if (nativos.Count > 0)
        {
            if (entidade is Negocio)
            {
                // Negócio passa pelas regras do serviço: funil, etapa, checklist, contato, responsável, aprovação.
                var delta = new Microsoft.AspNetCore.OData.Deltas.Delta<Negocio>();
                foreach (var (prop, valor) in nativos) delta.TrySetPropertyValue(prop.Name, valor);
                await negocios.AtualizarAsync(entidade.Id, delta, ct);
            }
            else
            {
                foreach (var (prop, valor) in nativos) prop.SetValue(entidade, valor);
                await db.SaveChangesAsync(ct);
            }
        }
        if (personalizados.Count > 0)
            await valoresCampo.SalvarAsync(fila.EntidadeAlvo, entidade.Id, personalizados, ct);
        return $"OK ({nativos.Count + personalizados.Count} campo(s))";
    }

    private async Task<string> ExecutarCriarTarefaAsync(JsonElement config, FilaAutomacao fila, CancellationToken ct)
    {
        var titulo = config.TryGetProperty("titulo", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
        var descricao = config.TryGetProperty("descricao", out var ds) && ds.ValueKind == JsonValueKind.String ? ds.GetString() : null;
        var prazo = config.TryGetProperty("prazo", out var p) && p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out var dias) ? dias : 3;

        var atividade = new Atividade
        {
            EmpresaId = fila.EmpresaId,
            Titulo = string.IsNullOrWhiteSpace(titulo) ? "Tarefa automática" : titulo!,
            Descricao = string.IsNullOrWhiteSpace(descricao) ? null : descricao,
            DataVencimento = DateTime.UtcNow.AddDays(Math.Clamp(prazo, 0, 3650)),
        };

        // Liga a tarefa ao registro (e ao cliente dele) e herda o responsável do registro, como na tela.
        long? responsavelDoRegistro = null;
        if (fila.RegistroId is long rid)
        {
            switch (fila.EntidadeAlvo)
            {
                case EntidadeAlvo.Cliente:
                    atividade.ClienteId = rid;
                    responsavelDoRegistro = await db.Clientes.Where(x => x.Id == rid).Select(x => x.ResponsavelId).FirstOrDefaultAsync(ct);
                    break;
                case EntidadeAlvo.Negocio:
                    var n = await db.Negocios.AsNoTracking().Where(x => x.Id == rid).Select(x => new { x.ClienteId, x.ResponsavelId }).FirstOrDefaultAsync(ct);
                    atividade.NegocioId = rid;
                    atividade.ClienteId = n?.ClienteId;
                    responsavelDoRegistro = n?.ResponsavelId;
                    break;
                case EntidadeAlvo.PessoaContato:
                    atividade.PessoaContatoId = rid;
                    atividade.ClienteId = await db.PessoasContato.Where(x => x.Id == rid).Select(x => (long?)x.ClienteId).FirstOrDefaultAsync(ct);
                    break;
                case EntidadeAlvo.Proposta:
                    var pr = await db.Propostas.AsNoTracking().Where(x => x.Id == rid).Select(x => new { x.ClienteId, x.NegocioId, x.ResponsavelId }).FirstOrDefaultAsync(ct);
                    atividade.ClienteId = pr?.ClienteId;
                    atividade.NegocioId = pr?.NegocioId;
                    responsavelDoRegistro = pr?.ResponsavelId;
                    break;
            }
        }
        // "Não repetir": se já há tarefa aberta com o mesmo título nos mesmos vínculos, não cria outra.
        if (config.TryGetProperty("naoRepetir", out var nr) && nr.ValueKind == JsonValueKind.True)
        {
            var (cli, neg, pes) = (atividade.ClienteId, atividade.NegocioId, atividade.PessoaContatoId);
            var existente = await db.Atividades.AsNoTracking()
                .Where(a => a.EmpresaId == fila.EmpresaId && !a.Concluida && a.Titulo == atividade.Titulo
                    && a.ClienteId == cli && a.NegocioId == neg && a.PessoaContatoId == pes)
                .Select(a => (long?)a.Id).FirstOrDefaultAsync(ct);
            if (existente is not null) return $"ignorada (já existe tarefa aberta igual: atividade {existente})";
        }

        long? responsavelId = config.TryGetProperty("responsavelId", out var rEl) && rEl.ValueKind == JsonValueKind.Number && rEl.TryGetInt64(out var rv) ? rv : null;
        if (responsavelId is not null && !await UsuarioAtivoAsync(responsavelId.Value, ct)) responsavelId = null;
        atividade.ResponsavelId = responsavelId ?? responsavelDoRegistro;

        // Tipo configurado; se foi excluído depois (ou não veio), cai no tipo padrão da empresa.
        long? tipoId = config.TryGetProperty("tipoAtividadeId", out var tipoEl) && tipoEl.ValueKind == JsonValueKind.Number
            && tipoEl.TryGetInt64(out var tid) ? tid : null;
        if (tipoId is not null && !await db.TiposAtividade.AnyAsync(x => x.Id == tipoId, ct)) tipoId = null;
        atividade.TipoAtividadeId = tipoId ?? await AST.Comercial.Application.Servicos.AtividadeServico.TipoPadraoAsync(db, ct);

        db.Atividades.Add(atividade);
        await db.SaveChangesAsync(ct);
        await PublicarAsync("Atividade", atividade.Id, "Criado", ct);
        return $"OK (atividade {atividade.Id})";
    }

    private Task<bool> UsuarioAtivoAsync(long usuarioId, CancellationToken ct)
        => db.Usuarios.AnyAsync(u => u.Id == usuarioId && u.Tipo == TipoUsuario.Normal, ct);

    private Task PublicarAsync(string entidade, long registroId, string gatilho, CancellationToken ct)
        => publicador.PublicarEventoAsync(new EventoAutomacao
        {
            EmpresaId = db.EmpresaIdAtual, RegistroId = registroId, EntidadeAlvo = entidade, Gatilho = gatilho, DisparadoPor = db.UsuarioAtual,
        }, ct);

    /// <summary>
    /// Troca o status pelas ações próprias do negócio: status de ganho = ganhar, de perda = perder, aberto num negócio
    /// fechado = reabrir. Assim valem pendências, motivo exigido, checklist, aprovação e a integração (ERP).
    /// </summary>
    private async Task<string> ExecutarAlterarStatusAsync(JsonElement config, FilaAutomacao fila, CancellationToken ct)
    {
        if (fila.RegistroId is null || fila.EntidadeAlvo != EntidadeAlvo.Negocio) return "ignorada (requer negócio)";
        if (!config.TryGetProperty("statusId", out var statusEl) || !statusEl.TryGetInt64(out var statusId))
            throw new InvalidOperationException("Configuração inválida: 'statusId' ausente.");

        var status = await db.StatusNegocios.AsNoTracking().FirstOrDefaultAsync(s => s.Id == statusId, ct)
            ?? throw new InvalidOperationException($"Status {statusId} não existe nesta empresa.");
        var negocio = await db.Negocios.AsNoTracking().FirstOrDefaultAsync(n => n.Id == fila.RegistroId, ct);
        if (negocio is null) return "ignorada (negócio não encontrado)";
        if (negocio.StatusId == statusId) return "OK (já estava no status)";
        await Application.Negocios.StatusPorFunil.GarantirAsync(db, negocio.FunilId, status, ct); // fora do funil: recusa antes de mexer no negócio

        var tipoAtual = await db.StatusNegocios.AsNoTracking().Where(s => s.Id == negocio.StatusId)
            .Select(s => (TipoStatusNegocio?)s.TipoBase).FirstOrDefaultAsync(ct);
        var situacao = Application.Negocios.RegrasFechamentoNegocio.Situacao(tipoAtual, negocio.FechadoEm);
        if (situacao != status.TipoBase)
        {
            switch (status.TipoBase)
            {
                case TipoStatusNegocio.Ganho:
                    await negocios.GanharAsync(negocio.Id, ct);
                    break;
                case TipoStatusNegocio.Perdido:
                    await negocios.PerderAsync(negocio.Id, null, ct);
                    break;
                default:
                    if (situacao is TipoStatusNegocio.Ganho or TipoStatusNegocio.Perdido) await negocios.ReabrirAsync(negocio.Id, ct);
                    break;
            }
        }
        // Mais de um status do mesmo tipo (ex.: "Ganho" e "Ganho com desconto"): acerta o escolhido.
        var atual = await db.Negocios.AsNoTracking().Where(n => n.Id == negocio.Id).Select(n => n.StatusId).FirstAsync(ct);
        if (atual != statusId)
        {
            var delta = new Microsoft.AspNetCore.OData.Deltas.Delta<Negocio>();
            delta.TrySetPropertyValue(nameof(Negocio.StatusId), statusId);
            await negocios.AtualizarAsync(negocio.Id, delta, ct);
        }
        return "OK";
    }

    private async Task<string> ExecutarPerderNegocioAsync(JsonElement config, FilaAutomacao fila, CancellationToken ct)
    {
        if (fila.RegistroId is null || fila.EntidadeAlvo != EntidadeAlvo.Negocio) return "ignorada (requer negócio)";
        long? motivo = config.TryGetProperty("motivoPerdaId", out var m) && m.ValueKind == JsonValueKind.Number && m.TryGetInt64(out var mv) ? mv : null;
        await negocios.PerderAsync(fila.RegistroId.Value, motivo, ct);
        return "OK";
    }

    private async Task<string> ExecutarGanharNegocioAsync(FilaAutomacao fila, CancellationToken ct)
    {
        if (fila.RegistroId is null || fila.EntidadeAlvo != EntidadeAlvo.Negocio) return "ignorada (requer negócio)";
        await negocios.GanharAsync(fila.RegistroId.Value, ct);
        return "OK";
    }

    private async Task<string> ExecutarAdicionarColaboradorAsync(JsonElement config, FilaAutomacao fila, CancellationToken ct)
    {
        if (fila.RegistroId is not long rid) return "ignorada (sem registro)";
        if (!config.TryGetProperty("usuarioId", out var u) || !u.TryGetInt64(out var usuarioId))
            throw new InvalidOperationException("Configuração inválida: 'usuarioId' ausente.");

        switch (fila.EntidadeAlvo)
        {
            case EntidadeAlvo.Negocio:
            {
                var atuais = (await colaboradores.ListarDoNegocioAsync(rid, ct)).Select(c => c.Id).ToList();
                if (atuais.Contains(usuarioId)) return "OK (já era colaborador)";
                await colaboradores.DefinirDoNegocioAsync(rid, [.. atuais, usuarioId], ct);
                return "OK";
            }
            case EntidadeAlvo.Cliente:
            {
                var atuais = (await colaboradores.ListarDoClienteAsync(rid, ct)).Select(c => c.Id).ToList();
                if (atuais.Contains(usuarioId)) return "OK (já era colaborador)";
                await colaboradores.DefinirDoClienteAsync(rid, [.. atuais, usuarioId], ct);
                return "OK";
            }
            default:
                return "ignorada (requer negócio ou cliente)";
        }
    }

    private async Task<string> ExecutarAlterarResponsavelAsync(JsonElement config, FilaAutomacao fila, CancellationToken ct)
    {
        if (fila.RegistroId is not long rid) return "ignorada (sem registro)";
        if (!config.TryGetProperty("usuarioId", out var u) || !u.TryGetInt64(out var usuarioId))
            throw new InvalidOperationException("Configuração inválida: 'usuarioId' ausente.");
        if (!await UsuarioAtivoAsync(usuarioId, ct))
            throw new Application.RegraNegocioException("O responsável escolhido na automação não existe ou está inativo.");

        if (fila.EntidadeAlvo == EntidadeAlvo.Negocio)
        {
            var delta = new Microsoft.AspNetCore.OData.Deltas.Delta<Negocio>();
            delta.TrySetPropertyValue(nameof(Negocio.ResponsavelId), (long?)usuarioId);
            await negocios.AtualizarAsync(rid, delta, ct);
            return "OK";
        }
        var entidade = await BuscarEntidadeAsync(fila.EntidadeAlvo, rid, ct);
        if (entidade is null) return "ignorada (registro não encontrado)";
        if (entidade is Proposta { UltimaRevisao: false }) return "ignorada (revisão antiga da proposta)";
        var prop = entidade.GetType().GetProperty("ResponsavelId");
        if (prop is null) return "ignorada (o registro não tem responsável)";
        prop.SetValue(entidade, (long?)usuarioId);
        await db.SaveChangesAsync(ct);
        return "OK";
    }

    /// <summary>Move pelas regras do funil (retorno, pular etapa, checklist, remanejamento) e dispara "Etapa mudou".</summary>
    private async Task<string> ExecutarMoverEtapaAsync(JsonElement config, FilaAutomacao fila, CancellationToken ct)
    {
        if (fila.RegistroId is null || fila.EntidadeAlvo != EntidadeAlvo.Negocio) return "ignorada (requer negócio)";
        if (!config.TryGetProperty("etapaId", out var etapaEl) || !etapaEl.TryGetInt64(out var etapaId))
            throw new InvalidOperationException("Configuração inválida: 'etapaId' ausente.");

        var etapa = await db.EtapasFunil.AsNoTracking().FirstOrDefaultAsync(e => e.Id == etapaId, ct)
            ?? throw new InvalidOperationException($"Etapa {etapaId} não existe nesta empresa.");

        var negocio = await db.Negocios.AsNoTracking().FirstOrDefaultAsync(n => n.Id == fila.RegistroId, ct);
        if (negocio is null) return "ignorada (negócio não encontrado)";
        if (negocio.EtapaId == etapa.Id) return "OK (já estava na etapa)";

        var delta = new Microsoft.AspNetCore.OData.Deltas.Delta<Negocio>();
        delta.TrySetPropertyValue(nameof(Negocio.EtapaId), etapa.Id);
        delta.TrySetPropertyValue(nameof(Negocio.FunilId), etapa.FunilId);
        await negocios.AtualizarAsync(negocio.Id, delta, ct);
        return "OK";
    }

    /// <summary>
    /// Atividade: conclui a própria. Negócio ou cliente: conclui as tarefas abertas ligadas a ele
    /// (só do tipo escolhido, se houver). Cada conclusão dispara "Concluído".
    /// </summary>
    private async Task<string> ExecutarConcluirTarefaAsync(JsonElement config, FilaAutomacao fila, CancellationToken ct)
    {
        if (fila.RegistroId is not long rid) return "ignorada (sem registro)";
        long? tipoId = config.ValueKind == JsonValueKind.Object && config.TryGetProperty("tipoAtividadeId", out var tEl)
            && tEl.ValueKind == JsonValueKind.Number && tEl.TryGetInt64(out var tv) ? tv : null;

        var q = db.Atividades.Where(a => !a.Concluida);
        q = fila.EntidadeAlvo switch
        {
            EntidadeAlvo.Atividade => q.Where(a => a.Id == rid),
            EntidadeAlvo.Negocio => q.Where(a => a.NegocioId == rid),
            EntidadeAlvo.Cliente => q.Where(a => a.ClienteId == rid),
            _ => q.Where(a => false),
        };
        if (tipoId is not null && fila.EntidadeAlvo != EntidadeAlvo.Atividade) q = q.Where(a => a.TipoAtividadeId == tipoId);
        var abertas = await q.ToListAsync(ct);
        if (abertas.Count == 0) return "OK (nenhuma tarefa aberta)";

        var agora = DateTime.UtcNow;
        foreach (var a in abertas) { a.Concluida = true; a.ConcluidaEm = agora; }
        await db.SaveChangesAsync(ct);
        foreach (var a in abertas) await PublicarAsync("Atividade", a.Id, "Concluido", ct);
        return $"OK ({abertas.Count} tarefa(s))";
    }

    private async Task<string> ExecutarAdicionarEtiquetaAsync(JsonElement config, FilaAutomacao fila, CancellationToken ct)
    {
        if (fila.RegistroId is null) return "ignorada (sem registro)";
        if (!config.TryGetProperty("etiquetaId", out var etEl) || !etEl.TryGetInt64(out var etiquetaId))
            throw new InvalidOperationException("Configuração inválida: 'etiquetaId' ausente.");

        if (!await db.Etiquetas.AnyAsync(e => e.Id == etiquetaId, ct))
            throw new InvalidOperationException($"Etiqueta {etiquetaId} não existe nesta empresa.");

        // Confere o "Vale para" (recusa pela regra) e emite "Etiqueta adicionada" marcado com esta automação.
        var adicionou = await new Application.Servicos.EtiquetasDoRegistro(db, publicador)
            .AdicionarAsync(fila.EntidadeAlvo, fila.RegistroId.Value, etiquetaId, ct);
        return adicionou ? "OK" : "OK (já possuía)";
    }

    private async Task<string> ExecutarRemoverEtiquetaAsync(JsonElement config, FilaAutomacao fila, CancellationToken ct)
    {
        if (fila.RegistroId is null) return "ignorada (sem registro)";
        if (!config.TryGetProperty("etiquetaId", out var etEl) || !etEl.TryGetInt64(out var etiquetaId))
            throw new InvalidOperationException("Configuração inválida: 'etiquetaId' ausente.");

        // Sem IgnoreQueryFilters: o filtro global restringe à empresa do item e aos vínculos ativos. Emite "Etiqueta removida".
        var removeu = await new Application.Servicos.EtiquetasDoRegistro(db, publicador)
            .RemoverAsync(fila.EntidadeAlvo, fila.RegistroId.Value, etiquetaId, ct);
        return removeu ? "OK" : "OK (não possuía)";
    }

    private async Task<string> ExecutarCriarRegistroInteracaoAsync(JsonElement config, FilaAutomacao fila, CancellationToken ct)
    {
        var descricao = config.TryGetProperty("descricao", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString() : null;

        // Tipo configurado; se foi excluído depois (ou não veio), cai no tipo padrão da empresa.
        long? tipoId = config.TryGetProperty("tipoInteracaoId", out var tipoEl) && tipoEl.ValueKind == JsonValueKind.Number
            && tipoEl.TryGetInt64(out var tid) ? tid : null;
        if (tipoId is not null && !await db.TiposInteracao.AnyAsync(x => x.Id == tipoId, ct)) tipoId = null;
        tipoId ??= await db.TiposInteracao.OrderByDescending(x => x.Padrao).ThenBy(x => x.Ordem).ThenBy(x => x.Id)
            .Select(x => (long?)x.Id).FirstOrDefaultAsync(ct);

        db.RegistrosAlteracao.Add(new RegistroAlteracao
        {
            TipoInteracaoId = tipoId,
            Usuario = db.UsuarioIdAtual is null ? "Automação" : db.UsuarioAtual, // com o usuário de automação do funil, assina como ele
            Acao = "AutomacaoExecutada",
            EntidadeAlvo = fila.EntidadeAlvo,
            RegistroId = fila.RegistroId ?? 0,
            Titulo = string.IsNullOrWhiteSpace(descricao) ? "Registro de automação" : descricao,
            DadosDepois = fila.DadosEvento
        });
        await db.SaveChangesAsync(ct);
        return "OK";
    }

    private async Task<string> ExecutarWebhookAsync(JsonElement config, CancellationToken ct)
    {
        var url = config.TryGetProperty("url", out var u) && u.ValueKind == JsonValueKind.String ? u.GetString() : null;
        var erroUrl = CatalogoAutomacao.ValidarUrlWebhook(url);
        if (erroUrl is not null) throw new InvalidOperationException($"Webhook bloqueado: {erroUrl}");

        var metodo = config.TryGetProperty("metodo", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString()!.ToUpperInvariant() : "POST";
        var corpo = config.TryGetProperty("corpo", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString() : null;

        // O destino é validado novamente na conexão (anti-SSRF / DNS rebinding): só IPs públicos
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseProxy = false,
            ConnectTimeout = TimeSpan.FromSeconds(10),
            ConnectCallback = async (ctx, token) =>
            {
                var ips = await Dns.GetHostAddressesAsync(ctx.DnsEndPoint.Host, token);
                if (ips.Length == 0 || ips.Any(CatalogoAutomacao.EhEnderecoPrivado))
                    throw new HttpRequestException("Destino do webhook aponta para endereço local/privado.");
                var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                try
                {
                    await socket.ConnectAsync(ips, ctx.DnsEndPoint.Port, token);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch { socket.Dispose(); throw; }
            }
        };

        using var httpClient = new HttpClient(handler, disposeHandler: true) { Timeout = TimeSpan.FromSeconds(30) };
        using var request = new HttpRequestMessage(new HttpMethod(metodo), url);

        if (config.TryGetProperty("headers", out var headers) && headers.ValueKind == JsonValueKind.Object)
        {
            foreach (var header in headers.EnumerateObject())
                if (header.Value.ValueKind == JsonValueKind.String)
                    request.Headers.TryAddWithoutValidation(header.Name, header.Value.GetString());
        }

        if (corpo is not null && metodo is not "GET" and not "DELETE")
            request.Content = new StringContent(corpo, System.Text.Encoding.UTF8, "application/json");

        using var response = await httpClient.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"Webhook respondeu HTTP {(int)response.StatusCode}.");
        return $"OK (HTTP {(int)response.StatusCode})";
    }

    // ---------------- E-mail ----------------

    private const int MaximoDestinatariosEmail = 10;

    /// <summary>
    /// Prepara o e-mail (destinatário, assunto e corpo com as variáveis do registro, valores escapados) e o deixa na fila de envio
    /// do item; quem envia é <see cref="EnviarEmailsPendentesAsync"/>, depois do commit. Sem e-mail configurado no servidor, falha
    /// (e a tentativa seguinte do item pode dar certo se a configuração for corrigida; nada saiu antes).
    /// </summary>
    private async Task<string> ExecutarEnviarEmailAsync(JsonElement config, FilaAutomacao fila, CancellationToken ct)
    {
        if (!email.Configurado)
            throw new Email.EmailIndisponivelException("O envio de e-mail não está configurado no servidor (Email:Smtp:Host); a ação Enviar e-mail não foi executada.");

        var dados = await Application.Documentos.CarregadorDadosDocumento.CarregarRegistroAsync(db, fila.EntidadeAlvo, fila.RegistroId, ct);
        var para = await DestinatariosEmailAsync(config, dados, ct);
        if (para.Count == 0) return "ignorada (sem destinatário válido)";
        var copia = EnderecosValidos(config, "copia").Where(c => !para.Contains(c, StringComparer.OrdinalIgnoreCase)).ToList();

        var assunto = Application.Documentos.ModeloMensagem.Texto(TextoDe(config, "assunto"), dados);
        if (assunto.Length == 0) assunto = "Aviso do AST Comercial";
        if (assunto.Length > 200) assunto = assunto[..200];
        var (html, texto) = Application.Documentos.ModeloMensagem.Corpo(TextoDe(config, "corpo"), dados);

        emailsPendentes.Add((-1, new Email.MensagemEmail(para, copia, assunto, html, texto, null, null, [])));
        return $"OK (e-mail para {string.Join(", ", para)})";
    }

    private static string? TextoDe(JsonElement config, string chave)
        => config.TryGetProperty(chave, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static IEnumerable<string> EnderecosValidos(JsonElement config, string chave)
    {
        if (!config.TryGetProperty(chave, out var lista) || lista.ValueKind != JsonValueKind.Array) return [];
        return lista.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!.Trim())
            .Where(Email.EnvioEmailSmtp.EnderecoValido);
    }

    private static string? EmailDoObjeto(Application.Documentos.DadosDocumento dados, string raiz)
        => dados.Raizes.TryGetValue(raiz, out var r) && r.TentarObter("Email", out var v) ? v.Valor as string : null;

    private async Task<List<string>> DestinatariosEmailAsync(JsonElement config, Application.Documentos.DadosDocumento dados, CancellationToken ct)
    {
        var candidatos = new List<string?>();
        if (config.TryGetProperty("destinatario", out var d) && d.ValueKind == JsonValueKind.Object)
        {
            switch (TextoDe(d, "tipo"))
            {
                case "responsavel": candidatos.Add(EmailDoObjeto(dados, "usuario")); break;
                case "cliente": candidatos.Add(EmailDoObjeto(dados, "cliente")); break;
                case "contato": candidatos.Add(EmailDoObjeto(dados, "contato")); break;
                case "usuario":
                    if (d.TryGetProperty("usuarioId", out var u) && u.ValueKind == JsonValueKind.Number && u.TryGetInt64(out var usuarioId))
                        candidatos.Add(await db.Usuarios.Where(x => x.Id == usuarioId && x.Tipo == TipoUsuario.Normal).Select(x => x.Email).FirstOrDefaultAsync(ct));
                    break;
                case "emails": candidatos.AddRange(EnderecosValidos(d, "emails")); break;
            }
        }
        return candidatos.Select(x => x?.Trim()).Where(x => Email.EnvioEmailSmtp.EnderecoValido(x)).Select(x => x!)
            .Distinct(StringComparer.OrdinalIgnoreCase).Take(MaximoDestinatariosEmail).ToList();
    }

    /// <summary>Envia os e-mails do item (já com as ações gravadas). Devolve a mensagem de erro se algum não saiu.</summary>
    private async Task<string?> EnviarEmailsPendentesAsync(List<string> detalhes, CancellationToken ct)
    {
        string? erro = null;
        var pendentes = emailsPendentes.ToList();
        emailsPendentes.Clear();
        foreach (var (indice, mensagem) in pendentes)
        {
            try { await email.EnviarAsync(mensagem, ct); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Falha ao enviar o e-mail da automação ({Assunto})", mensagem.Assunto);
                var motivo = ex.Message.Length > 300 ? ex.Message[..300] : ex.Message;
                if (indice >= 0 && indice < detalhes.Count) detalhes[indice] = $"EnviarEmail: falhou ({motivo})";
                erro ??= Truncar($"As ações foram concluídas, mas o e-mail não foi enviado: {motivo}");
            }
        }
        return erro;
    }

    /// <summary>Falha que não deve ser repetida pela fila (repetir refaria as ações já gravadas).</summary>
    private async Task MarcarFalhaDefinitivaAsync(long filaId, string erro, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        var agora = DateTime.UtcNow;
        await db.FilaAutomacao.Where(f => f.Id == filaId).ExecuteUpdateAsync(s => s
            .SetProperty(f => f.Status, StatusFila.FalhaDefinitiva)
            .SetProperty(f => f.UltimoErro, erro)
            .SetProperty(f => f.FinalizadoEm, agora)
            .SetProperty(f => f.ProximaTentativa, (DateTime?)null), ct);
    }

    private async Task<EntidadeBase?> BuscarEntidadeAsync(EntidadeAlvo tipo, long id, CancellationToken ct) => tipo switch
    {
        EntidadeAlvo.Cliente => await db.Clientes.FirstOrDefaultAsync(e => e.Id == id, ct),
        EntidadeAlvo.PessoaContato => await db.PessoasContato.FirstOrDefaultAsync(e => e.Id == id, ct),
        EntidadeAlvo.Negocio => await db.Negocios.FirstOrDefaultAsync(e => e.Id == id, ct),
        EntidadeAlvo.Atividade => await db.Atividades.FirstOrDefaultAsync(e => e.Id == id, ct),
        EntidadeAlvo.Produto => await db.Produtos.FirstOrDefaultAsync(e => e.Id == id, ct),
        EntidadeAlvo.Proposta => await db.Propostas.FirstOrDefaultAsync(e => e.Id == id, ct),
        _ => null
    };

    private static object? ConverterValor(string? valor, Type tipo, string campo)
    {
        var tipoBase = Nullable.GetUnderlyingType(tipo) ?? tipo;
        var aceitaNulo = Nullable.GetUnderlyingType(tipo) is not null || !tipo.IsValueType;

        if (valor is null)
            return aceitaNulo ? null : throw new InvalidOperationException($"O campo '{campo}' não aceita valor nulo.");

        if (tipoBase == typeof(string)) return valor;
        if (tipoBase == typeof(int) && int.TryParse(valor, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i)) return i;
        if (tipoBase == typeof(long) && long.TryParse(valor, NumberStyles.Integer, CultureInfo.InvariantCulture, out var l)) return l;
        if (tipoBase == typeof(decimal) && decimal.TryParse(valor, NumberStyles.Number, CultureInfo.InvariantCulture, out var d)) return d;
        if (tipoBase == typeof(double) && double.TryParse(valor, NumberStyles.Float, CultureInfo.InvariantCulture, out var db2)) return db2;
        if (tipoBase == typeof(bool) && bool.TryParse(valor, out var b)) return b;
        if (tipoBase == typeof(DateTime) && DateTime.TryParse(valor, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var dt)) return dt;
        if (tipoBase.IsEnum && Enum.TryParse(tipoBase, valor, true, out var e) && Enum.IsDefined(tipoBase, e!)) return e;

        throw new InvalidOperationException($"Valor '{valor}' inválido para o campo '{campo}'.");
    }
}
