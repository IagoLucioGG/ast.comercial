using AST.Comercial.Application.Campos;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.AspNetCore.OData.Deltas;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Servicos;

public class CampoServico(AppDbContext db) : ICampoServico
{
    public IQueryable<Campo> ObterTodos()
        => db.Campos.AsNoTracking();

    public async Task<Campo?> ObterPorIdAsync(long id, CancellationToken ct = default)
        => await db.Campos.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct);

    public async Task<Campo> CriarAsync(Delta<Campo> delta, CancellationToken ct = default)
    {
        var entidade = new Campo { EmpresaId = db.EmpresaIdAtual };
        delta.Patch(entidade);
        entidade.Nome = (entidade.Nome ?? "").Trim();
        if (entidade.Nome.Length == 0) throw new RegraNegocioException("Informe o nome do campo.");
        await NormalizarTiposRarosAsync(entidade, null, null, 0, ct);
        NormalizarFormulas(entidade);
        NormalizarTipo(entidade);
        NormalizarOpcoesDeEntrada(entidade);
        await NormalizarPermissoesAsync(entidade, ct);
        await NormalizarAnexoListaEFiltroAsync(entidade, ct);
        await Produtos.CamposDeProduto.NormalizarAsync(db, entidade, ct);

        // Chave legível (Negocio_Comissao): é o nome do campo nas fórmulas ($campos.Comissao) e não muda ao renomear.
        var chaves = (await db.Campos.IgnoreQueryFilters().Where(c => c.EmpresaId == db.EmpresaIdAtual).Select(c => c.Chave).ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        entidade.GerarChaveLegivel(chaves);

        db.Campos.Add(entidade);
        await db.SaveChangesAsync(ct);
        if (entidade.ListaOpcoesId is not null) await OpcoesCampoSincronia.SincronizarCampoAsync(db, entidade, ct);
        if (!string.IsNullOrWhiteSpace(entidade.Formula)) await RecalcularTodosAsync(entidade.EntidadeAlvo, ct);
        return entidade;
    }

    public async Task<Campo?> AtualizarAsync(long id, Delta<Campo> delta, CancellationToken ct = default)
    {
        var entidade = await db.Campos.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (entidade is null) return null;
        var (chave, entidadeAlvo, nativo, formulaAntes, tipoAntes) = (entidade.Chave, entidade.EntidadeAlvo, entidade.Nativo, entidade.Formula, entidade.Tipo);
        var referenciaAntes = entidade.EntidadeReferencia;
        var valorUnicoAntes = entidade.ValorUnico;
        var (textoTermoAntes, versaoTermoAntes) = (entidade.ConsentimentoTexto, entidade.ConsentimentoVersao);
        var (listaAntes, multiplosAntes) = (entidade.ListaOpcoesId, entidade.PermiteMultiplosValores);
        delta.Patch(entidade);
        // A chave identifica o campo nas fórmulas e nos valores gravados: não muda por PATCH.
        (entidade.Chave, entidade.EntidadeAlvo, entidade.Nativo) = (chave, entidadeAlvo, nativo);
        entidade.Nome = (entidade.Nome ?? "").Trim();
        if (entidade.Nome.Length == 0) throw new RegraNegocioException("Informe o nome do campo.");
        if (entidade.Tipo != tipoAntes)
        {
            if (nativo) throw new RegraNegocioException("O tipo de um campo do sistema não pode ser alterado.");
            // Os valores ficam na coluna do tipo antigo: trocar o tipo apagaria o que já foi preenchido.
            if (await db.ValoresCampo.AnyAsync(v => v.CampoId == id && v.Ativo, ct) && string.IsNullOrWhiteSpace(entidade.Formula))
                throw new RegraNegocioException("Este campo já tem valores preenchidos e não pode mudar de tipo. Crie um campo novo com o tipo desejado.");
        }
        await NormalizarTiposRarosAsync(entidade, tipoAntes, textoTermoAntes, versaoTermoAntes, ct);
        NormalizarFormulas(entidade);
        NormalizarTipo(entidade);
        NormalizarOpcoesDeEntrada(entidade);
        await NormalizarPermissoesAsync(entidade, ct);
        await NormalizarAnexoListaEFiltroAsync(entidade, ct);
        await Produtos.CamposDeProduto.NormalizarAsync(db, entidade, ct);
        // Ligar "Valor único" (ou mudar o tipo com ele ligado) num campo que já tem valores repetidos: recusa e diz quantos.
        if (entidade.ValorUnico && (!valorUnicoAntes || entidade.Tipo != tipoAntes))
        {
            var (valores, registros) = await UnicidadeCampo.ContarRepetidosAsync(db, entidade, ct);
            if (valores > 0)
                throw new RegraNegocioException($"Não dá para ligar \"Valor único\": {valores} {(valores == 1 ? "valor se repete" : "valores se repetem")} em {registros} registros. Corrija os repetidos e tente de novo.");
        }
        if (entidade.EntidadeReferencia != referenciaAntes && entidade.Tipo == tipoAntes
            && await db.ValoresCampo.AnyAsync(v => v.CampoId == id && v.Ativo, ct))
            throw new RegraNegocioException("Este campo já tem valores preenchidos e não pode apontar para outro cadastro. Crie um campo novo.");
        // Ligar ou desligar "vários valores" num campo com valores: converte o que já está gravado.
        if (entidade.Tipo == tipoAntes && entidade.PermiteMultiplosValores != multiplosAntes && entidade.Tipo != TipoCampo.MultiLista
            && ConversorValorCampo.TipoAceitaMultiplos(entidade.Tipo) && entidade.Tipo != TipoCampo.Anexo)
            await ConverterMultiplicidadeAsync(entidade, ct);
        await db.SaveChangesAsync(ct);
        if (entidade.ListaOpcoesId != listaAntes)
        {
            if (entidade.ListaOpcoesId is null) await OpcoesCampoSincronia.DesligarListaAsync(db, entidade, ct);
            else await OpcoesCampoSincronia.SincronizarCampoAsync(db, entidade, ct);
        }
        if (entidade.Formula != formulaAntes || (entidade.Formula is not null && entidade.Tipo != tipoAntes))
            await RecalcularTodosAsync(entidade.EntidadeAlvo, ct);
        return entidade;
    }

    /// <summary>
    /// Tipos novos e rótulos: títulos em outros idiomas (opcionais, até 500 caracteres), Data relativa (a configuração vira a fórmula do campo),
    /// Consentimento (texto do termo obrigatório; a versão sobe sozinha quando o texto muda) e limpeza do que não se aplica ao tipo.
    /// </summary>
    private async Task NormalizarTiposRarosAsync(Campo c, TipoCampo? tipoAntes, string? textoTermoAntes, int versaoTermoAntes, CancellationToken ct)
    {
        string? Rotulo(string? r, string idioma)
        {
            var t = string.IsNullOrWhiteSpace(r) ? null : r.Trim();
            if (t is { Length: > 500 }) throw new RegraNegocioException($"O título em {idioma} pode ter até 500 caracteres.");
            return t;
        }
        c.RotuloEnUs = Rotulo(c.RotuloEnUs, "inglês");
        c.RotuloEs = Rotulo(c.RotuloEs, "espanhol");

        if (tipoAntes == TipoCampo.DataRelativa && c.Tipo != TipoCampo.DataRelativa)
            throw new RegraNegocioException("Um campo de data relativa não pode mudar de tipo. Crie um campo novo.");
        if (c.Tipo == TipoCampo.DataRelativa) await NormalizarDataRelativaAsync(c, ct);
        else (c.DataRelativaBase, c.DataRelativaQuantidade, c.DataRelativaUnidade) = (null, null, null);

        if (c.Tipo == TipoCampo.Consentimento)
        {
            var texto = (c.ConsentimentoTexto ?? "").Trim();
            if (texto.Length == 0) throw new RegraNegocioException("Informe o texto do termo de consentimento.");
            if (texto.Length > 4000) throw new RegraNegocioException("O texto do termo pode ter até 4.000 caracteres.");
            c.ConsentimentoTexto = texto;
            // A versão é do servidor: nova no primeiro termo e a cada mudança de texto.
            c.ConsentimentoVersao = textoTermoAntes is null || versaoTermoAntes < 1 ? 1
                : texto == textoTermoAntes ? versaoTermoAntes : versaoTermoAntes + 1;
        }
        else (c.ConsentimentoTexto, c.ConsentimentoVersao) = (null, 0);
    }

    /// <summary>Data relativa: confere base, quantidade e unidade e gera a fórmula (somente leitura, calculada ao salvar o registro).</summary>
    private async Task NormalizarDataRelativaAsync(Campo c, CancellationToken ct)
    {
        if (c.Nativo) throw new RegraNegocioException("Campos do sistema não podem ser data relativa.");
        if (!Infrastructure.Formulas.RecalculadorFormulas.Entidades.Contains(c.EntidadeAlvo))
            throw new RegraNegocioException("Data relativa não está disponível para este cadastro.");
        var baseData = (c.DataRelativaBase ?? "").Trim();
        var unidade = (c.DataRelativaUnidade ?? "dias").Trim().ToLowerInvariant();
        if (!DataRelativaCampo.Unidades.Contains(unidade)) throw new RegraNegocioException("Escolha a unidade da data relativa: dias, semanas ou meses.");
        if (c.DataRelativaQuantidade is not { } quantidade || quantidade is < -36500 or > 36500)
            throw new RegraNegocioException("Informe a quantidade da data relativa (de -36.500 a 36.500).");
        var baseEhData = false;
        if (baseData.Equals(DataRelativaCampo.BaseCriacao, StringComparison.OrdinalIgnoreCase)) baseData = DataRelativaCampo.BaseCriacao;
        else
        {
            if (!DataRelativaCampo.ApelidoValido(baseData)) throw new RegraNegocioException("Escolha a data de partida: a criação do registro ou outro campo de data.");
            var candidatos = await db.Campos.AsNoTracking()
                .Where(x => x.EntidadeAlvo == c.EntidadeAlvo && !x.Nativo && x.Ativo && x.Id != c.Id
                            && (x.Tipo == TipoCampo.Data || x.Tipo == TipoCampo.DataHora || x.Tipo == TipoCampo.DataRelativa))
                .ToListAsync(ct);
            var origem = candidatos.FirstOrDefault(x => x.ObterApelido() == baseData)
                ?? throw new RegraNegocioException("A data de partida precisa ser um campo de data ou de data e hora deste cadastro.");
            baseEhData = origem.Tipo is TipoCampo.Data or TipoCampo.DataRelativa;
        }
        (c.DataRelativaBase, c.DataRelativaQuantidade, c.DataRelativaUnidade) = (baseData, quantidade, unidade);
        c.Formula = DataRelativaCampo.GerarFormula(baseData, baseEhData, quantidade, unidade);
    }

    /// <summary>
    /// Fórmula vazia vira null (o PATCH com "" remove a fórmula); confere a sintaxe de todas as fórmulas
    /// e as regras do cálculo: campo calculado não pode ser nativo nem lista, e é sempre somente leitura.
    /// </summary>
    private static void NormalizarFormulas(Campo c)
    {
        static string? Limpa(string? f) => string.IsNullOrWhiteSpace(f) ? null : f.Trim();
        c.Formula = Limpa(c.Formula);
        c.FormulaVisibilidade = Limpa(c.FormulaVisibilidade);
        c.FormulaObrigatoriedade = Limpa(c.FormulaObrigatoriedade);
        c.FormulaSomenteLeitura = Limpa(c.FormulaSomenteLeitura);

        foreach (var (rotulo, formula) in new[]
                 {
                     ("cálculo", c.Formula), ("visibilidade", c.FormulaVisibilidade),
                     ("obrigatoriedade", c.FormulaObrigatoriedade), ("bloqueio", c.FormulaSomenteLeitura),
                 })
        {
            if (formula is { Length: > 4000 }) throw new RegraNegocioException($"A fórmula de {rotulo} pode ter até 4.000 caracteres.");
            if (Infrastructure.Formulas.AvaliadorFormula.ValidarSintaxe(formula) is { } erro)
                throw new RegraNegocioException($"Fórmula de {rotulo}: {erro}");
        }

        if (c.Formula is null) return;
        if (c.Nativo) throw new RegraNegocioException("Campos nativos não aceitam fórmula de cálculo.");
        if (!Infrastructure.Formulas.RecalculadorFormulas.TipoAceitaFormula(c.Tipo))
            throw new RegraNegocioException("Este tipo de campo não aceita fórmula de cálculo (listas e imagens são escolhidas pelo usuário).");
        c.SomenteLeitura = true;
        c.Obrigatorio = false; // o valor vem da fórmula; exigir preenchimento travaria o cadastro
    }

    /// <summary>
    /// Permissão por campo: listas sem repetidos e com ids existentes na empresa. Campo do sistema não tem
    /// "visível para" (o valor sai junto com o cadastro; esconder seria só na tela).
    /// </summary>
    private async Task NormalizarPermissoesAsync(Campo c, CancellationToken ct)
    {
        if (c.Nativo && c.VisivelParaUsuarios.Count + c.VisivelParaEquipes.Count + c.VisivelParaPerfis.Count > 0)
            throw new RegraNegocioException("Campos do sistema não têm \"visível para\". Use \"editável por\" ou oculte o campo no formulário.");
        var usuarios = new[] { c.VisivelParaUsuarios, c.EditavelPorUsuarios, c.ObrigatorioParaUsuarios };
        var equipes = new[] { c.VisivelParaEquipes, c.EditavelPorEquipes, c.ObrigatorioParaEquipes };
        var perfis = new[] { c.VisivelParaPerfis, c.EditavelPorPerfis, c.ObrigatorioParaPerfis };
        foreach (var l in usuarios.Concat(equipes).Concat(perfis))
        {
            var unicos = l.Distinct().ToList();
            l.Clear(); l.AddRange(unicos);
            if (l.Count > 500) throw new RegraNegocioException("Cada lista de permissão do campo aceita no máximo 500 itens.");
        }
        var idsUsuarios = usuarios.SelectMany(l => l).Distinct().ToList();
        var idsEquipes = equipes.SelectMany(l => l).Distinct().ToList();
        var idsPerfis = perfis.SelectMany(l => l).Distinct().ToList();
        if (idsUsuarios.Count > 0 && await db.Usuarios.CountAsync(u => idsUsuarios.Contains(u.Id), ct) != idsUsuarios.Count)
            throw new RegraNegocioException("Algum usuário informado nas permissões do campo não existe ou está inativo.");
        if (idsEquipes.Count > 0 && await db.Equipes.CountAsync(e => idsEquipes.Contains(e.Id), ct) != idsEquipes.Count)
            throw new RegraNegocioException("Alguma equipe informada nas permissões do campo não existe.");
        if (idsPerfis.Count > 0 && await db.PerfisAcesso.CountAsync(p => idsPerfis.Contains(p.Id), ct) != idsPerfis.Count)
            throw new RegraNegocioException("Algum perfil informado nas permissões do campo não existe.");
    }

    /// <summary>
    /// Máscara só em campo Texto; interruptor só em Booleano; "Valor único" só em tipos comparáveis,
    /// fora de campo do sistema (o valor fica na própria tabela) e de campo calculado.
    /// </summary>
    private static void NormalizarOpcoesDeEntrada(Campo c)
    {
        c.Mascara = string.IsNullOrWhiteSpace(c.Mascara) || c.Tipo != TipoCampo.Texto ? null : c.Mascara.Trim();
        if (c.Tipo != TipoCampo.Booleano) c.ExibirComoInterruptor = false;
        if (!c.ValorUnico) return;
        if (c.Nativo) throw new RegraNegocioException("Campos do sistema não aceitam \"Valor único\".");
        if (!UnicidadeCampo.TipoAceita(c.Tipo))
            throw new RegraNegocioException("\"Valor único\" vale para texto, número, e-mail, CPF, CNPJ, CEP e telefone.");
        if (c.Formula is not null) throw new RegraNegocioException("Campo calculado não pode ter \"Valor único\".");
        if (c.PermiteMultiplosValores) throw new RegraNegocioException("\"Valor único\" não vale para campo com vários valores.");
    }

    /// <summary>Referência exige o cadastro apontado; nos outros tipos ele fica vazio. Lista múltipla é o tipo MultiLista.</summary>
    private static void NormalizarTipo(Campo c)
    {
        if (!Enum.IsDefined(c.Tipo)) throw new RegraNegocioException("Tipo de campo inválido.");
        if (c.Tipo == TipoCampo.Referencia)
        {
            if (c.EntidadeReferencia is not { } alvo || !Campo.EntidadesReferenciaveis.Contains(alvo))
                throw new RegraNegocioException("Escolha o cadastro do campo de referência: cliente, contato, negócio, produto ou usuário.");
        }
        else c.EntidadeReferencia = null;
        // Vários valores: MultiLista sempre; texto, e-mail, telefone, número e anexo se o campo pedir. Campo do sistema
        // e campo calculado não têm lista de valores.
        c.PermiteMultiplosValores = c.Tipo == TipoCampo.MultiLista
            || (c.PermiteMultiplosValores && ConversorValorCampo.TipoAceitaMultiplos(c.Tipo) && !c.Nativo && c.Formula is null);
    }

    /// <summary>
    /// Anexo (tamanho e extensões), lista de opções compartilhada e filtro de itens: confere e limpa o que não se aplica ao tipo.
    /// </summary>
    private async Task NormalizarAnexoListaEFiltroAsync(Campo c, CancellationToken ct)
    {
        if (c.Tipo == TipoCampo.Anexo)
        {
            if (c.ArquivoTamanhoMaximoMb is { } mb && (mb < 1 || mb > ValidadorArquivo.TamanhoLimiteMb))
                throw new RegraNegocioException($"O tamanho máximo do arquivo vai de 1 a {ValidadorArquivo.TamanhoLimiteMb} MB.");
            c.ArquivoTiposPermitidos = ValidadorArquivo.NormalizarExtensoes(c.ArquivoTiposPermitidos);
        }
        else
        {
            c.ArquivoTamanhoMaximoMb = null;
            c.ArquivoTiposPermitidos = [];
        }

        if (c.Tipo is TipoCampo.Lista or TipoCampo.MultiLista && c.ListaOpcoesId is { } listaId)
        {
            if (!await db.ListasOpcoes.AnyAsync(l => l.Id == listaId, ct))
                throw new RegraNegocioException("A lista de opções escolhida não existe.");
        }
        else c.ListaOpcoesId = null;

        c.FormulaFiltroItens = string.IsNullOrWhiteSpace(c.FormulaFiltroItens) ? null : c.FormulaFiltroItens.Trim();
        if (!FiltroItensCampo.TipoAceita(c.Tipo)) { c.FiltroItens = null; c.FormulaFiltroItens = null; return; }
        if (c.FormulaFiltroItens is { Length: > 4000 }) throw new RegraNegocioException("A fórmula do filtro de itens pode ter até 4.000 caracteres.");
        if (Infrastructure.Formulas.AvaliadorFormula.ValidarSintaxe(c.FormulaFiltroItens) is { } erro)
            throw new RegraNegocioException($"Fórmula do filtro de itens: {erro}");
        c.FiltroItens = await FiltroItensCampo.NormalizarAsync(db, c, ct);
    }

    /// <summary>Passa os valores já gravados de campo único para lista de valores (ou o contrário, ficando com o primeiro).</summary>
    private async Task ConverterMultiplicidadeAsync(Campo c, CancellationToken ct)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        foreach (var v in await db.ValoresCampo.Where(v => v.CampoId == c.Id && v.Ativo).ToListAsync(ct))
        {
            if (c.PermiteMultiplosValores)
            {
                var atual = c.Tipo == TipoCampo.Numero ? v.ValorInteiro?.ToString(inv) : v.ValorTexto;
                if (atual is null) continue;
                v.ValorTextoGrande = c.Tipo == TipoCampo.Numero ? System.Text.Json.JsonSerializer.Serialize(new[] { int.Parse(atual, inv) }) : System.Text.Json.JsonSerializer.Serialize(new[] { atual });
                v.ValorTexto = atual;
            }
            else
            {
                var primeiro = ConversorValorCampo.LerMultiplos(v).FirstOrDefault();
                v.ValorTextoGrande = null;
                if (c.Tipo == TipoCampo.Numero) { v.ValorInteiro = primeiro is null ? null : int.Parse(primeiro, inv); v.ValorTexto = null; }
                else v.ValorTexto = primeiro;
            }
        }
    }

    /// <summary>Recalcula os campos com fórmula de todos os registros da entidade (ao criar ou mudar uma fórmula).</summary>
    private async Task RecalcularTodosAsync(EntidadeAlvo alvo, CancellationToken ct)
    {
        if (!Infrastructure.Formulas.RecalculadorFormulas.Entidades.Contains(alvo)) return;
        var empresa = db.EmpresaIdAtual;
        IQueryable<EntidadeBase> registros = alvo switch
        {
            EntidadeAlvo.Cliente => db.Clientes.IgnoreQueryFilters(),
            EntidadeAlvo.Negocio => db.Negocios.IgnoreQueryFilters(),
            EntidadeAlvo.PessoaContato => db.PessoasContato.IgnoreQueryFilters(),
            EntidadeAlvo.Produto => db.Produtos.IgnoreQueryFilters(),
            EntidadeAlvo.Proposta => db.Propostas.IgnoreQueryFilters(),
            EntidadeAlvo.Usuario => db.Usuarios.IgnoreQueryFilters(),
            EntidadeAlvo.Equipe => db.Equipes.IgnoreQueryFilters(),
            _ => db.Atividades.IgnoreQueryFilters(),
        };
        var ids = await registros.Where(r => r.EmpresaId == empresa && r.Ativo).Select(r => r.Id).ToListAsync(ct);
        await new Infrastructure.Formulas.RecalculadorFormulas(db).RecalcularAsync(alvo, empresa, ids, ct);
    }

    public async Task<bool> RemoverAsync(long id, CancellationToken ct = default)
    {
        var entidade = await db.Campos.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (entidade is null) return false;
        if (entidade.Nativo) throw new RegraNegocioException("Campos do sistema não podem ser excluídos. Para escondê-lo, desligue \"Visível\".");
        entidade.Ativo = false;
        await db.SaveChangesAsync(ct);
        return true;
    }

    public IQueryable<OpcaoCampo> ObterOpcoes()
        => db.OpcoesCampo.AsNoTracking();

    public async Task<OpcaoCampo> CriarOpcaoAsync(Delta<OpcaoCampo> delta, CancellationToken ct = default)
    {
        var entidade = new OpcaoCampo { EmpresaId = db.EmpresaIdAtual };
        delta.Patch(entidade);
        entidade.Rotulo = (entidade.Rotulo ?? "").Trim();
        if (entidade.Rotulo.Length == 0) throw new RegraNegocioException("Informe o nome da opção.");
        if (string.IsNullOrWhiteSpace(entidade.Valor)) entidade.Valor = entidade.Rotulo;
        var dono = await db.Campos.AsNoTracking().FirstOrDefaultAsync(c => c.Id == entidade.CampoId && (c.Tipo == TipoCampo.Lista || c.Tipo == TipoCampo.MultiLista), ct)
            ?? throw new RegraNegocioException("Opções só existem em campos do tipo lista.");
        ExigirOpcoesProprias(dono);
        entidade.Inativa = false;
        entidade.ItemListaOpcoesId = null;
        db.OpcoesCampo.Add(entidade);
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    public async Task<OpcaoCampo?> AtualizarOpcaoAsync(long id, Delta<OpcaoCampo> delta, CancellationToken ct = default)
    {
        var entidade = await db.OpcoesCampo.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entidade is null) return null;
        var (rotuloAntes, campoId, itemLista) = (entidade.Rotulo, entidade.CampoId, entidade.ItemListaOpcoesId);
        ExigirOpcoesProprias(await db.Campos.AsNoTracking().FirstAsync(c => c.Id == campoId, ct));
        delta.Patch(entidade);
        (entidade.CampoId, entidade.ItemListaOpcoesId) = (campoId, itemLista);
        entidade.Rotulo = (entidade.Rotulo ?? "").Trim();
        if (entidade.Rotulo.Length == 0) throw new RegraNegocioException("Informe o nome da opção.");
        await db.SaveChangesAsync(ct);
        // Os valores guardam o nome da opção (usado em fórmulas e exportações): acompanha a renomeação.
        if (entidade.Rotulo != rotuloAntes)
            await OpcoesCampoSincronia.RenomearNosValoresAsync(db, campoId, id, entidade.Rotulo, ct);
        return entidade;
    }

    public async Task<bool> RemoverOpcaoAsync(long id, CancellationToken ct = default)
    {
        var entidade = await db.OpcoesCampo.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entidade is null) return false;
        ExigirOpcoesProprias(await db.Campos.AsNoTracking().FirstAsync(c => c.Id == entidade.CampoId, ct));
        // Opção em uso é só inativada: os valores antigos continuam mostrando o nome dela.
        if (await OpcoesCampoSincronia.EmUsoAsync(db, entidade.CampoId, id, ct)) entidade.Inativa = true;
        else entidade.Ativo = false;
        await db.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>Campo ligado a uma lista de opções não tem opções próprias: elas vêm da lista.</summary>
    private static void ExigirOpcoesProprias(Campo c)
    {
        if (c.ListaOpcoesId is not null)
            throw new RegraNegocioException("As opções deste campo vêm de uma lista de opções. Altere a lista em Configurações > Campos > Listas de opções.");
    }

    public async Task<List<RegraCampoDto>> ListarRegrasAsync(long? campoId, EntidadeAlvo? entidade, CancellationToken ct = default)
    {
        var q = db.RegrasCampo.AsNoTracking().Where(r => r.Campo.Ativo);
        if (campoId is { } id) q = q.Where(r => r.CampoId == id);
        if (entidade is { } alvo) q = q.Where(r => r.Campo.EntidadeAlvo == alvo);
        return (await q.OrderBy(r => r.Id).ToListAsync(ct)).Select(ParaDto).ToList();
    }

    public async Task<RegraCampoDto> CriarRegraAsync(RegraCampoRequest corpo, CancellationToken ct = default)
    {
        var entidade = new RegraCampo { EmpresaId = db.EmpresaIdAtual };
        Aplicar(entidade, corpo);
        await ValidarRegraAsync(entidade, ct);
        db.RegrasCampo.Add(entidade);
        await db.SaveChangesAsync(ct);
        return ParaDto(entidade);
    }

    public async Task<RegraCampoDto?> AtualizarRegraAsync(long id, RegraCampoRequest corpo, CancellationToken ct = default)
    {
        var entidade = await db.RegrasCampo.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entidade is null) return null;
        Aplicar(entidade, corpo);
        await ValidarRegraAsync(entidade, ct);
        await db.SaveChangesAsync(ct);
        return ParaDto(entidade);
    }

    private static void Aplicar(RegraCampo r, RegraCampoRequest c)
        => (r.CampoId, r.CampoOrigemId, r.Operador, r.ValorComparacao, r.Acao, r.FormulaCondicao)
            = (c.CampoId, c.CampoOrigemId, c.Operador, c.ValorComparacao?.Clone(), c.Acao, c.FormulaCondicao?.Trim());

    private static RegraCampoDto ParaDto(RegraCampo r)
        => new(r.Id, r.CampoId, r.CampoOrigemId, r.Operador, r.ValorComparacao, r.Acao, r.FormulaCondicao);

    /// <summary>
    /// Confere a regra: os dois campos são desta empresa, ativos e da mesma entidade; o campo não depende de si mesmo;
    /// a comparação tem o valor (ou a fórmula) que o operador pede.
    /// </summary>
    private async Task ValidarRegraAsync(RegraCampo r, CancellationToken ct)
    {
        var campo = await db.Campos.FirstOrDefaultAsync(c => c.Id == r.CampoId && c.Ativo, ct);
        var origem = await db.Campos.FirstOrDefaultAsync(c => c.Id == r.CampoOrigemId && c.Ativo, ct);
        if (campo is null) throw new RegraNegocioException("Escolha o campo que a regra afeta.");
        var porFormula = r.Operador == OperadorRegra.FormulaCustomizada;
        if (porFormula && r.CampoOrigemId == 0) r.CampoOrigemId = campo.Id; // a fórmula não precisa de origem
        else
        {
            if (origem is null) throw new RegraNegocioException("Escolha o campo que dispara a regra.");
            if (origem.EntidadeAlvo != campo.EntidadeAlvo)
                throw new RegraNegocioException("O campo que dispara a regra precisa ser do mesmo cadastro do campo afetado.");
            if (origem.Id == campo.Id && !porFormula)
                throw new RegraNegocioException("Um campo não pode depender dele mesmo.");
        }
        if (!Enum.IsDefined(r.Operador)) throw new RegraNegocioException("Operador da regra inválido.");
        if (!Enum.IsDefined(r.Acao)) throw new RegraNegocioException("Ação da regra inválida.");
        if (r.Acao == AcaoRegra.DefinirValor)
            throw new RegraNegocioException("A ação \"definir valor\" ainda não está disponível. Use uma fórmula de cálculo no campo.");

        if (r.Operador == OperadorRegra.FormulaCustomizada)
        {
            if (string.IsNullOrWhiteSpace(r.FormulaCondicao)) throw new RegraNegocioException("Informe a fórmula da condição.");
            if (r.FormulaCondicao.Length > 4000) throw new RegraNegocioException("A fórmula da condição pode ter até 4.000 caracteres.");
            if (Infrastructure.Formulas.AvaliadorFormula.ValidarSintaxe(r.FormulaCondicao) is { } erro)
                throw new RegraNegocioException($"Fórmula da condição: {erro}");
            return;
        }
        r.FormulaCondicao = null;
        if (r.Operador is OperadorRegra.Vazio or OperadorRegra.NaoVazio) { r.ValorComparacao = null; return; }
        if (r.ValorComparacao is not { } v || v.ValueKind is System.Text.Json.JsonValueKind.Null or System.Text.Json.JsonValueKind.Undefined
            || (v.ValueKind == System.Text.Json.JsonValueKind.String && string.IsNullOrWhiteSpace(v.GetString())))
            throw new RegraNegocioException("Informe o valor da comparação.");
    }

    public async Task<bool> RemoverRegraAsync(long id, CancellationToken ct = default)
    {
        var entidade = await db.RegrasCampo.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entidade is null) return false;
        entidade.Ativo = false;
        await db.SaveChangesAsync(ct);
        return true;
    }

    public IQueryable<ConfiguracaoCampo> ObterConfiguracoes()
        => db.ConfiguracoesCampo.AsNoTracking();

    public async Task<ConfiguracaoCampo> CriarConfiguracaoAsync(Delta<ConfiguracaoCampo> delta, CancellationToken ct = default)
    {
        var entidade = new ConfiguracaoCampo { EmpresaId = db.EmpresaIdAtual };
        delta.Patch(entidade);
        db.ConfiguracoesCampo.Add(entidade);
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    public async Task<ConfiguracaoCampo?> AtualizarConfiguracaoAsync(long id, Delta<ConfiguracaoCampo> delta, CancellationToken ct = default)
    {
        var entidade = await db.ConfiguracoesCampo.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entidade is null) return null;
        delta.Patch(entidade);
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    public async Task<bool> RemoverConfiguracaoAsync(long id, CancellationToken ct = default)
    {
        var entidade = await db.ConfiguracoesCampo.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entidade is null) return false;
        entidade.Ativo = false;
        await db.SaveChangesAsync(ct);
        return true;
    }

    public IQueryable<ValorCampo> ObterValores()
        => db.ValoresCampo.AsNoTracking();

    public async Task<ValorCampo> CriarValorAsync(Delta<ValorCampo> delta, CancellationToken ct = default)
    {
        var entidade = new ValorCampo { EmpresaId = db.EmpresaIdAtual };
        delta.Patch(entidade);
        db.ValoresCampo.Add(entidade);
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    public async Task<ValorCampo?> AtualizarValorAsync(long id, Delta<ValorCampo> delta, CancellationToken ct = default)
    {
        var entidade = await db.ValoresCampo.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entidade is null) return null;
        delta.Patch(entidade);
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    public async Task<bool> RemoverValorAsync(long id, CancellationToken ct = default)
    {
        var entidade = await db.ValoresCampo.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entidade is null) return false;
        entidade.Ativo = false;
        await db.SaveChangesAsync(ct);
        return true;
    }
}
