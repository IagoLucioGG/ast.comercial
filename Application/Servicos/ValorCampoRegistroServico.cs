using System.Text.Json;
using AST.Comercial.Application.Campos;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Servicos;

public class ValorCampoRegistroServico(AppDbContext db) : IValorCampoRegistroServico
{
    public async Task<Dictionary<long, object?>> ObterAsync(EntidadeAlvo entidade, long registroId, CancellationToken ct = default)
    {
        await ExigirRegistroAsync(db, entidade, registroId, ct);
        await ExigirAcessoUsuarioEquipeAsync(db, entidade, registroId, escrita: false, ct);
        var valores = await db.ValoresCampo.AsNoTracking()
            .Include(v => v.Campo)
            .Where(v => v.EntidadeAlvo == entidade && v.RegistroId == registroId)
            .ToListAsync(ct);
        // Campo com "visível para" restrito não sai para quem não está na lista.
        var quem = db.QuemAcessaAtual;
        // Campo só de seção do formulário que o usuário não vê também não sai.
        var ocultosPorSecao = await VisibilidadeSecoes.CamposOcultosAsync(db, entidade, quem, ct);
        valores = valores.Where(v => PermissoesCampo.PodeVer(v.Campo, quem) && !ocultosPorSecao.Contains(v.CampoId)).ToList();
        var resultado = valores.ToDictionary(v => v.CampoId, v => ConversorValorCampo.Ler(v, v.Campo));

        // Referência volta como { id, nome } para a tela mostrar o nome sem outra consulta.
        foreach (var grupo in valores.Where(v => v.Campo.Tipo == TipoCampo.Referencia && v.Campo.EntidadeReferencia is not null && v.ReferenciaValorId is not null)
                     .GroupBy(v => v.Campo.EntidadeReferencia!.Value))
        {
            var nomes = await ReferenciasCampo.NomesAsync(db, grupo.Key, grupo.Select(v => v.ReferenciaValorId!.Value).Distinct().ToList(), ct);
            foreach (var v in grupo)
                resultado[v.CampoId] = new ReferenciaValor(v.ReferenciaValorId!.Value, nomes.GetValueOrDefault(v.ReferenciaValorId.Value, $"#{v.ReferenciaValorId}"));
        }
        // Anexo volta como lista de { id, nome, tamanho, tipo }.
        var anexos = valores.Where(v => v.Campo.Tipo == TipoCampo.Anexo).ToList();
        if (anexos.Count > 0)
        {
            var arquivoIds = anexos.SelectMany(v => v.OpcoesValorIds).Distinct().ToList();
            var arquivos = await db.ArquivosCampo.AsNoTracking().Where(a => arquivoIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, ct);
            foreach (var v in anexos)
                resultado[v.CampoId] = v.OpcoesValorIds.Where(arquivos.ContainsKey)
                    .Select(i => new ArquivoValor(i, arquivos[i].NomeOriginal, arquivos[i].Tamanho, arquivos[i].TipoConteudo)).ToList();
        }
        // Consentimento volta como { aceito, revogado, em, versao, origem, usuarioNome...}; Assinatura como { arquivoId, assinadaEm, usuarioNome }.
        foreach (var v in valores.Where(v => v.Campo.Tipo == TipoCampo.Consentimento))
            resultado[v.CampoId] = ConsentimentoCampoServico.Ler(v);
        foreach (var v in valores.Where(v => v.Campo.Tipo == TipoCampo.Assinatura))
            resultado[v.CampoId] = v.OpcoesValorIds.Count == 0 ? null : new AssinaturaValor(v.OpcoesValorIds[0], v.ValorDataHora ?? v.CriadoEm, v.UsuarioValorId, v.UsuarioValorNome);
        return resultado;
    }

    /// <summary>
    /// Usuários e equipes: o valor dos campos é dado de cadastro. Só o administrador grava; ler, só o administrador, o próprio usuário
    /// ou quem é da equipe. Sem perfil (serviço de fundo) não restringe.
    /// </summary>
    internal static Task ExigirAcessoUsuarioEquipeAsync(AppDbContext db, EntidadeAlvo entidade, long registroId, bool escrita, CancellationToken ct)
    {
        if (entidade is not (EntidadeAlvo.Usuario or EntidadeAlvo.Equipe) || db.PerfilAtual is null or PerfilUsuario.Administrador) return Task.CompletedTask;
        if (escrita) throw new AcessoNegadoException("Só o administrador altera os campos de usuários e equipes.");
        var proprio = entidade == EntidadeAlvo.Usuario ? db.UsuarioIdAtual == registroId : db.EquipesAtual.Contains(registroId);
        if (!proprio) throw new AcessoNegadoException("Você só vê os campos do seu usuário e das suas equipes.");
        return Task.CompletedTask;
    }

