using System.Text.RegularExpressions;
using AST.Comercial.Application.Campos;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Documentos;

/// <summary>
/// Junta os dados de uma proposta para o documento: a proposta (com código, subtotal, responsável, destinatário),
/// cliente, contato destinatário, negócio, responsável, empresa, itens (com o produto), blocos e parcelas,
/// e os campos personalizados de cada um. Usuário só expõe dados públicos (nunca senha nem token).
/// </summary>
public static partial class CarregadorDadosDocumento
{
    private static readonly HashSet<string> Ocultas =
        ["Ativo", "EmpresaId", "ChaveExterna", "AtualizadoEm", "OutrasPropriedades", "SenhaHash", "TokenIntegracao", "SenhaAlteradaEm", "MfaSegredoCifrado", "MfaUltimoPasso", "MfaTentativasFalhas", "MfaBloqueadoAte"];

    public static async Task<DadosDocumento?> CarregarAsync(AppDbContext db, long propostaId, CancellationToken ct)
    {
        var p = await db.Propostas.AsNoTracking().FirstOrDefaultAsync(x => x.Id == propostaId, ct);
        if (p is null) return null;

        var itens = await db.ItensProposta.AsNoTracking().Include(i => i.Produto)
            .Where(i => i.PropostaId == propostaId).OrderBy(i => i.Ordem).ThenBy(i => i.Id).ToListAsync(ct);
        var secoes = await db.SecoesProposta.AsNoTracking().Where(s => s.PropostaId == propostaId).OrderBy(s => s.Ordem).ThenBy(s => s.Id).ToListAsync(ct);
        var parcelas = await db.ParcelasProposta.AsNoTracking().Where(x => x.PropostaId == propostaId).OrderBy(x => x.Numero).ToListAsync(ct);
        var cliente = p.ClienteId is { } cid ? await db.Clientes.AsNoTracking().FirstOrDefaultAsync(c => c.Id == cid, ct) : null;
        var contato = p.PessoaContatoId is { } pid ? await db.PessoasContato.AsNoTracking().FirstOrDefaultAsync(c => c.Id == pid, ct) : null;
        var negocio = p.NegocioId is { } nid
            ? await db.Negocios.AsNoTracking().Include(n => n.Etapa).Include(n => n.Funil).FirstOrDefaultAsync(n => n.Id == nid, ct)
            : null;
        var responsavel = p.ResponsavelId is { } rid
            ? await db.Usuarios.AsNoTracking().Where(u => u.Id == rid)
                .Select(u => new { u.Nome, u.Email, u.FotoUrl, Cargo = u.Cargo != null ? u.Cargo.Nome : null, Departamento = u.Departamento != null ? u.Departamento.Nome : null })
                .FirstOrDefaultAsync(ct)
            : null;
        var empresa = await db.Empresas.AsNoTracking().FirstOrDefaultAsync(e => e.Id == p.EmpresaId, ct);
        // Moedas são catálogo global (EmpresaId = 0).
        var moeda = await db.Moedas.IgnoreQueryFilters().AsNoTracking()
            .Where(m => p.MoedaId != null ? m.Id == p.MoedaId : m.Padrao).Select(m => new { m.Codigo, m.Simbolo }).FirstOrDefaultAsync(ct);

        // Kits: as partes escolhidas de cada item entram no nome do item e no campo $item.Partes.
        var idsDosItens = itens.Select(i => i.Id).ToList();
        var partesDosItens = (await db.PartesItem.AsNoTracking().Where(x => x.ItemPropostaId != null && idsDosItens.Contains(x.ItemPropostaId.Value)).ToListAsync(ct))
            .GroupBy(x => x.ItemPropostaId!.Value).ToDictionary(g => g.Key, g => Produtos.KitsProduto.Resumo(g));
        var produtoIds = itens.Where(i => i.ProdutoId != null).Select(i => i.ProdutoId!.Value).Distinct().ToList();
        var registros = new Dictionary<EntidadeAlvo, List<long>>
        {
            [EntidadeAlvo.Proposta] = [p.Id],
            [EntidadeAlvo.ItemProposta] = itens.Select(i => i.Id).ToList(),
            [EntidadeAlvo.Produto] = produtoIds,
            [EntidadeAlvo.Cliente] = cliente is null ? [] : [cliente.Id],
            [EntidadeAlvo.PessoaContato] = contato is null ? [] : [contato.Id],
            [EntidadeAlvo.Negocio] = negocio is null ? [] : [negocio.Id],
            [EntidadeAlvo.Usuario] = p.ResponsavelId is { } respId && responsavel is not null ? [respId] : [],
        };
        var idioma = await IdiomaConta.ObterAsync(db, p.EmpresaId, ct);
        var (personalizados, campos) = await PersonalizadosAsync(db, registros, idioma, ct);
        void Extras(RegistroDocumento r, EntidadeAlvo alvo, long? registroId) => AdicionarPersonalizados(r, personalizados, campos, alvo, registroId, idioma);

        var dados = new DadosDocumento
        {
            SimboloMoeda = moeda?.Simbolo ?? (moeda?.Codigo is "BRL" or null ? "R$" : moeda.Codigo),
            Fuso = await Infrastructure.Fusos.FusoHorarioEmpresa.ObterAsync(db, p.EmpresaId, ct),
            Regional = Conta.FormatosRegionais.Formato(await db.Empresas.IgnoreQueryFilters().AsNoTracking().Where(e => e.Id == p.EmpresaId).Select(e => e.Idioma).FirstOrDefaultAsync(ct)),
        };
        var totais = itens.ToDictionary(i => i.Id, TotalItem);
        var subtotal = totais.Values.Sum();

        var rp = new RegistroDocumento()
            .Definir("Titulo", p.Titulo, TipoValor.Texto, "nome", "assunto")
            .Definir("Codigo", CodigoProposta.De(p), TipoValor.Texto, "codigodaproposta", "identificador")
            .Definir("Numero", p.Numero, TipoValor.Numero, "numerodaproposta")
            .Definir("Revisao", p.Revisao ?? 1, TipoValor.Numero, "versao")
            .Definir("Tipo", p.Tipo == TipoProposta.Documento ? "Documento" : "Proposta", TipoValor.Texto)
            .Definir("Descricao", p.Descricao, TipoValor.Texto)
            .Definir("Observacoes", p.Observacoes, TipoValor.Texto, "observacao", "obs")
            .Definir("Data", p.Data, TipoValor.Data, "datadaproposta", "emissao", "datadeemissao")
            .Definir("DataExpiracao", p.DataExpiracao, TipoValor.Data, "validade", "datadevalidade", "datavalidade", "validoate", "vencimento")
            .Definir("Valor", p.Valor, TipoValor.Moeda, "valortotal", "total", "totalgeral")
            .Definir("Subtotal", subtotal, TipoValor.Moeda, "subtotaldositens", "totaldositens", "totalprodutos")
            .Definir("Desconto", p.Desconto, TipoValor.Moeda, "descontogeral", "valordodesconto")
            .Definir("CustoFrete", p.CustoFrete, TipoValor.Moeda, "frete", "valordofrete")
            .Definir("ModalFrete", p.ModalFrete, TipoValor.Texto, "modalidadedofrete", "modalidadefrete", "tipodefrete")
            .Definir("FormaPagamento", p.FormaPagamento, TipoValor.Texto, "formadepagamento", "condicaodepagamento", "condicoesdepagamento", "pagamento")
            .Definir("NumeroParcelas", p.NumeroParcelas, TipoValor.Numero, "numerodeparcelas", "quantidadedeparcelas")
            .Definir("PrazoEntrega", p.PrazoEntrega, TipoValor.Texto, "prazodeentrega", "entrega")
            .Definir("QuantidadeItens", itens.Count, TipoValor.Numero, "quantidadedeitens", "totaldeitens")
            .Definir("Moeda", moeda?.Codigo, TipoValor.Texto)
            .Definir("StatusAprovacao", p.StatusAprovacao switch
            {
                StatusAprovacaoProposta.Pendente => "Pendente", StatusAprovacaoProposta.Aprovada => "Aprovada",
                StatusAprovacaoProposta.Rejeitada => "Rejeitada", StatusAprovacaoProposta.EmRevisao => "Em revisão", _ => null,
            }, TipoValor.Texto, "aprovacao")
            .Definir("StatusResposta", p.StatusResposta switch
            {
                StatusRespostaProposta.Aceita => "Aceita", StatusRespostaProposta.Recusada => "Recusada", _ => "Aguardando",
            }, TipoValor.Texto, "resposta", "situacao")
            .Definir("RespondidaPorNome", p.RespondidaPorNome, TipoValor.Texto, "aceitapor")
            .Definir("RespondidaEm", p.RespondidaEm, TipoValor.DataHora, "aceitaem")
            .Definir("CriadoEm", p.CriadoEm, TipoValor.Data, "datadecriacao")
            .Definir("Responsavel", responsavel?.Nome, TipoValor.Texto, "vendedor", "criador")
            .Definir("Destinatario", contato?.Nome, TipoValor.Texto, "aoscuidadosde", "contato")
            .Definir("Cliente", cliente?.Nome, TipoValor.Texto, "nomedocliente");
        Extras(rp, EntidadeAlvo.Proposta, p.Id);
        dados.Raizes["proposta"] = rp;

        // Sem cliente, contato ou negócio os campos existem vazios (o modelo não acusa "campo não encontrado").
        var rc = DeEntidade(cliente, typeof(Cliente))
            .Definir("Documento", cliente?.Documento, TipoValor.Texto, "cnpj", "cpf", "cnpjcpf", "cpfcnpj");
        Extras(rc, EntidadeAlvo.Cliente, cliente?.Id);
        dados.Raizes["cliente"] = rc;

        var rcont = DeEntidade(contato, typeof(PessoaContato)).Definir("Documento", contato?.Documento, TipoValor.Texto, "cpf");
        Extras(rcont, EntidadeAlvo.PessoaContato, contato?.Id);
        dados.Raizes["contato"] = rcont;

        var rn = DeEntidade(negocio, typeof(Negocio))
            .Definir("Titulo", negocio?.Titulo, TipoValor.Texto, "nome")
            .Definir("Etapa", negocio?.Etapa?.Nome, TipoValor.Texto)
            .Definir("Funil", negocio?.Funil?.Nome, TipoValor.Texto)
            .Definir("PrevisaoFechamento", negocio?.PrevisaoFechamento, TipoValor.Data, "previsao", "previsaodefechamento");
        Extras(rn, EntidadeAlvo.Negocio, negocio?.Id);
        dados.Raizes["negocio"] = rn;

        dados.Raizes["usuario"] = new RegistroDocumento()
            .Definir("Nome", responsavel?.Nome, TipoValor.Texto)
            .Definir("Email", responsavel?.Email, TipoValor.Texto, "e-mail")
            .Definir("FotoUrl", responsavel?.FotoUrl, TipoValor.Texto, "foto")
            .Definir("Cargo", responsavel?.Cargo, TipoValor.Texto)
            .Definir("Departamento", responsavel?.Departamento, TipoValor.Texto);
        Extras((RegistroDocumento)dados.Raizes["usuario"], EntidadeAlvo.Usuario, p.ResponsavelId);

        dados.Raizes["empresa"] = new RegistroDocumento()
            .Definir("Nome", empresa?.Nome, TipoValor.Texto, "nomefantasia")
            .Definir("RazaoSocial", empresa?.RazaoSocial, TipoValor.Texto)
            .Definir("Cnpj", empresa?.Cnpj, TipoValor.Texto, "documento")
            .Definir("Telefone", empresa?.Telefone, TipoValor.Texto)
            .Definir("Email", empresa?.Email, TipoValor.Texto)
            .Definir("Endereco", empresa?.Endereco, TipoValor.Texto)
            .Definir("Cidade", empresa?.Cidade, TipoValor.Texto)
            .Definir("Estado", empresa?.Estado, TipoValor.Texto, "uf")
            .Definir("Cep", empresa?.Cep, TipoValor.Texto)
            .Definir("LogoUrl", empresa?.LogoUrl, TipoValor.Texto, "logo", "logotipo");

        var porItem = new Dictionary<long, RegistroDocumento>();
        foreach (var i in itens)
        {
            var rprod = DeEntidade(i.Produto, typeof(Produto)).Definir("Preco", i.Produto?.Preco, TipoValor.Moeda, "precodetabela", "valor");
            Extras(rprod, EntidadeAlvo.Produto, i.Produto?.Id);
            var ri = new RegistroDocumento()
                .Definir("ProdutoNome", partesDosItens.TryGetValue(i.Id, out var partesTexto)
                    ? $"{i.ProdutoNome ?? i.Produto?.Nome} (inclui: {partesTexto})" : i.ProdutoNome ?? i.Produto?.Nome, TipoValor.Texto, "nome", "descricao", "nomedoproduto", "item")
                .Definir("Partes", partesDosItens.GetValueOrDefault(i.Id), TipoValor.Texto, "partesdokit", "kit")
                .Definir("ProdutoCodigo", i.ProdutoCodigo ?? i.Produto?.Codigo, TipoValor.Texto, "codigo", "codigodoproduto", "sku")
                .Definir("Quantidade", i.Quantidade, TipoValor.Decimal, "qtd", "qtde", "quant")
                .Definir("Unidade", i.Produto?.Unidade, TipoValor.Texto, "un", "unidadedemedida")
                .Definir("PrecoUnitario", i.PrecoUnitario, TipoValor.Moeda, "preco", "valorunitario", "precounit", "unitario")
                .Definir("Desconto", i.Desconto, TipoValor.Percentual, "descontopercentual", "descontoporcentagem")
                .Definir("Total", totais[i.Id], TipoValor.Moeda, "valortotal", "subtotal", "totaldoitem")
                .Definir("Produto", rprod, TipoValor.Objeto);
            Extras(ri, EntidadeAlvo.ItemProposta, i.Id);
            porItem[i.Id] = ri;
            dados.Itens.Add(ri);
        }

        // Blocos = seções de produtos; itens sem seção formam um bloco final, para nenhum item sumir do documento.
        var idsSecao = secoes.Select(s => s.Id).ToHashSet();
        foreach (var s in secoes)
            dados.Blocos.Add(Bloco(s.Nome, itens.Where(i => i.SecaoId == s.Id).ToList(), porItem, totais));
        var soltos = itens.Where(i => i.SecaoId is null || !idsSecao.Contains(i.SecaoId.Value)).ToList();
        if (soltos.Count > 0) dados.Blocos.Add(Bloco(secoes.Count == 0 ? "Itens" : "Outros itens", soltos, porItem, totais));

        foreach (var pa in parcelas)
            dados.Parcelas.Add(new RegistroDocumento()
                .Definir("Numero", pa.Numero, TipoValor.Numero, "parcela", "n")
                .Definir("DataVencimento", pa.DataVencimento, TipoValor.Data, "vencimento", "data", "datadevencimento")
                .Definir("Valor", pa.Valor, TipoValor.Moeda, "valordaparcela")
                .Definir("Percentual", pa.Percentual, TipoValor.Percentual, "porcentagem")
                .Definir("Descricao", pa.Descricao, TipoValor.Texto, "observacao"));
        return dados;
    }

