using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data.Migrations;
using Microsoft.EntityFrameworkCore;
namespace AST.Comercial.Tests.Integracao;

/// <summary>Propostas, item 9.2 da paridade: modelos separados por tipo (Proposta e Documento) e formulário por modelo.</summary>
public class PropostasModelosTipoTests(ApiFixture api) : TesteApi(api)
{
    private static async Task<long> ModeloAsync(HttpClient admin, string nome, object extra)
    {
        var corpo = new Dictionary<string, object?> { ["Nome"] = Unico(nome), ["EntidadeAlvo"] = "Proposta" };
        foreach (var p in extra.GetType().GetProperties()) corpo[p.Name] = p.GetValue(extra);
        var id = IdDe(await CriarAsync(admin, "/odata/ModelosDocumento", corpo));
        await CriarAsync(admin, "/odata/SecoesModelo", new { ModeloDocumentoId = id, Nome = "Corpo", Ordem = 1, ConteudoHtml = $"<h1>{nome}</h1>" });
        return id;
    }
    private static async Task<List<(long Id, bool Padrao, long? FormularioId)>> DisponiveisAsync(HttpClient http, string consulta)
    {
        var resp = await http.GetAsync($"/api/modelos-documento/disponiveis?{consulta}");
        await EsperarAsync(resp, HttpStatusCode.OK);
        return (await LerJsonAsync(resp)).EnumerateArray().Select(m => (m.GetProperty("id").GetInt64(), m.GetProperty("padrao").GetBoolean(),
            m.TryGetProperty("formularioId", out var f) && f.ValueKind == JsonValueKind.Number ? f.GetInt64() : (long?)null)).ToList();
    }
    private Task<ModeloDocumento> LerModeloAsync(long id)
        => Api.NoBancoAsync(C.EmpresaA, db => db.ModelosDocumento.IgnoreQueryFilters().AsNoTracking().SingleAsync(m => m.Id == id));
    private Task<Proposta> LerPropostaAsync(long id)
        => Api.NoBancoAsync(C.EmpresaA, db => db.Propostas.IgnoreQueryFilters().AsNoTracking().SingleAsync(p => p.Id == id));
    private static async Task<long> FormularioAsync(HttpClient admin, string entidade, params object[] campos)
    {
        var form = IdDe(await CriarAsync(admin, "/odata/Formularios", new { Nome = Unico("Form"), EntidadeAlvo = entidade }));
        var ordem = 1;
        foreach (var c in campos)
        {
            var corpo = new Dictionary<string, object?> { ["FormularioId"] = form, ["Ordem"] = ordem++, ["Visivel"] = true };
            foreach (var p in c.GetType().GetProperties()) corpo[p.Name] = p.GetValue(c);
            await CriarAsync(admin, "/odata/CamposFormulario", corpo);
        }
        return form;
    }
    private async Task<HttpResponseMessage> CriarPropostaAsync(HttpClient http, object extra, long? negocio = null)
    {
        var corpo = new Dictionary<string, object?> { ["Titulo"] = Unico("Proposta"), ["ClienteId"] = C.ClienteA };
        foreach (var p in extra.GetType().GetProperties()) corpo[p.Name] = p.GetValue(extra);
        if (negocio is { } n) corpo["NegocioId"] = n;
        return await http.PostAsync("/odata/Propostas", Json(corpo));
    }