    public sealed record ReferenciaValor(long Id, string Nome);
    public sealed record ArquivoValor(long Id, string Nome, long Tamanho, string Tipo);

    public Task SalvarAsync(EntidadeAlvo entidade, long registroId, IReadOnlyDictionary<long, JsonElement> valores, CancellationToken ct = default)
        => SalvarAsync(entidade, registroId, valores, ConsentimentoCampoServico.OrigemTela, ct);

    /// <summary>Grava os valores; <paramref name="origemConsentimento"/> (Tela, Importação...) fica no aceite dos campos Consentimento marcados agora.</summary>
    public async Task SalvarAsync(EntidadeAlvo entidade, long registroId, IReadOnlyDictionary<long, JsonElement> valores, string origemConsentimento, CancellationToken ct = default)
    {
        await ExigirRegistroAsync(db, entidade, registroId, ct);
        await ExigirAcessoUsuarioEquipeAsync(db, entidade, registroId, escrita: true, ct);
        if (entidade == EntidadeAlvo.Proposta) await Propostas.RevisoesProposta.ExigirUltimaAsync(db, registroId, ct);
        if (valores.Count == 0) return;
        // Proposta com modelo que tem formulário: os obrigatórios desse formulário também valem aqui.
        var exigidosForm = entidade == EntidadeAlvo.Proposta ? await Propostas.FormularioDoModelo.ObrigatoriosPersonalizadosAsync(db, registroId, ct) : [];

        var ids = valores.Keys.ToList();
        var campos = await db.Campos.Include(c => c.Opcoes).Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
        var existentes = await db.ValoresCampo.IgnoreQueryFilters()
            .Where(v => v.EmpresaId == db.EmpresaIdAtual && v.EntidadeAlvo == entidade && v.RegistroId == registroId)
            .ToDictionaryAsync(v => v.CampoId, ct);
        // Estado de cada campo para quem grava: fórmulas condicionais (com os dados atuais) + permissão por campo.
        // Bloqueio vale pelo que está gravado; obrigatório e oculto, pelo registro já com os valores enviados
        // (uma regra disparada pelo valor que está chegando passa a valer nesta mesma gravação).
        var avaliador = new Infrastructure.Formulas.AvaliadorCondicoesCampo(db);
        var estadosAntes = await avaliador.AvaliarAsync(entidade, registroId, db.EmpresaIdAtual, ct);
        var estados = estadosAntes.Count == 0 ? estadosAntes
            : await avaliador.AvaliarAsync(entidade, registroId, db.EmpresaIdAtual, ct,
                new Infrastructure.Formulas.ValoresEmEdicao(Personalizados: valores.ToDictionary(kv => kv.Key, kv => (object?)kv.Value)));
        var quem = db.QuemAcessaAtual;
        var ocultosPorSecao = await VisibilidadeSecoes.CamposOcultosAsync(db, entidade, quem, ct);
        long? grupoProduto = entidade == EntidadeAlvo.Produto
            ? await db.Produtos.AsNoTracking().Where(p => p.Id == registroId).Select(p => p.GrupoProdutoId).FirstOrDefaultAsync(ct) : null;
        Dictionary<string, object?>? variaveisRegistro = null;

        foreach (var (campoId, valor) in valores)
        {
            if (!campos.TryGetValue(campoId, out var campo))
                throw new RegraNegocioException($"Campo {campoId} não encontrado.");
            if (campo.EntidadeAlvo != entidade)
                throw new RegraNegocioException($"O campo \"{campo.Nome}\" não pertence a esta entidade.");
            if (campo.Nativo)
                throw new RegraNegocioException($"O campo \"{campo.Nome}\" é nativo e é gravado junto com o cadastro.");
            // Campo de produto que vale só para outros grupos: não recebe valor (esvaziar continua permitido).
            if (Produtos.CamposDeProduto.ForaDoGrupo(campo, grupoProduto) && !ConversorValorCampo.EhVazio(valor))
                throw new RegraNegocioException($"O campo \"{campo.Nome}\" não vale para o grupo deste produto.");
            // Campo calculado: o valor vem da fórmula (recalculada ao salvar); o que veio da tela é ignorado.
            if (!string.IsNullOrWhiteSpace(campo.Formula) && Infrastructure.Formulas.RecalculadorFormulas.TipoAceitaFormula(campo.Tipo))
                continue;

            existentes.TryGetValue(campoId, out var vc);
            if (campo.Tipo == TipoCampo.Anexo)
            {
                // Arquivos entram e saem pelo próprio campo (envio/exclusão); aqui só vale reenviar a lista que já existe.
                if (!PermissoesCampo.PodeVer(campo, quem) || ocultosPorSecao.Contains(campoId))
                    throw new AcessoNegadoException($"Você não tem acesso ao campo \"{campo.Nome}\".");
                var atuais = vc is { Ativo: true } ? vc.OpcoesValorIds : [];
                // Obrigatório (fixo, "obrigatório para" ou regra de campo): o registro precisa ter ao menos um arquivo.
                if (atuais.Count == 0 && estados.TryGetValue(campo.Chave, out var estadoAnexo) && estadoAnexo.Obrigatorio)
                    throw new RegraNegocioException($"Preencha o campo \"{campo.Nome}\".");
                var pedidos = valor.ValueKind == JsonValueKind.Array
                    ? valor.EnumerateArray().Select(e => e.ValueKind == JsonValueKind.Number && e.TryGetInt64(out var x) ? x : -1L).ToHashSet() : [];
                if (!atuais.ToHashSet().SetEquals(pedidos))
                    throw new RegraNegocioException($"Os arquivos do campo \"{campo.Nome}\" são enviados e removidos pelo próprio campo, não por esta gravação.");
                continue;
            }
            if (campo.Tipo == TipoCampo.Assinatura)
            {
                // A imagem entra e sai pelo próprio campo (assinar/remover); aqui só vale o que já existe.
                if (!PermissoesCampo.PodeVer(campo, quem) || ocultosPorSecao.Contains(campoId))
                    throw new AcessoNegadoException($"Você não tem acesso ao campo \"{campo.Nome}\".");
                if ((vc is not { Ativo: true } || vc.OpcoesValorIds.Count == 0) && estados.TryGetValue(campo.Chave, out var estadoAssinatura) && estadoAssinatura.Obrigatorio)
                    throw new RegraNegocioException($"Preencha o campo \"{campo.Nome}\".");
                continue;
            }
            estados.TryGetValue(campo.Chave, out var estado);
            estadosAntes.TryGetValue(campo.Chave, out var estadoAntes);
            if (!PermissoesCampo.PodeVer(campo, quem) || ocultosPorSecao.Contains(campoId))
                throw new AcessoNegadoException($"Você não tem acesso ao campo \"{campo.Nome}\".");
            if (!PermissoesCampo.PodeEditar(campo, quem) && !MesmoValor(vc, campo, valor))
                throw new AcessoNegadoException($"Você não pode editar o campo \"{campo.Nome}\".");
            if (estadoAntes is { Bloqueado: true } && !MesmoValor(vc, campo, valor))
                throw new RegraNegocioException($"O campo \"{campo.Nome}\" está bloqueado para edição neste registro.");
            var obrigatorio = (estado?.Obrigatorio ?? false) || exigidosForm.ContainsKey(campoId);
            if (campo.Tipo == TipoCampo.Consentimento)
            {
                // Marcar registra o aceite da versão atual do termo; desmarcar um aceite exige a revogação (fica no histórico).
                var aceitar = valor.ValueKind == JsonValueKind.True || (valor.ValueKind == JsonValueKind.String && bool.TryParse(valor.GetString(), out var s) && s);
                var recusar = ConversorValorCampo.EhVazio(valor) || valor.ValueKind == JsonValueKind.False
                    || (valor.ValueKind == JsonValueKind.String && bool.TryParse(valor.GetString(), out var n) && !n);
                if (!aceitar && !recusar) throw new RegraNegocioException($"O campo \"{campo.Nome}\" precisa ser marcado ou desmarcado.");
                var jaAceito = vc is { Ativo: true, ValorBooleano: true };
                if (!aceitar && jaAceito)
                    throw new RegraNegocioException($"O consentimento \"{campo.Nome}\" já foi dado. Para desfazer, use a revogação, que fica registrada.");
                if (!aceitar) { if (obrigatorio) throw new RegraNegocioException($"Preencha o campo \"{campo.Nome}\"."); continue; }
                if (jaAceito && vc!.ValorInteiro == campo.ConsentimentoVersao) continue;
                if (vc is null)
                {
                    vc = new ValorCampo { EmpresaId = db.EmpresaIdAtual, CampoId = campoId, CampoChave = campo.Chave, RegistroId = registroId, EntidadeAlvo = entidade };
                    db.ValoresCampo.Add(vc);
                }
                ConsentimentoCampoServico.Aceitar(db, campo, vc, origemConsentimento);
                continue;
            }
            if (ConversorValorCampo.EhVazio(valor))
            {
                if (obrigatorio) throw new RegraNegocioException($"Preencha o campo \"{campo.Nome}\".");
                if (vc is not null) { ConversorValorCampo.Limpar(vc); vc.Ativo = false; vc.AtualizadoEm = DateTime.UtcNow; }
                continue;
            }

            if (vc is null)
            {
                vc = new ValorCampo { EmpresaId = db.EmpresaIdAtual, CampoId = campoId, CampoChave = campo.Chave, RegistroId = registroId, EntidadeAlvo = entidade };
                db.ValoresCampo.Add(vc);
            }
            var idsAntes = IdsEscolhidos(vc, campo);
            ConversorValorCampo.Aplicar(vc, campo, valor, campo.Opcoes);
            await UnicidadeCampo.ExigirAsync(db, campo, vc, registroId, ct);
            if (campo.Tipo == TipoCampo.Referencia)
            {
                if (campo.EntidadeReferencia is not { } alvo)
                    throw new RegraNegocioException($"O campo \"{campo.Nome}\" não tem o cadastro de referência configurado.");
                if (!await ReferenciasCampo.ExisteAsync(db, alvo, vc.ReferenciaValorId!.Value, ct))
                    throw new RegraNegocioException($"O registro escolhido no campo \"{campo.Nome}\" não existe.");
            }
            // Limitar itens: o que foi escolhido agora precisa passar no filtro (o que já estava gravado não é conferido de novo).
            if (FiltroItensCampo.TemFiltro(campo))
            {
                var novos = IdsEscolhidos(vc, campo).Except(idsAntes).ToList();
                if (novos.Count > 0)
                {
                    variaveisRegistro ??= await FiltroItensCampo.VariaveisDoRegistroAsync(db, entidade, registroId,
                        new Infrastructure.Formulas.ValoresEmEdicao(Personalizados: valores.ToDictionary(kv => kv.Key, kv => (object?)kv.Value)), ct);
                    if ((await FiltroItensCampo.NaoAtendemAsync(db, campo, novos, variaveisRegistro, ct)).Count > 0)
                        throw FiltroItensCampo.ErroForaDoFiltro(campo);
                }
            }
            vc.Ativo = true;
            vc.AtualizadoEm = DateTime.UtcNow;
        }

        // Obrigatório que a tela não enviou e o registro ainda não tem (ex.: campo criado depois do registro).
        var faltandoIds = estados.Values
            .Where(e => e.Obrigatorio && !valores.ContainsKey(e.CampoId) && !(existentes.TryGetValue(e.CampoId, out var atual) && atual.Ativo))
            .Select(e => e.CampoId).ToList();
        faltandoIds.AddRange(exigidosForm.Keys.Where(k => !valores.ContainsKey(k) && !(existentes.TryGetValue(k, out var gravado) && gravado.Ativo)));
        if (faltandoIds.Count > 0)
        {
            var nome = await db.Campos.AsNoTracking().Where(c => faltandoIds.Contains(c.Id) && !c.Nativo && c.Formula == null)
                .OrderBy(c => c.Ordem).ThenBy(c => c.Id).Select(c => c.Nome).FirstOrDefaultAsync(ct);
            if (nome is not null) throw new RegraNegocioException($"Preencha o campo \"{nome}\".");
        }

        await db.SaveChangesAsync(ct);
    }

