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
        await ExigirRegistroAsync(entidade, registroId, ct);
        var valores = await db.ValoresCampo.AsNoTracking()
            .Include(v => v.Campo)
            .Where(v => v.EntidadeAlvo == entidade && v.RegistroId == registroId)
            .ToListAsync(ct);
        // Campo com "visível para" restrito não sai para quem não está na lista.
        var quem = db.QuemAcessaAtual;
        valores = valores.Where(v => PermissoesCampo.PodeVer(v.Campo, quem)).ToList();
        var resultado = valores.ToDictionary(v => v.CampoId, v => ConversorValorCampo.Ler(v, v.Campo.Tipo));

        // Referência volta como { id, nome } para a tela mostrar o nome sem outra consulta.
        foreach (var grupo in valores.Where(v => v.Campo.Tipo == TipoCampo.Referencia && v.Campo.EntidadeReferencia is not null && v.ReferenciaValorId is not null)
                     .GroupBy(v => v.Campo.EntidadeReferencia!.Value))
        {
            var nomes = await ReferenciasCampo.NomesAsync(db, grupo.Key, grupo.Select(v => v.ReferenciaValorId!.Value).Distinct().ToList(), ct);
            foreach (var v in grupo)
                resultado[v.CampoId] = new ReferenciaValor(v.ReferenciaValorId!.Value, nomes.GetValueOrDefault(v.ReferenciaValorId.Value, $"#{v.ReferenciaValorId}"));
        }
        return resultado;
    }

    public sealed record ReferenciaValor(long Id, string Nome);

    public async Task SalvarAsync(EntidadeAlvo entidade, long registroId, IReadOnlyDictionary<long, JsonElement> valores, CancellationToken ct = default)
    {
        await ExigirRegistroAsync(entidade, registroId, ct);
        if (entidade == EntidadeAlvo.Proposta) await Propostas.RevisoesProposta.ExigirUltimaAsync(db, registroId, ct);
        if (valores.Count == 0) return;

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

        foreach (var (campoId, valor) in valores)
        {
            if (!campos.TryGetValue(campoId, out var campo))
                throw new RegraNegocioException($"Campo {campoId} não encontrado.");
            if (campo.EntidadeAlvo != entidade)
                throw new RegraNegocioException($"O campo \"{campo.Nome}\" não pertence a esta entidade.");
            if (campo.Nativo)
                throw new RegraNegocioException($"O campo \"{campo.Nome}\" é nativo e é gravado junto com o cadastro.");
            // Campo calculado: o valor vem da fórmula (recalculada ao salvar); o que veio da tela é ignorado.
            if (!string.IsNullOrWhiteSpace(campo.Formula) && Infrastructure.Formulas.RecalculadorFormulas.TipoAceitaFormula(campo.Tipo))
                continue;

            existentes.TryGetValue(campoId, out var vc);
            estados.TryGetValue(campo.Chave, out var estado);
            estadosAntes.TryGetValue(campo.Chave, out var estadoAntes);
            if (!PermissoesCampo.PodeVer(campo, quem))
                throw new AcessoNegadoException($"Você não tem acesso ao campo \"{campo.Nome}\".");
            if (!PermissoesCampo.PodeEditar(campo, quem) && !MesmoValor(vc, campo, valor))
                throw new AcessoNegadoException($"Você não pode editar o campo \"{campo.Nome}\".");
            if (estadoAntes is { Bloqueado: true } && !MesmoValor(vc, campo, valor))
                throw new RegraNegocioException($"O campo \"{campo.Nome}\" está bloqueado para edição neste registro.");
            var obrigatorio = estado?.Obrigatorio ?? false;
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
            ConversorValorCampo.Aplicar(vc, campo, valor, campo.Opcoes);
            await UnicidadeCampo.ExigirAsync(db, campo, vc, registroId, ct);
            if (campo.Tipo == TipoCampo.Referencia)
            {
                if (campo.EntidadeReferencia is not { } alvo)
                    throw new RegraNegocioException($"O campo \"{campo.Nome}\" não tem o cadastro de referência configurado.");
                if (!await ReferenciasCampo.ExisteAsync(db, alvo, vc.ReferenciaValorId!.Value, ct))
                    throw new RegraNegocioException($"O registro escolhido no campo \"{campo.Nome}\" não existe.");
            }
            vc.Ativo = true;
            vc.AtualizadoEm = DateTime.UtcNow;
        }

        // Obrigatório que a tela não enviou e o registro ainda não tem (ex.: campo criado depois do registro).
        var faltandoIds = estados.Values
            .Where(e => e.Obrigatorio && !valores.ContainsKey(e.CampoId) && !(existentes.TryGetValue(e.CampoId, out var atual) && atual.Ativo))
            .Select(e => e.CampoId).ToList();
        if (faltandoIds.Count > 0)
        {
            var nome = await db.Campos.AsNoTracking().Where(c => faltandoIds.Contains(c.Id) && !c.Nativo && c.Formula == null)
                .OrderBy(c => c.Ordem).ThenBy(c => c.Id).Select(c => c.Nome).FirstOrDefaultAsync(ct);
            if (nome is not null) throw new RegraNegocioException($"Preencha o campo \"{nome}\".");
        }

        await db.SaveChangesAsync(ct);
    }

    /// <summary>O valor enviado é o que já está gravado? (campo bloqueado aceita reenvio sem mudança)</summary>
    private static bool MesmoValor(ValorCampo? vc, Campo campo, JsonElement valor)
    {
        var atual = vc is { Ativo: true } ? ConversorValorCampo.Ler(vc, campo.Tipo) : null;
        if (atual is long[] { Length: 0 }) atual = null;
        if (ConversorValorCampo.EhVazio(valor)) return atual is null or "";
        if (atual is null) return false;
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
    private async Task ExigirRegistroAsync(EntidadeAlvo entidade, long id, CancellationToken ct)
    {
        var existe = entidade switch
        {
            EntidadeAlvo.Cliente => await db.Clientes.AnyAsync(x => x.Id == id, ct),
            EntidadeAlvo.Negocio => await db.Negocios.AnyAsync(x => x.Id == id, ct),
            EntidadeAlvo.PessoaContato => await db.PessoasContato.AnyAsync(x => x.Id == id, ct),
            EntidadeAlvo.Produto => await db.Produtos.AnyAsync(x => x.Id == id, ct),
            EntidadeAlvo.Proposta => await db.Propostas.AnyAsync(x => x.Id == id, ct),
            EntidadeAlvo.Atividade => await db.Atividades.AnyAsync(x => x.Id == id, ct),
            _ => throw new RegraNegocioException("Campos personalizados não estão disponíveis para esta entidade.")
        };
        if (!existe) throw new KeyNotFoundException($"{entidade} {id} não encontrado.");
    }
}