    /// <summary>
    /// Dados de um registro qualquer (cliente, contato, negócio, atividade ou proposta) para mensagens com variáveis
    /// ($cliente.Nome, $negocio.Titulo, $usuario.Email...). O registro principal é lido mesmo se já estiver inativo
    /// (gatilho "Removido"); sem registro (gatilho periódico) só valem $empresa e $hoje.
    /// Os objetos que não se aplicam existem vazios, como no documento da proposta.
    /// </summary>
    public static async Task<DadosDocumento> CarregarRegistroAsync(AppDbContext db, EntidadeAlvo alvo, long? registroId, CancellationToken ct)
    {
        if (alvo == EntidadeAlvo.Proposta && registroId is { } propostaId && await CarregarAsync(db, propostaId, ct) is { } daProposta)
            return daProposta;

        var t = db.EmpresaIdAtual;
        Cliente? cliente = null;
        PessoaContato? contato = null;
        Negocio? negocio = null;
        Atividade? atividade = null;
        long? responsavelId = null;

        if (registroId is { } id)
        {
            switch (alvo)
            {
                case EntidadeAlvo.Cliente:
                    cliente = await db.Clientes.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.EmpresaId == t, ct);
                    responsavelId = cliente?.ResponsavelId;
                    break;
                case EntidadeAlvo.PessoaContato:
                    contato = await db.PessoasContato.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.EmpresaId == t, ct);
                    cliente = contato is null ? null
                        : await db.Clientes.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(x => x.Id == contato.ClienteId && x.EmpresaId == t, ct);
                    responsavelId = cliente?.ResponsavelId;
                    break;
                case EntidadeAlvo.Negocio:
                    negocio = await db.Negocios.IgnoreQueryFilters().AsNoTracking().Include(n => n.Etapa).Include(n => n.Funil)
                        .FirstOrDefaultAsync(x => x.Id == id && x.EmpresaId == t, ct);
                    if (negocio is not null)
                    {
                        cliente = await db.Clientes.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(x => x.Id == negocio.ClienteId && x.EmpresaId == t, ct);
                        contato = negocio.PessoaContatoId is { } pc
                            ? await db.PessoasContato.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(x => x.Id == pc && x.EmpresaId == t, ct) : null;
                        responsavelId = negocio.ResponsavelId;
                    }
                    break;
                case EntidadeAlvo.Atividade:
                    atividade = await db.Atividades.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.EmpresaId == t, ct);
                    if (atividade is not null)
                    {
                        cliente = atividade.ClienteId is { } ci
                            ? await db.Clientes.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(x => x.Id == ci && x.EmpresaId == t, ct) : null;
                        contato = atividade.PessoaContatoId is { } pc
                            ? await db.PessoasContato.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(x => x.Id == pc && x.EmpresaId == t, ct) : null;
                        negocio = atividade.NegocioId is { } ni
                            ? await db.Negocios.IgnoreQueryFilters().AsNoTracking().Include(n => n.Etapa).Include(n => n.Funil)
                                .FirstOrDefaultAsync(x => x.Id == ni && x.EmpresaId == t, ct) : null;
                        responsavelId = atividade.ResponsavelId;
                    }
                    break;
            }
        }

        var responsavel = responsavelId is { } rid
            ? await db.Usuarios.IgnoreQueryFilters().AsNoTracking().Where(u => u.Id == rid && u.EmpresaId == t)
                .Select(u => new { u.Nome, u.Email, u.FotoUrl, Cargo = u.Cargo != null ? u.Cargo.Nome : null, Departamento = u.Departamento != null ? u.Departamento.Nome : null })
                .FirstOrDefaultAsync(ct)
            : null;
        var empresa = await db.Empresas.AsNoTracking().FirstOrDefaultAsync(e => e.Id == t, ct);

        var registros = new Dictionary<EntidadeAlvo, List<long>>
        {
            [EntidadeAlvo.Cliente] = cliente is null ? [] : [cliente.Id],
            [EntidadeAlvo.PessoaContato] = contato is null ? [] : [contato.Id],
            [EntidadeAlvo.Negocio] = negocio is null ? [] : [negocio.Id],
            [EntidadeAlvo.Atividade] = atividade is null ? [] : [atividade.Id],
            [EntidadeAlvo.Usuario] = responsavelId is { } respId && responsavel is not null ? [respId] : [],
        };
        var idioma = await IdiomaConta.ObterAsync(db, t, ct);
        var (personalizados, campos) = await PersonalizadosAsync(db, registros, idioma, ct);
        void Extras(RegistroDocumento r, EntidadeAlvo a, long? rid2) => AdicionarPersonalizados(r, personalizados, campos, a, rid2, idioma);

        var dados = new DadosDocumento { Regional = Conta.FormatosRegionais.Formato(empresa?.Idioma) };
        var rc = DeEntidade(cliente, typeof(Cliente)).Definir("Documento", cliente?.Documento, TipoValor.Texto, "cnpj", "cpf", "cnpjcpf", "cpfcnpj");
        Extras(rc, EntidadeAlvo.Cliente, cliente?.Id);
        dados.Raizes["cliente"] = rc;

        var rcont = DeEntidade(contato, typeof(PessoaContato)).Definir("Documento", contato?.Documento, TipoValor.Texto, "cpf");
        Extras(rcont, EntidadeAlvo.PessoaContato, contato?.Id);
        dados.Raizes["contato"] = rcont;

        var rn = DeEntidade(negocio, typeof(Negocio))
            .Definir("Titulo", negocio?.Titulo, TipoValor.Texto, "nome")
            .Definir("Etapa", negocio?.Etapa?.Nome, TipoValor.Texto)
            .Definir("Funil", negocio?.Funil?.Nome, TipoValor.Texto)
            .Definir("PrevisaoFechamento", negocio?.PrevisaoFechamento, TipoValor.Data, "previsao", "previsaodefechamento");
        Extras(rn, EntidadeAlvo.Negocio, negocio?.Id);
        dados.Raizes["negocio"] = rn;

        var ra = DeEntidade(atividade, typeof(Atividade));
        Extras(ra, EntidadeAlvo.Atividade, atividade?.Id);
        dados.Raizes["atividade"] = ra;

        dados.Raizes["usuario"] = new RegistroDocumento()
            .Definir("Nome", responsavel?.Nome, TipoValor.Texto)
            .Definir("Email", responsavel?.Email, TipoValor.Texto, "e-mail")
            .Definir("FotoUrl", responsavel?.FotoUrl, TipoValor.Texto, "foto")
            .Definir("Cargo", responsavel?.Cargo, TipoValor.Texto)
            .Definir("Departamento", responsavel?.Departamento, TipoValor.Texto);
        Extras((RegistroDocumento)dados.Raizes["usuario"], EntidadeAlvo.Usuario, responsavelId);

        dados.Raizes["empresa"] = new RegistroDocumento()
            .Definir("Nome", empresa?.Nome, TipoValor.Texto, "nomefantasia")
            .Definir("RazaoSocial", empresa?.RazaoSocial, TipoValor.Texto)
            .Definir("Cnpj", empresa?.Cnpj, TipoValor.Texto, "documento")
            .Definir("Telefone", empresa?.Telefone, TipoValor.Texto)
            .Definir("Email", empresa?.Email, TipoValor.Texto)
            .Definir("Endereco", empresa?.Endereco, TipoValor.Texto)
            .Definir("Cidade", empresa?.Cidade, TipoValor.Texto)
            .Definir("Estado", empresa?.Estado, TipoValor.Texto, "uf")
            .Definir("Cep", empresa?.Cep, TipoValor.Texto)
            .Definir("LogoUrl", empresa?.LogoUrl, TipoValor.Texto, "logo", "logotipo");
        return dados;
    }

    private static BlocoDocumento Bloco(string? nome, List<ItemProposta> itens, Dictionary<long, RegistroDocumento> porItem, Dictionary<long, decimal> totais)
    {
        var r = new RegistroDocumento()
            .Definir("Nome", nome ?? "", TipoValor.Texto, "titulo")
            .Definir("Subtotal", itens.Sum(i => totais[i.Id]), TipoValor.Moeda, "total", "valortotal", "totaldobloco")
            .Definir("QuantidadeItens", itens.Count, TipoValor.Numero, "quantidadedeitens");
        return new BlocoDocumento(r, itens.Select(i => porItem[i.Id]).ToList());
    }

    /// <summary>Total do item gravado; sem ele, quantidade × preço × (1 − desconto%).</summary>
    private static decimal TotalItem(ItemProposta i)
        => i.Total ?? Math.Round((decimal)(i.Quantidade ?? 0) * (i.PrecoUnitario ?? 0m) * (1m - (decimal)(i.Desconto ?? 0) / 100m), 2, MidpointRounding.AwayFromZero);

    /// <summary>Propriedades simples da entidade, com o tipo de exibição pelo tipo .NET (decimal = moeda).</summary>
    private static RegistroDocumento DeEntidade(object? entidade, Type tipoEntidade)
    {
        var r = new RegistroDocumento();
        foreach (var prop in ContextoFormula.PropriedadesSimples(tipoEntidade))
        {
            if (Ocultas.Contains(prop.Name)) continue;
            var valor = entidade is null ? null : prop.GetValue(entidade);
            var tipo = Nullable.GetUnderlyingType(prop.PropertyType) ?? prop.PropertyType;
            var t = tipo == typeof(decimal) ? TipoValor.Moeda
                : tipo == typeof(double) || tipo == typeof(float) ? TipoValor.Decimal
                : tipo == typeof(int) || tipo == typeof(long) ? TipoValor.Numero
                : tipo == typeof(DateTime) ? TipoValor.Data
                : tipo == typeof(bool) ? TipoValor.Booleano
                : TipoValor.Texto;
            if (valor is Enum e) valor = SepararPalavras(e.ToString());
            r.Definir(prop.Name, valor, t, SepararPalavras(prop.Name));
        }
        return r;
    }

    [GeneratedRegex("(?<=[a-zà-ú])(?=[A-Z])")]
    private static partial Regex RegexMaiuscula();

    private static string SepararPalavras(string s) => RegexMaiuscula().Replace(s, " ");

    private sealed record Personalizado(EntidadeAlvo Entidade, long RegistroId, string Nome, string Apelido, object? Valor, TipoValor Tipo, string[] Aliases);

    /// <summary>Títulos traduzidos do campo valem como nome alternativo no modelo ($cliente.Phone); o nome em pt-BR continua valendo.</summary>
    private static string[] Aliases(Campo c, params string[] extras)
        => new[] { c.Nome, c.RotuloEnUs, c.RotuloEs }.Concat(extras).Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!).Distinct().ToArray();

    private static async Task<(List<Personalizado> Valores, List<Campo> Campos)> PersonalizadosAsync(
        AppDbContext db, Dictionary<EntidadeAlvo, List<long>> registros, string idioma, CancellationToken ct)
    {
        var entidades = registros.Keys.ToList();
        var campos = await db.Campos.AsNoTracking().Where(c => !c.Nativo && entidades.Contains(c.EntidadeAlvo)).ToListAsync(ct);
        if (campos.Count == 0) return ([], campos);
        var ids = registros.Values.SelectMany(x => x).Distinct().ToList();
        var camposIds = campos.Select(c => c.Id).ToList();
        var valores = await db.ValoresCampo.AsNoTracking()
            .Where(v => camposIds.Contains(v.CampoId) && entidades.Contains(v.EntidadeAlvo) && ids.Contains(v.RegistroId)).ToListAsync(ct);
        var porId = campos.ToDictionary(c => c.Id);
        var lista = new List<Personalizado>();
        foreach (var v in valores)
        {
            if (!porId.TryGetValue(v.CampoId, out var c) || c.EntidadeAlvo != v.EntidadeAlvo) continue;
            if (!registros.TryGetValue(v.EntidadeAlvo, out var doTipo) || !doTipo.Contains(v.RegistroId)) continue;
            var bruto = Infrastructure.Formulas.MontadorContextoFormula.ValorParaFormula(c, v);
            object? valor = bruto is System.Collections.IEnumerable nomes && bruto is not string ? string.Join(", ", nomes.Cast<object?>().Select(x => Convert.ToString(x, System.Globalization.CultureInfo.InvariantCulture))) : bruto;
            var tipo = c.Tipo switch
            {
                TipoCampo.Moeda => TipoValor.Moeda,
                TipoCampo.Decimal => TipoValor.Decimal,
                TipoCampo.Percentagem => TipoValor.Percentual,
                TipoCampo.Numero => TipoValor.Numero,
                TipoCampo.Data or TipoCampo.DataRelativa => TipoValor.Data,
                TipoCampo.DataHora or TipoCampo.Assinatura => TipoValor.DataHora,
                TipoCampo.Booleano or TipoCampo.Consentimento => TipoValor.Booleano,
                TipoCampo.Html => TipoValor.Html,
                _ => TipoValor.Texto,
            };
            // Campo de data guarda o dia como meia-noite UTC; sem tirar o "Utc", o fuso da conta o mostraria no dia anterior.
            if (c.Tipo is TipoCampo.Data or TipoCampo.DataRelativa && valor is DateTime dia) valor = DateTime.SpecifyKind(dia.Date, DateTimeKind.Unspecified);
            if (c.PermiteMultiplosValores) tipo = TipoValor.Texto; // vários valores saem separados por vírgula
            if (c.Tipo == TipoCampo.Referencia) { valor = v.ProdutoValorNome ?? v.UsuarioValorNome ?? valor?.ToString(); tipo = TipoValor.Texto; }
            // Duração sai como "1h30" (a fórmula recebe os minutos).
            if (c.Tipo == TipoCampo.Duracao) { valor = v.ValorInteiro is { } minutos ? DuracaoCampo.Formatar(minutos) : null; tipo = TipoValor.Texto; }
            lista.Add(new Personalizado(v.EntidadeAlvo, v.RegistroId, c.Nome, c.ObterApelido(), valor, tipo, Aliases(c)));
            // Consentimento e assinatura: quando e por quem ($cliente.Aceite.Em, $cliente.Aceite.Por não existem; use "Aceite Em" e "Aceite Por").
            if (c.Tipo == TipoCampo.Consentimento)
                lista.Add(new Personalizado(v.EntidadeAlvo, v.RegistroId, $"{c.Nome} em", c.ObterApelido() + "Em", v.ValorDataHora, TipoValor.DataHora, [$"{c.Nome} em"]));
            if (c.Tipo is TipoCampo.Consentimento or TipoCampo.Assinatura)
                lista.Add(new Personalizado(v.EntidadeAlvo, v.RegistroId, $"{c.Nome} por", c.ObterApelido() + "Por", v.UsuarioValorNome, TipoValor.Texto, [$"{c.Nome} por"]));
        }
        return (lista, campos);
    }

    /// <summary>Campos personalizados do registro; os sem valor (ou sem registro) entram vazios.</summary>
    private static void AdicionarPersonalizados(RegistroDocumento r, List<Personalizado> valores, List<Campo> campos, EntidadeAlvo entidade, long? registroId, string idioma)
    {
        if (registroId is { } id)
            foreach (var x in valores.Where(x => x.Entidade == entidade && x.RegistroId == id))
                r.Definir(x.Apelido, x.Valor, x.Tipo, x.Aliases);
        foreach (var c in campos.Where(c => c.EntidadeAlvo == entidade))
        {
            r.Definir(c.ObterApelido(), null, TipoValor.Texto, Aliases(c));
            if (c.Tipo == TipoCampo.Consentimento) r.Definir(c.ObterApelido() + "Em", null, TipoValor.DataHora, $"{c.Nome} em");
            if (c.Tipo is TipoCampo.Consentimento or TipoCampo.Assinatura) r.Definir(c.ObterApelido() + "Por", null, TipoValor.Texto, $"{c.Nome} por");
        }
    }
}