    /// <summary>Ids escolhidos num campo de lista, multilista ou referência (vazio nos outros tipos).</summary>
    private static List<long> IdsEscolhidos(ValorCampo? vc, Campo campo)
    {
        if (vc is not { Ativo: true }) return [];
        return campo.Tipo switch
        {
            TipoCampo.Lista => vc.OpcaoValorId is { } o ? [o] : [],
            TipoCampo.MultiLista => [.. vc.OpcoesValorIds],
            TipoCampo.Referencia => vc.ReferenciaValorId is { } r ? [r] : [],
            _ => [],
        };
    }

    public async Task<List<ItemEscolha>> BuscarOpcoesAsync(EntidadeAlvo entidade, long registroId, long campoId, string? busca,
        Infrastructure.Formulas.ValoresEmEdicao? edicao, CancellationToken ct = default)
    {
        if (registroId > 0) await ExigirRegistroAsync(db, entidade, registroId, ct);
        var campo = await db.Campos.AsNoTracking().FirstOrDefaultAsync(c => c.Id == campoId && c.EntidadeAlvo == entidade && !c.Nativo, ct)
            ?? throw new KeyNotFoundException($"Campo {campoId} não encontrado.");
        if (!FiltroItensCampo.TipoAceita(campo.Tipo)) throw new RegraNegocioException($"O campo \"{campo.Nome}\" não tem lista de itens.");
        var quem = db.QuemAcessaAtual;
        if (!PermissoesCampo.PodeVer(campo, quem) || (await VisibilidadeSecoes.CamposOcultosAsync(db, entidade, quem, ct)).Contains(campoId))
            throw new AcessoNegadoException($"Você não tem acesso ao campo \"{campo.Nome}\".");
        var variaveis = FiltroItensCampo.TemFiltro(campo) ? await FiltroItensCampo.VariaveisDoRegistroAsync(db, entidade, registroId, edicao, ct) : null;
        return await FiltroItensCampo.ListarAsync(db, campo, busca, variaveis, 30, ct);
    }

