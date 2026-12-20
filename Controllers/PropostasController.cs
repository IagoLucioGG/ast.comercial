using System.Text.Json;
using AST.Comercial.Application.Dtos;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Application.Servicos;
using AST.Comercial.Domain.Entidades;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OData.Deltas;
using Microsoft.AspNetCore.OData.Query;
using Microsoft.AspNetCore.OData.Routing.Controllers;

namespace AST.Comercial.Controllers;

[AcessoNegadoAprovacaoFilter]
public class PropostasController(IPropostaServico servico) : ODataController
{
    [EnableQuery]
    public IQueryable<Proposta> Get() => servico.ObterTodos();

    [EnableQuery]
    public async Task<ActionResult<Proposta>> Get(long key)
    {
        var resultado = await servico.ObterPorIdAsync(key);
        return resultado is null ? NotFound() : Ok(resultado);
    }

    public async Task<ActionResult> Post([FromBody] Delta<Proposta> delta, CancellationToken ct)
    {
        var resultado = await servico.CriarAsync(delta, ct);
        return Created(resultado);
    }

    public async Task<ActionResult> Patch(long key, [FromBody] Delta<Proposta> delta, CancellationToken ct)
    {
        var resultado = await servico.AtualizarAsync(key, delta, ct);
        return resultado is null ? NotFound() : Ok(resultado);
    }

    public async Task<ActionResult> Delete(long key, CancellationToken ct)
    {
        var removido = await servico.RemoverAsync(key, ct);
        return removido ? NoContent() : NotFound();
    }

    /// <summary>Gera a chave (se faltar), marca como compartilhada e devolve { chave, url }.</summary>
    [HttpPost("odata/Propostas({key})/Compartilhar")]
    public async Task<ActionResult> Compartilhar(long key, CancellationToken ct)
    {
        var resultado = await servico.CompartilharAsync(key, ct);
        return resultado is null ? NotFound() : Ok(resultado);
    }

    /// <summary>Recalcula totais dos itens e o valor da proposta (itens − desconto + frete).</summary>
    [HttpPost("odata/Propostas({key})/Recalcular")]
    public async Task<ActionResult> Recalcular(long key, CancellationToken ct)
    {
        var resultado = await servico.RecalcularAsync(key, ct);
        return resultado is null ? NotFound() : Entidade(resultado);
    }