    [Fact]
    public async Task Lista_e_padrao_sao_por_tipo()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var proposta = await ModeloAsync(admin, "Proposta padrão", new { Padrao = true });
        var documento = await ModeloAsync(admin, "Documento padrão", new { Padrao = true, Tipo = "Documento" });
        try
        {
            // Um padrão da empresa por tipo: marcar o do documento não tira o da proposta.
            Assert.True((await LerModeloAsync(proposta)).Padrao);
            Assert.True((await LerModeloAsync(documento)).Padrao);
            Assert.Equal(TipoProposta.Documento, (await LerModeloAsync(documento)).Tipo);
            Assert.Equal(TipoProposta.Proposta, (await LerModeloAsync(proposta)).Tipo); // sem informar, é de proposta

            var daProposta = await DisponiveisAsync(admin, "tipo=Proposta");
            Assert.Contains(daProposta, m => m.Id == proposta);
            Assert.DoesNotContain(daProposta, m => m.Id == documento);
            Assert.Equal(proposta, daProposta.Single(m => m.Padrao).Id);
            var semTipo = await DisponiveisAsync(admin, "");
            Assert.Equal(daProposta.Select(m => m.Id), semTipo.Select(m => m.Id)); // sem tipo = proposta

            var dosDocumentos = await DisponiveisAsync(admin, "tipo=Documento");
            Assert.Contains(dosDocumentos, m => m.Id == documento);
            Assert.DoesNotContain(dosDocumentos, m => m.Id == proposta);
            Assert.Equal(documento, dosDocumentos.Single(m => m.Padrao).Id);

            // Marcar outro padrão do mesmo tipo tira só a marca daquele tipo.
            var outro = await ModeloAsync(admin, "Outro documento", new { Tipo = "Documento" });
            try
            {
                await EsperarAsync(await PatchAsync(admin, $"/odata/ModelosDocumento({outro})", new { Padrao = true }), HttpStatusCode.OK);
                Assert.False((await LerModeloAsync(documento)).Padrao);
                Assert.True((await LerModeloAsync(proposta)).Padrao);
            }
            finally { await admin.DeleteAsync($"/odata/ModelosDocumento({outro})"); }

            await EsperarAsync(await admin.GetAsync("/api/modelos-documento/disponiveis?tipo=Venda"), HttpStatusCode.BadRequest);
            await EsperarAsync(await PatchAsync(admin, $"/odata/ModelosDocumento({proposta})", new { Tipo = "Venda" }), HttpStatusCode.BadRequest);
        }
        finally
        {
            foreach (var m in new[] { proposta, documento }) await admin.DeleteAsync($"/odata/ModelosDocumento({m})");
        }
    }

    [Fact]
    public async Task Padrao_por_funil_tambem_e_por_tipo()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var proposta = await ModeloAsync(admin, "Proposta do funil", new { FunisPadrao = new[] { C.FunilRigido } });
        var documento = await ModeloAsync(admin, "Documento do funil", new { Tipo = "Documento", FunisPadrao = new[] { C.FunilRigido } });
        try
        {
            Assert.Equal([C.FunilRigido], (await LerModeloAsync(proposta)).FunisPadrao);
            Assert.Equal([C.FunilRigido], (await LerModeloAsync(documento)).FunisPadrao);
            var negocio = await NovoNegocioAsync(C.AdminA, funilId: C.FunilRigido);
            Assert.Equal(proposta, (await DisponiveisAsync(admin, $"tipo=Proposta&negocioId={negocio}")).Single(m => m.Padrao).Id);
            Assert.Equal(documento, (await DisponiveisAsync(admin, $"tipo=Documento&negocioId={negocio}")).Single(m => m.Padrao).Id);

            // Sem escolher modelo, cada tipo recebe o padrão do funil do próprio tipo.
            var p = IdDe(await LerJsonAsync(await CriarPropostaAsync(admin, new { }, negocio)));
            var d = IdDe(await LerJsonAsync(await CriarPropostaAsync(admin, new { Tipo = "Documento" }, negocio)));
            Assert.Equal(proposta, (await LerPropostaAsync(p)).ModeloDocumentoId);
            Assert.Equal(documento, (await LerPropostaAsync(d)).ModeloDocumentoId);

            // Outro modelo do mesmo tipo no mesmo funil tira só o padrão daquele tipo.
            var outro = await ModeloAsync(admin, "Outro documento do funil", new { Tipo = "Documento", FunisPadrao = new[] { C.FunilRigido } });
            try
            {
                Assert.Empty((await LerModeloAsync(documento)).FunisPadrao);
                Assert.Equal([C.FunilRigido], (await LerModeloAsync(proposta)).FunisPadrao);
            }
            finally { await admin.DeleteAsync($"/odata/ModelosDocumento({outro})"); }
        }
        finally
        {
            foreach (var m in new[] { proposta, documento }) await admin.DeleteAsync($"/odata/ModelosDocumento({m})");
        }
    }

    [Fact]
    public async Task Servidor_recusa_modelo_de_outro_tipo()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var proposta = await ModeloAsync(admin, "Só proposta", new { });
        var documento = await ModeloAsync(admin, "Só documento", new { Tipo = "Documento" });
        try
        {
            var erro = await EsperarAsync(await CriarPropostaAsync(admin, new { ModeloDocumentoId = documento }), HttpStatusCode.UnprocessableEntity);
            Assert.Contains("modelo é de documento", erro);
            await EsperarAsync(await CriarPropostaAsync(admin, new { Tipo = "Documento", ModeloDocumentoId = proposta }), HttpStatusCode.UnprocessableEntity);
            var p = IdDe(await LerJsonAsync(await CriarPropostaAsync(admin, new { ModeloDocumentoId = proposta })));
            var d = IdDe(await LerJsonAsync(await CriarPropostaAsync(admin, new { Tipo = "Documento", ModeloDocumentoId = documento })));
            // Editar, pré-visualizar e gerar com modelo do outro tipo.
            await EsperarAsync(await PatchAsync(admin, $"/odata/Propostas({p})", new { ModeloDocumentoId = documento }), HttpStatusCode.UnprocessableEntity);
            await EsperarAsync(await PatchAsync(admin, $"/odata/Propostas({d})", new { ModeloDocumentoId = proposta }), HttpStatusCode.UnprocessableEntity);
            await EsperarAsync(await admin.PostAsync($"/odata/Propostas({p})/RenderizarDocumento", Json(new { modeloId = documento })), HttpStatusCode.UnprocessableEntity);
            await EsperarAsync(await admin.PostAsync($"/odata/Propostas({d})/GerarDocumento", Json(new { modeloId = proposta })), HttpStatusCode.UnprocessableEntity);
            // Cada um com o modelo do seu tipo continua gerando.
            await EsperarAsync(await admin.PostAsync($"/odata/Propostas({p})/GerarDocumento", Json(new { })), HttpStatusCode.OK);
            await EsperarAsync(await admin.PostAsync($"/odata/Propostas({d})/GerarDocumento", Json(new { })), HttpStatusCode.OK);
            Assert.Equal(documento, (await LerPropostaAsync(d)).ModeloDocumentoId);
            // A lista da proposta já criada segue o tipo dela.
            Assert.DoesNotContain(await DisponiveisAsync(admin, $"propostaId={d}"), m => m.Id == proposta);
            Assert.Contains(await DisponiveisAsync(admin, $"propostaId={d}"), m => m.Id == documento);
        }
        finally
        {
            foreach (var m in new[] { proposta, documento }) await admin.DeleteAsync($"/odata/ModelosDocumento({m})");
        }
    }

    [Fact]
    public async Task Formulario_do_modelo_aplica_os_obrigatorios_no_servidor()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var campo = IdDe(await CriarAsync(admin, "/odata/Campos", new { Nome = Unico("Escopo"), Tipo = "Texto", EntidadeAlvo = "Proposta", Visivel = true }));
        var formulario = await FormularioAsync(admin, "Proposta",
            new { NomeCampoFixo = "Observacoes", Rotulo = "Observações do contrato", Obrigatorio = true },
            new { CampoId = campo, Rotulo = "Escopo", Obrigatorio = true });
        var comForm = await ModeloAsync(admin, "Com formulário", new { FormularioId = formulario });
        var semForm = await ModeloAsync(admin, "Sem formulário", new { });
        try
        {
            Assert.Equal(formulario, (await DisponiveisAsync(admin, "tipo=Proposta")).Single(m => m.Id == comForm).FormularioId);
            Assert.Null((await DisponiveisAsync(admin, "tipo=Proposta")).Single(m => m.Id == semForm).FormularioId);

            // Sem o campo do sistema obrigatório: recusa, com o rótulo do formulário.
            var erro = await EsperarAsync(await CriarPropostaAsync(admin, new { ModeloDocumentoId = comForm }), HttpStatusCode.UnprocessableEntity);
            Assert.Contains("Observações do contrato", erro);
            await EsperarAsync(await CriarPropostaAsync(admin, new { ModeloDocumentoId = comForm, Observacoes = "   " }), HttpStatusCode.UnprocessableEntity);
            var p = IdDe(await LerJsonAsync(await CriarPropostaAsync(admin, new { ModeloDocumentoId = comForm, Observacoes = "Prazo de 12 meses" })));
            Assert.Equal(comForm, (await LerPropostaAsync(p)).ModeloDocumentoId);

            // Edição: apagar o obrigatório é recusado; mudar outro campo não.
            await EsperarAsync(await PatchAsync(admin, $"/odata/Propostas({p})", new { Observacoes = (string?)null }), HttpStatusCode.UnprocessableEntity);
            await EsperarAsync(await PatchAsync(admin, $"/odata/Propostas({p})", new { PrazoEntrega = "30 dias" }), HttpStatusCode.OK);
            Assert.Equal("Prazo de 12 meses", (await LerPropostaAsync(p)).Observacoes);

            // Campo personalizado obrigatório do formulário: não pode ficar vazio nem deixar de ser enviado.
            Task<HttpResponseMessage> Gravar(object valor) => admin.PutAsJsonAsync($"/api/valores-campo/Proposta/{p}", new { valores = new Dictionary<string, object?> { [campo.ToString()] = valor } });
            await EsperarAsync(await Gravar("Implantação"), HttpStatusCode.NoContent);
            await EsperarAsync(await Gravar(""), HttpStatusCode.UnprocessableEntity);
            var outroCampo = IdDe(await CriarAsync(admin, "/odata/Campos", new { Nome = Unico("Outro"), Tipo = "Texto", EntidadeAlvo = "Proposta", Visivel = true }));
            await EsperarAsync(await admin.PutAsJsonAsync($"/api/valores-campo/Proposta/{p}", new { valores = new Dictionary<string, object?> { [outroCampo.ToString()] = "x" } }), HttpStatusCode.NoContent); // escopo já está preenchido

            // Sem formulário no modelo, nada muda.
            var livre = IdDe(await LerJsonAsync(await CriarPropostaAsync(admin, new { ModeloDocumentoId = semForm })));
            await EsperarAsync(await PatchAsync(admin, $"/odata/Propostas({livre})", new { Observacoes = (string?)null }), HttpStatusCode.OK);
            await EsperarAsync(await Gravar2(admin, livre, campo, ""), HttpStatusCode.NoContent);

            // Trocar para o modelo com formulário exige os obrigatórios do formulário.
            await EsperarAsync(await PatchAsync(admin, $"/odata/Propostas({livre})", new { ModeloDocumentoId = comForm }), HttpStatusCode.UnprocessableEntity);
            await EsperarAsync(await PatchAsync(admin, $"/odata/Propostas({livre})", new { ModeloDocumentoId = comForm, Observacoes = "Ok" }), HttpStatusCode.OK);

            // Formulário em uso por modelo não some nem muda de entidade; o do modelo precisa ser de proposta.
            await EsperarAsync(await admin.DeleteAsync($"/odata/Formularios({formulario})"), HttpStatusCode.UnprocessableEntity);
            await EsperarAsync(await PatchAsync(admin, $"/odata/Formularios({formulario})", new { EntidadeAlvo = "Cliente" }), HttpStatusCode.UnprocessableEntity);
            var deCliente = await FormularioAsync(admin, "Cliente");
            await EsperarAsync(await PatchAsync(admin, $"/odata/ModelosDocumento({semForm})", new { FormularioId = deCliente }), HttpStatusCode.UnprocessableEntity);
            await EsperarAsync(await admin.DeleteAsync($"/odata/Formularios({deCliente})"), HttpStatusCode.NoContent);
            // Tirar o formulário do modelo: a proposta volta ao formulário padrão e os obrigatórios deixam de valer.
            await EsperarAsync(await PatchAsync(admin, $"/odata/ModelosDocumento({comForm})", new { FormularioId = (long?)null }), HttpStatusCode.OK);
            await EsperarAsync(await PatchAsync(admin, $"/odata/Propostas({p})", new { Observacoes = (string?)null }), HttpStatusCode.OK);
        }
        finally
        {
            foreach (var m in new[] { comForm, semForm }) await admin.DeleteAsync($"/odata/ModelosDocumento({m})");
            await admin.DeleteAsync($"/odata/Formularios({formulario})");
        }
    }
    private static Task<HttpResponseMessage> Gravar2(HttpClient http, long proposta, long campo, object valor)
        => http.PutAsJsonAsync($"/api/valores-campo/Proposta/{proposta}", new { valores = new Dictionary<string, object?> { [campo.ToString()] = valor } });

    [Fact]
    public async Task Migracao_define_o_tipo_dos_modelos_existentes_pelo_uso()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var soDocumento = await ModeloAsync(admin, "Só documentos", new { });
        var misto = await ModeloAsync(admin, "Misto", new { });
        var semUso = await ModeloAsync(admin, "Sem uso", new { });
        var soProposta = await ModeloAsync(admin, "Só propostas", new { });
        try
        {
            // Os usos são gravados direto no banco, como existiam antes de o modelo ter tipo.
            await Api.NoBancoAsync(C.EmpresaA, async db =>
            {
                Proposta Nova(TipoProposta tipo, long modelo) => new()
                {
                    EmpresaId = C.EmpresaA, Titulo = Unico("Uso"), ClienteId = C.ClienteA, Tipo = tipo, ModeloDocumentoId = modelo, Revisao = 1, UltimaRevisao = true,
                };
                db.Propostas.AddRange(Nova(TipoProposta.Documento, soDocumento), Nova(TipoProposta.Documento, misto), Nova(TipoProposta.Proposta, misto), Nova(TipoProposta.Proposta, soProposta));
                await db.SaveChangesAsync();
            });
            var ids = new[] { soDocumento, misto, semUso, soProposta };
            await Api.NoBancoAsync(C.EmpresaA, db => db.Database.ExecuteSqlRawAsync(
                ModelosPorTipoEFormulario.SqlTipoPeloUso + " AND m.\"Id\" = ANY({0})", (object)ids));
            Assert.Equal(TipoProposta.Documento, (await LerModeloAsync(soDocumento)).Tipo);
            Assert.Equal(TipoProposta.Proposta, (await LerModeloAsync(misto)).Tipo);
            Assert.Equal(TipoProposta.Proposta, (await LerModeloAsync(semUso)).Tipo);
            Assert.Equal(TipoProposta.Proposta, (await LerModeloAsync(soProposta)).Tipo);
        }
        finally
        {
            foreach (var m in new[] { soDocumento, misto, semUso, soProposta }) await admin.DeleteAsync($"/odata/ModelosDocumento({m})");
        }
    }
}