    /// <summary>O valor enviado é o que já está gravado? (campo bloqueado aceita reenvio sem mudança)</summary>
    private static bool MesmoValor(ValorCampo? vc, Campo campo, JsonElement valor)
    {
        var atual = vc is { Ativo: true } ? ConversorValorCampo.Ler(vc, campo) : null;
        if (atual is long[] { Length: 0 } or string[] { Length: 0 } or int[] { Length: 0 }) atual = null;
        if (ConversorValorCampo.EhVazio(valor)) return atual is null or "";
        if (atual is null) return false;
        if (atual is string[] or int[])
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var gravados = ((System.Collections.IEnumerable)atual).Cast<object>().Select(x => Convert.ToString(x, inv)!).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var enviados = (valor.ValueKind == JsonValueKind.Array ? valor.EnumerateArray().ToList() : [valor])
                .Select(e => (e.ValueKind == JsonValueKind.String ? e.GetString() : e.ToString())?.Trim() ?? "").Where(s => s.Length > 0);
            return gravados.SetEquals(enviados);
        }
        if (atual is long[] ids)
            return valor.ValueKind == JsonValueKind.Array
                && valor.EnumerateArray().Select(e => e.ValueKind == JsonValueKind.Number && e.TryGetInt64(out var x) ? x : long.TryParse(e.ToString(), out var y) ? y : -1)
                    .ToHashSet().SetEquals(ids);
        var novo = valor.ValueKind == JsonValueKind.String ? valor.GetString() : valor.ToString();
        return string.Equals(Convert.ToString(atual, System.Globalization.CultureInfo.InvariantCulture), novo?.Trim(), StringComparison.OrdinalIgnoreCase)
            || (decimal.TryParse(novo, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var n)
                && atual is decimal or int && Convert.ToDecimal(atual) == n);
    }

    /// <summary>O registro precisa existir na empresa atual (os filtros globais do EF já isolam o tenant).</summary>
    internal static async Task ExigirRegistroAsync(AppDbContext db, EntidadeAlvo entidade, long id, CancellationToken ct)
    {
        var existe = entidade switch
        {
            EntidadeAlvo.Cliente => await db.Clientes.AnyAsync(x => x.Id == id, ct),
            EntidadeAlvo.Negocio => await db.Negocios.AnyAsync(x => x.Id == id, ct),
            EntidadeAlvo.PessoaContato => await db.PessoasContato.AnyAsync(x => x.Id == id, ct),
            EntidadeAlvo.Produto => await db.Produtos.AnyAsync(x => x.Id == id, ct),
            EntidadeAlvo.Proposta => await db.Propostas.AnyAsync(x => x.Id == id, ct),
            EntidadeAlvo.Atividade => await db.Atividades.AnyAsync(x => x.Id == id, ct),
            EntidadeAlvo.Usuario => await db.Usuarios.AnyAsync(x => x.Id == id, ct),
            EntidadeAlvo.Equipe => await db.Equipes.AnyAsync(x => x.Id == id, ct),
            _ => throw new RegraNegocioException("Campos personalizados não estão disponíveis para esta entidade.")
        };
        if (!existe) throw new KeyNotFoundException($"{entidade} {id} não encontrado.");
    }
}