    /// <summary>
    /// Aprova a proposta. Com fluxo de aprovação aplicável, só o aprovador do nível atual (ou Administrador) pode (403)
    /// e a aprovação avança de nível; sem fluxo, mantém o comportamento anterior. Corpo opcional: { "comentario": "..." }.
    /// </summary>
    [HttpPost("odata/Propostas({key})/Aprovar")]
    public async Task<ActionResult> Aprovar(long key, [FromBody] DecisaoAprovacaoRequest? corpo, CancellationToken cancellationToken)
    {
        try
        {
            await servico.AprovarAsync(key, corpo?.Comentario ?? corpo?.Observacao, cancellationToken);
            return NoContent();
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
    }

    /// <summary>Rejeita a proposta. Com fluxo aplicável o comentário é obrigatório (422).</summary>
    [HttpPost("odata/Propostas({key})/Rejeitar")]
    public async Task<ActionResult> Rejeitar(long key, [FromBody] DecisaoAprovacaoRequest? corpo, CancellationToken cancellationToken)
    {
        try
        {
            await servico.RejeitarAsync(key, corpo?.Comentario ?? corpo?.Observacao, cancellationToken);
            return NoContent();
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
    }

    /// <summary>Pede a aprovação (avalia os fluxos ativos). 422 se nenhum fluxo se aplicar. Corpo opcional: { "observacao": "..." }.</summary>
    [HttpPost("odata/Propostas({key})/SolicitarAprovacao")]
    public async Task<ActionResult> SolicitarAprovacao(long key, [FromBody] SolicitarAprovacaoRequest? corpo, CancellationToken ct)
    {
        try
        {
            var resultado = await servico.SolicitarAprovacaoAsync(key, corpo?.Observacao, ct);
            return new JsonResult(resultado, OpcoesApi);
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
    }

    /// <summary>Cópia com número novo, no mesmo negócio ou em outro. Corpo opcional: { "negocioId": 12 }.</summary>
    [HttpPost("odata/Propostas({key})/Duplicar")]
    public async Task<ActionResult> Duplicar(long key, [FromBody] DuplicarPropostaRequest? corpo, CancellationToken ct)
    {
        try
        {
            var copia = await servico.DuplicarAsync(key, corpo?.NegocioId, ct);
            return StatusCode(StatusCodes.Status201Created, new { copia.Id, copia.Numero, copia.Prefixo, Codigo = CodigoProposta.De(copia) });
        }
        catch (KeyNotFoundException) { return NotFound(); }
    }

    /// <summary>Revisão seguinte (mesmo número) a partir da revisão atual; a anterior fica só para consulta.</summary>
    [HttpPost("odata/Propostas({key})/Revisar")]
    public async Task<ActionResult> Revisar(long key, CancellationToken ct)
    {
        try
        {
            var nova = await servico.RevisarAsync(key, ct);
            return StatusCode(StatusCodes.Status201Created, new { nova.Id, nova.Numero, nova.Revisao, Codigo = CodigoProposta.De(nova) });
        }
        catch (KeyNotFoundException) { return NotFound(); }
    }

    /// <summary>Pré-visualização do documento (não grava). Corpo opcional: { "modeloId": 3 } ou { "salvo": true }.</summary>
    [HttpPost("odata/Propostas({key})/RenderizarDocumento")]
    public async Task<ActionResult> RenderizarDocumento(long key, [FromBody] DocumentoPropostaRequest? corpo, CancellationToken ct)
    {
        var r = await servico.RenderizarDocumentoAsync(key, corpo?.ModeloId, corpo?.Salvo ?? false, ct);
        return r is null ? NotFound() : new JsonResult(r, OpcoesApi);
    }

    /// <summary>Gera o documento com o modelo e grava na proposta (o que o cliente vê no link).</summary>
    [HttpPost("odata/Propostas({key})/GerarDocumento")]
    public async Task<ActionResult> GerarDocumento(long key, [FromBody] DocumentoPropostaRequest? corpo, CancellationToken ct)
    {
        var r = await servico.GerarDocumentoAsync(key, corpo?.ModeloId, ct);
        return r is null ? NotFound() : new JsonResult(r, OpcoesApi);
    }

    /// <summary>Envia a proposta por e-mail (compartilha, gera o documento e registra o envio com link próprio).</summary>
    [HttpPost("odata/Propostas({key})/EnviarEmail")]
    public async Task<ActionResult> EnviarEmail(long key, [FromBody] EnviarEmailPropostaRequest corpo, CancellationToken ct)
    {
        try
        {
            var r = await servico.EnviarEmailAsync(key, corpo, ct);
            if (r is null) return NotFound();
            // Falha do servidor de e-mail: o envio fica registrado como "Falhou", com o motivo.
            return r.Situacao == "Falhou"
                ? StatusCode(StatusCodes.Status502BadGateway, new { erro = $"O servidor de e-mail recusou o envio: {r.Erro}", status = 502, envio = r })
                : new JsonResult(r, OpcoesApi);
        }
        catch (AST.Comercial.Infrastructure.Email.EmailIndisponivelException e) { return StatusCode(StatusCodes.Status503ServiceUnavailable, new { erro = e.Message, status = 503 }); }
    }

    /// <summary>Reenvia um e-mail que falhou (aba Envios → Reenviar).</summary>
    [HttpPost("odata/Propostas({key})/Reenviar")]
    public async Task<ActionResult> Reenviar(long key, [FromBody] ReenviarPropostaRequest corpo, CancellationToken ct)
    {
        try
        {
            var r = await servico.ReenviarAsync(key, corpo.EnvioId, corpo.Origem, ct);
            if (r is null) return NotFound();
            return r.Situacao == "Falhou"
                ? StatusCode(StatusCodes.Status502BadGateway, new { erro = $"O servidor de e-mail recusou o envio: {r.Erro}", status = 502, envio = r })
                : new JsonResult(r, OpcoesApi);
        }
        catch (AST.Comercial.Infrastructure.Email.EmailIndisponivelException e) { return StatusCode(StatusCodes.Status503ServiceUnavailable, new { erro = e.Message, status = 503 }); }
    }

    /// <summary>Registra envio por WhatsApp ou link copiado e devolve o link com código próprio (e o wa.me).</summary>
    [HttpPost("odata/Propostas({key})/RegistrarEnvio")]
    public async Task<ActionResult> RegistrarEnvio(long key, [FromBody] RegistrarEnvioPropostaRequest corpo, CancellationToken ct)
    {
        var r = await servico.RegistrarEnvioAsync(key, corpo, ct);
        return r is null ? NotFound() : new JsonResult(r, OpcoesApi);
    }

    /// <summary>Envios da proposta e aberturas do link.</summary>
    [HttpGet("odata/Propostas({key})/Envios")]
    public async Task<ActionResult> Envios(long key, CancellationToken ct)
    {
        var r = await servico.ListarEnviosAsync(key, ct);
        return r is null ? NotFound() : new JsonResult(r, OpcoesApi);
    }

    /// <summary>PDF do documento salvo (ou gerado com o modelo, se ainda não houver).</summary>
    [HttpGet("odata/Propostas({key})/Pdf")]
    /// <remarks>Com <c>?modeloId=</c>, PDF de teste com esse modelo (sem gravar), para o editor de modelos.</remarks>
    public async Task<ActionResult> Pdf(long key, [FromQuery] long? modeloId, CancellationToken ct)
    {
        try
        {
            var arquivo = modeloId is { } m ? await servico.PdfComModeloAsync(key, m, ct) : await servico.PdfAsync(key, ct);
            return arquivo is null ? NotFound() : File(arquivo.Conteudo, "application/pdf", arquivo.NomeArquivo);
        }
        catch (AST.Comercial.Infrastructure.Pdf.PdfIndisponivelException e) { return StatusCode(StatusCodes.Status503ServiceUnavailable, new { erro = e.Message, status = 503 }); }
        catch (TimeoutException e) { return StatusCode(StatusCodes.Status504GatewayTimeout, new { erro = e.Message, status = 504 }); }
    }

    /// <summary>Todas as revisões do mesmo número, da mais nova para a mais antiga.</summary>
    [HttpGet("odata/Propostas({key})/Revisoes")]
    public async Task<ActionResult> Revisoes(long key, CancellationToken ct)
    {
        var lista = await servico.ListarRevisoesAsync(key, ct);
        return lista is null ? NotFound() : new JsonResult(lista, OpcoesApi);
    }

    private static readonly JsonSerializerOptions OpcoesApi = new(JsonSerializerDefaults.Web);

    [EnableQuery]
    [HttpGet("odata/Propostas@Produtos")]
    public IQueryable<ItemProposta> ObterProdutos() => servico.ObterProdutos();

    [HttpPost("odata/Propostas@Produtos")]
    public async Task<ActionResult> CriarProduto([FromBody] JsonElement corpo, CancellationToken ct)
    {
        var delta = DeltaDeJson<ItemProposta>(corpo);
        var resultado = await servico.CriarProdutoAsync(delta, ct);
        return Entidade(resultado, 201);
    }

    [HttpPatch("odata/Propostas@Produtos({key})")]
    public async Task<ActionResult> AtualizarProduto(long key, [FromBody] JsonElement corpo, CancellationToken ct)
    {
        var delta = DeltaDeJson<ItemProposta>(corpo);
        var resultado = await servico.AtualizarProdutoAsync(key, delta, ct);
        return resultado is null ? NotFound() : Entidade(resultado);
    }

    /// <summary>Kit na proposta: POST cria o item com as partes escolhidas; PUT troca as partes; GET lista as partes dos itens.</summary>
    [HttpPost("odata/Propostas@ProdutosKit")]
    public async Task<ActionResult> CriarProdutoKit([FromBody] NovoItemKitProposta? corpo, CancellationToken ct)
    {
        if (corpo is null) return BadRequest(new { erro = "Informe o kit e as partes escolhidas.", status = 400 });
        return Entidade(await servico.CriarKitAsync(corpo, ct), 201);
    }

    [HttpPut("odata/Propostas@ProdutosKit({key})")]
    public async Task<ActionResult> DefinirPartesKit(long key, [FromBody] PartesKitRequest? corpo, CancellationToken ct)
    {
        var resultado = await servico.DefinirPartesKitAsync(key, corpo?.Partes ?? [], ct);
        return resultado is null ? NotFound() : Entidade(resultado);
    }

    [HttpGet("odata/Propostas@ProdutosPartes")]
    public async Task<ActionResult> PartesDosProdutos([FromQuery] long propostaId, CancellationToken ct)
        => Ok(await servico.ObterPartesKitAsync(propostaId, ct));

    [HttpDelete("odata/Propostas@Produtos({key})")]
    public async Task<ActionResult> RemoverProduto(long key, CancellationToken ct)
    {
        var removido = await servico.RemoverProdutoAsync(key, ct);
        return removido ? NoContent() : NotFound();
    }

    [EnableQuery]
    [HttpGet("odata/Propostas@Secoes")]
    public IQueryable<SecaoProposta> ObterSecoes() => servico.ObterSecoes();

    [HttpPost("odata/Propostas@Secoes")]
    public async Task<ActionResult> CriarSecao([FromBody] JsonElement corpo, CancellationToken ct)
    {
        var delta = DeltaDeJson<SecaoProposta>(corpo);
        var resultado = await servico.CriarSecaoAsync(delta, ct);
        return Entidade(resultado, 201);
    }

    [HttpPatch("odata/Propostas@Secoes({key})")]
    public async Task<ActionResult> AtualizarSecao(long key, [FromBody] JsonElement corpo, CancellationToken ct)
    {
        var delta = DeltaDeJson<SecaoProposta>(corpo);
        var resultado = await servico.AtualizarSecaoAsync(key, delta, ct);
        return resultado is null ? NotFound() : Entidade(resultado);
    }

    [HttpDelete("odata/Propostas@Secoes({key})")]
    public async Task<ActionResult> RemoverSecao(long key, CancellationToken ct)
    {
        var removido = await servico.RemoverSecaoAsync(key, ct);
        return removido ? NoContent() : NotFound();
    }

    [EnableQuery]
    [HttpGet("odata/Propostas@Parcelas")]
    public IQueryable<ParcelaProposta> ObterParcelas() => servico.ObterParcelas();

    [HttpPost("odata/Propostas@Parcelas")]
    public async Task<ActionResult> CriarParcela([FromBody] JsonElement corpo, CancellationToken ct)
    {
        var delta = DeltaDeJson<ParcelaProposta>(corpo);
        var resultado = await servico.CriarParcelaAsync(delta, ct);
        return Entidade(resultado, 201);
    }

    [HttpPatch("odata/Propostas@Parcelas({key})")]
    public async Task<ActionResult> AtualizarParcela(long key, [FromBody] JsonElement corpo, CancellationToken ct)
    {
        var delta = DeltaDeJson<ParcelaProposta>(corpo);
        var resultado = await servico.AtualizarParcelaAsync(key, delta, ct);
        return resultado is null ? NotFound() : Entidade(resultado);
    }

    [HttpDelete("odata/Propostas@Parcelas({key})")]
    public async Task<ActionResult> RemoverParcela(long key, CancellationToken ct)
    {
        var removido = await servico.RemoverParcelaAsync(key, ct);
        return removido ? NoContent() : NotFound();
    }

    [HttpGet("odata/Propostas@StatusAprovacao")]
    public ActionResult ObterStatusAprovacao()
    {
        var valores = Enum.GetNames<StatusAprovacaoProposta>().Select((nome, i) => new { Id = i, Nome = nome });
        return Ok(valores);
    }

    /// <summary>
    /// As rotas "odata/Propostas@..." não são rotas OData válidas (o roteador as registra como MVC comum),
    /// então Delta&lt;T&gt; chegava vazio (ex.: PropostaId = 0 → violação de FK). Monta o Delta a partir do JSON,
    /// aceitando apenas propriedades escalares (sem navegação/coleções) e nunca Id/EmpresaId/datas de controle.
    /// </summary>
    private static Delta<T> DeltaDeJson<T>(JsonElement corpo) where T : class
    {
        if (corpo.ValueKind != JsonValueKind.Object)
            throw new AST.Comercial.Application.RegraNegocioException("Corpo da requisição deve ser um objeto JSON.");

        var delta = new Delta<T>();
        foreach (var prop in corpo.EnumerateObject())
        {
            if (prop.Name.StartsWith('@')) continue; // anotações OData
            var info = typeof(T).GetProperty(prop.Name,
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.IgnoreCase);
            if (info is null || !info.CanWrite || CamposBloqueados.Contains(info.Name)) continue;

            var tipo = Nullable.GetUnderlyingType(info.PropertyType) ?? info.PropertyType;
            var escalar = tipo.IsPrimitive || tipo.IsEnum || tipo == typeof(string) || tipo == typeof(decimal)
                || tipo == typeof(DateTime) || tipo == typeof(DateTimeOffset) || tipo == typeof(Guid);
            if (!escalar) continue;

            object? valor;
            try
            {
                valor = prop.Value.ValueKind == JsonValueKind.Null
                    ? null
                    : JsonSerializer.Deserialize(prop.Value.GetRawText(), info.PropertyType, OpcoesJson);
            }
            catch (JsonException)
            {
                throw new AST.Comercial.Application.RegraNegocioException($"Valor inválido para '{info.Name}'.");
            }

            if (valor is DateTime dt && dt.Kind != DateTimeKind.Utc)
                valor = dt.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(dt, DateTimeKind.Utc) : dt.ToUniversalTime();
            if (valor is null && info.PropertyType.IsValueType && Nullable.GetUnderlyingType(info.PropertyType) is null)
                throw new AST.Comercial.Application.RegraNegocioException($"'{info.Name}' não aceita nulo.");

            delta.TrySetPropertyValue(info.Name, valor);
        }
        return delta;
    }

    /// <summary>
    /// Rotas fora do roteamento OData serializam em camelCase; as entidades são devolvidas em PascalCase,
    /// igual às respostas OData (o front usa Id, PropostaId, Valor...).
    /// </summary>
    private static JsonResult Entidade(object valor, int status = 200)
        => new(valor, OpcoesSaida) { StatusCode = status };

    private static readonly JsonSerializerOptions OpcoesSaida = new()
    {
        PropertyNamingPolicy = null,
        ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
    };

    private static readonly HashSet<string> CamposBloqueados = new(StringComparer.OrdinalIgnoreCase)
    {
        "Id", "EmpresaId", "CriadoEm", "AtualizadoEm", "Ativo"
    };

    private static readonly JsonSerializerOptions OpcoesJson = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
    };
}
