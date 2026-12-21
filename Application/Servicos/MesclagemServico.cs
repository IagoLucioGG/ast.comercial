using System.Globalization;
using System.Reflection;
using System.Text.Json;
using AST.Comercial.Application.Campos;
using AST.Comercial.Application.Dtos;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Application.Mesclagem;
using AST.Comercial.Application.Negocios;
using AST.Comercial.Domain.Autorizacao;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Servicos;

/// <summary>
/// Mesclagem de dois registros (cliente, contato ou negócio): o que fica recebe os valores escolhidos e todos os
/// vínculos do que sai; o que sai é inativado (exclusão lógica, como no resto do sistema). Tudo numa transação.
/// </summary>
public class MesclagemServico(AppDbContext db, IPermissaoServico permissoes, IFilaAutomacaoPublicador publicador, IFluxoAprovacaoServico fluxos)
    : IMesclagemServico
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");
    private const string Mantem = "mantem";
    private const string Remove = "remove";
    private const string PrefixoCampo = "campo:";

    private long Empresa => db.EmpresaIdAtual;

    // ------------------------------------------------------------------ comparar

    public async Task<ComparacaoMesclagemDto> CompararAsync(EntidadeAlvo tipo, long mantemId, long removeId, CancellationToken ct = default)
    {
        ValidarTipo(tipo);
        if (mantemId == removeId) throw new RegraNegocioException("Escolha dois registros diferentes para mesclar.");
        await ExigirPermissaoAsync(tipo, ct);
        var (mantem, remove) = await CarregarParAsync(tipo, mantemId, removeId, ct);
        await ValidarParAsync(tipo, mantem, remove, ct);

        var campos = new List<CampoMesclagemDto>();
        var definidos = CamposSistemaMesclagem.De(tipo);
        var nomes = await NomesDeReferenciasAsync(definidos, [mantem, remove], ct);
        foreach (var d in definidos)
        {
            var vm = Ler(mantem, d);
            var vr = Ler(remove, d);
            var sm = Formatar(vm, d, nomes);
            var sr = Formatar(vr, d, nomes);
            campos.Add(new CampoMesclagemDto(d.Propriedade, d.Rotulo, "Sistema", sm, sr, !Equals(Normalizar(vm), Normalizar(vr)),
                sm is null && sr is not null ? Remove : Mantem));
        }

        var personalizados = await CamposPersonalizadosAsync(tipo, ct);
        var valores = await ValoresAtivosAsync(tipo, [mantemId, removeId], ct);
        var nomesRef = await NomesDeReferenciaPersonalizadaAsync(personalizados, valores, ct);
        foreach (var c in personalizados)
        {
            var sm = ExibirPersonalizado(c, valores.FirstOrDefault(v => v.CampoId == c.Id && v.RegistroId == mantemId), nomesRef);
            var sr = ExibirPersonalizado(c, valores.FirstOrDefault(v => v.CampoId == c.Id && v.RegistroId == removeId), nomesRef);
            campos.Add(new CampoMesclagemDto($"{PrefixoCampo}{c.Id}", c.Nome, "Personalizado", sm, sr, sm != sr,
                sm is null && sr is not null ? Remove : Mantem));
        }

        var vinculos = await ContarVinculosAsync(tipo, removeId, ct);
        return new ComparacaoMesclagemDto(tipo.ToString(), ResumoDe(tipo, mantem), ResumoDe(tipo, remove), campos, vinculos);
    }

    // ------------------------------------------------------------------ mesclar

    public async Task<ResultadoMesclagemDto> MesclarAsync(EntidadeAlvo tipo, MesclarRequest pedido, CancellationToken ct = default)
    {
        ValidarTipo(tipo);
        if (pedido.MantemId == pedido.RemoveId) throw new RegraNegocioException("Escolha dois registros diferentes para mesclar.");
        await ExigirPermissaoAsync(tipo, ct);
        var (mantem, remove) = await CarregarParAsync(tipo, pedido.MantemId, pedido.RemoveId, ct);
        await ValidarParAsync(tipo, mantem, remove, ct);

        var escolhas = await ValidarEscolhasAsync(tipo, pedido.Escolhas, ct);
        var (mid, rid) = (pedido.MantemId, pedido.RemoveId);
        var tituloRemove = ResumoDe(tipo, remove).Titulo;
        var responsavelFinal = ResponsavelFinal(tipo, mantem, remove, escolhas);
        var responsaveisOriginais = tipo == EntidadeAlvo.PessoaContato ? default : (Ler(mantem, "ResponsavelId") as long?, Ler(remove, "ResponsavelId") as long?);
        var assinaturaAntes = mantem is Negocio nAntes ? (nAntes.Valor, nAntes.ClienteId, nAntes.ResponsavelId, nAntes.FunilId, nAntes.MoedaId) : default;

        // Valores personalizados lidos antes de qualquer alteração (os do registro que sai são inativados no meio do caminho).
        var valoresRemove = await ValoresDoRegistroAsync(tipo, rid, ct);
        var valoresMantem = await ValoresDoRegistroAsync(tipo, mid, ct);
        var vinculos = await ContarVinculosAsync(tipo, rid, ct);

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        // 1. Exige poder editar os dois: o AppDbContext confere o escopo de edição de cada registro alterado.
        db.Entry((object)mantem).Property(nameof(EntidadeBase.AtualizadoEm)).IsModified = true;
        db.Entry((object)remove).Property(nameof(EntidadeBase.AtualizadoEm)).IsModified = true;
        await db.SaveChangesAsync(ct);

        // 2. Vínculos: tudo que apontava para o que sai passa a apontar para o que fica.
        await MoverVinculosAsync(tipo, mantem, remove, responsaveisOriginais, responsavelFinal, ct);

        // 3. O que sai é inativado (exclusão lógica). A chave externa dele fica guardada para não recriar o registro.
        remove.Ativo = false;
        await GuardarChaveExternaAsync(tipo, mantem, remove, ct);
        await db.ValoresCampo.IgnoreQueryFilters()
            .Where(v => v.EmpresaId == Empresa && v.EntidadeAlvo == tipo && v.RegistroId == rid && v.Ativo)
            .ExecuteUpdateAsync(s => s.SetProperty(v => v.Ativo, false), ct);
        await db.SaveChangesAsync(ct);

        // 4. Valores escolhidos (campos do sistema e personalizados) vão para o que fica.
        var tomadosDoRemove = await AplicarEscolhasAsync(tipo, mantem, remove, escolhas, valoresMantem, valoresRemove, ct);
        await db.SaveChangesAsync(ct);

        if (mantem is Negocio nDepois
            && (nDepois.Valor, nDepois.ClienteId, nDepois.ResponsavelId, nDepois.FunilId, nDepois.MoedaId) != assinaturaAntes)
            await fluxos.ReabrirAprovacaoNegocioAsync(nDepois.Id, ct);

        // 5. Histórico.
        RegistrarHistorico(tipo, mid, rid, tituloRemove, tomadosDoRemove, vinculos);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        var nome = tipo.ToString();
        await publicador.PublicarEventoAsync(new EventoAutomacao
        {
            EmpresaId = Empresa, RegistroId = mid, EntidadeAlvo = nome, Gatilho = "Editado", DisparadoPor = db.UsuarioAtual,
        }, ct);
        await publicador.PublicarEventoAsync(new EventoAutomacao
        {
            EmpresaId = Empresa, RegistroId = rid, EntidadeAlvo = nome, Gatilho = "Removido", DisparadoPor = db.UsuarioAtual,
        }, ct);

        return new ResultadoMesclagemDto(mid, rid, vinculos);
    }

    // ------------------------------------------------------------------ duplicados

    public async Task<PaginaDuplicadosDto> ListarDuplicadosAsync(EntidadeAlvo tipo, string? criterio, int pagina, int tamanho, CancellationToken ct = default)
    {
        ValidarTipo(tipo);
        if (tipo == EntidadeAlvo.Negocio) throw new RegraNegocioException("A varredura de duplicados existe para clientes e contatos.");
        await ExigirPermissaoAsync(tipo, ct);
        return await new VarreduraDuplicados(db).ListarAsync(tipo, criterio, pagina, tamanho, ct);
    }

    // ------------------------------------------------------------------ validações

    private static void ValidarTipo(EntidadeAlvo tipo)
    {
        if (tipo is not (EntidadeAlvo.Cliente or EntidadeAlvo.PessoaContato or EntidadeAlvo.Negocio))
            throw new RegraNegocioException("Só é possível mesclar clientes, contatos e negócios.");
    }

    private static string ChaveCatalogo(EntidadeAlvo tipo) => tipo switch
    {
        EntidadeAlvo.Cliente => CatalogoEntidades.Cliente,
        EntidadeAlvo.PessoaContato => CatalogoEntidades.PessoaContato,
        _ => CatalogoEntidades.Negocio,
    };

    private static string Plural(EntidadeAlvo tipo) => tipo switch
    {
        EntidadeAlvo.Cliente => "clientes",
        EntidadeAlvo.PessoaContato => "contatos",
        _ => "negócios",
    };

    /// <summary>Perfil precisa da permissão "Mesclar" (e de editar) na entidade. Administrador e serviços sem usuário passam.</summary>
    private async Task ExigirPermissaoAsync(EntidadeAlvo tipo, CancellationToken ct)
    {
        if (db.PerfilAtual is not { } perfil || perfil == PerfilUsuario.Administrador) return;
        var permitido = false;
        if (db.PerfilAcessoIdAtual is { } perfilId)
        {
            var matriz = await permissoes.ObterMatrizAsync(Empresa, perfilId, ct);
            permitido = matriz.TryGetValue(ChaveCatalogo(tipo), out var p) && p.Ver && p.Editar && p.Mesclar;
        }
        if (!permitido) throw new AcessoNegadoException($"Seu perfil não pode mesclar {Plural(tipo)}.");
    }

    /// <summary>Os dois registros precisam existir e estar visíveis para o usuário (filtros globais de empresa e escopo).</summary>
    private async Task<(EntidadeBase Mantem, EntidadeBase Remove)> CarregarParAsync(EntidadeAlvo tipo, long mantemId, long removeId, CancellationToken ct)
        => (await CarregarAsync(tipo, mantemId, ct), await CarregarAsync(tipo, removeId, ct));

    private async Task<EntidadeBase> CarregarAsync(EntidadeAlvo tipo, long id, CancellationToken ct)
    {
        EntidadeBase? e = tipo switch
        {
            EntidadeAlvo.Cliente => await db.Clientes.FirstOrDefaultAsync(c => c.Id == id, ct),
            EntidadeAlvo.PessoaContato => await db.PessoasContato.FirstOrDefaultAsync(c => c.Id == id, ct),
            _ => await db.Negocios.FirstOrDefaultAsync(c => c.Id == id, ct),
        };
        return e ?? throw new KeyNotFoundException($"Registro {id} não encontrado.");
    }

    private async Task ValidarParAsync(EntidadeAlvo tipo, EntidadeBase mantem, EntidadeBase remove, CancellationToken ct)
    {
        if (tipo == EntidadeAlvo.PessoaContato && ((PessoaContato)mantem).ClienteId != ((PessoaContato)remove).ClienteId)
            throw new RegraNegocioException("Só é possível mesclar contatos do mesmo cliente. Mescle os clientes antes.");

        if (tipo == EntidadeAlvo.Negocio)
        {
            var (a, b) = ((Negocio)mantem, (Negocio)remove);
            if (a.FunilId != b.FunilId)
                throw new RegraNegocioException("Negócios de funis diferentes não podem ser mesclados.");
            var funil = await db.Funis.AsNoTracking().FirstOrDefaultAsync(f => f.Id == a.FunilId, ct);
            if (funil is not null && !funil.PodeMesclarNegocios)
                throw new RegraNegocioException($"O funil \"{funil.Nome}\" não permite mesclar negócios.");
        }
    }

    /// <summary>Chaves conhecidas, valores "mantem"/"remove" e, nos personalizados, campo do tipo e da entidade certos.</summary>
    private async Task<Dictionary<string, string>> ValidarEscolhasAsync(EntidadeAlvo tipo, Dictionary<string, string>? bruto, CancellationToken ct)
    {
        var resultado = new Dictionary<string, string>();
        if (bruto is null || bruto.Count == 0) return resultado;

        var sistema = CamposSistemaMesclagem.De(tipo).Select(c => c.Propriedade).ToHashSet();
        var personalizados = (await CamposPersonalizadosAsync(tipo, ct)).Select(c => $"{PrefixoCampo}{c.Id}").ToHashSet();
        foreach (var (chave, valor) in bruto)
        {
            var v = (valor ?? "").Trim().ToLowerInvariant();
            if (v is not (Mantem or Remove)) throw new RegraNegocioException($"Escolha inválida para \"{chave}\": use \"mantem\" ou \"remove\".");
            if (!sistema.Contains(chave) && !personalizados.Contains(chave)) throw new RegraNegocioException($"Campo desconhecido na mesclagem: \"{chave}\".");
            resultado[chave] = v;
        }
        return resultado;
    }

    // ------------------------------------------------------------------ campos do sistema

    private static PropertyInfo Propriedade(object e, string nome) => e.GetType().GetProperty(nome)!;

    private static object? Ler(object e, string nome) => Propriedade(e, nome).GetValue(e);

    private static object? Ler(object e, CampoSistemaMesclagem d) => Ler(e, d.Propriedade);

    private static object? Normalizar(object? v) => v is string s ? (s.Trim().Length == 0 ? null : s.Trim()) : v;

    private static string? Formatar(object? bruto, CampoSistemaMesclagem d, Dictionary<string, Dictionary<long, string>> nomes)
    {
        var v = Normalizar(bruto);
        return v switch
        {
            null => null,
            bool b => b ? "Sim" : "Não",
            decimal m => m.ToString("N2", PtBr),
            DateTime dt => dt.ToString("dd/MM/yyyy", PtBr),
            long id when d.Referencia is not null => nomes.GetValueOrDefault(d.Referencia)?.GetValueOrDefault(id) ?? $"#{id}",
            _ => Convert.ToString(v, PtBr),
        };
    }

    /// <summary>Nomes dos registros apontados pelas chaves estrangeiras exibidas (uma consulta por cadastro).</summary>
    private async Task<Dictionary<string, Dictionary<long, string>>> NomesDeReferenciasAsync(
        IReadOnlyList<CampoSistemaMesclagem> definidos, EntidadeBase[] registros, CancellationToken ct)
    {
        var idsPorCadastro = new Dictionary<string, HashSet<long>>();
        foreach (var d in definidos.Where(x => x.Referencia is not null))
            foreach (var r in registros)
                if (Ler(r, d) is long id)
                {
                    if (!idsPorCadastro.TryGetValue(d.Referencia!, out var set)) idsPorCadastro[d.Referencia!] = set = new HashSet<long>();
                    set.Add(id);
                }

        var resultado = new Dictionary<string, Dictionary<long, string>>();
        foreach (var (cadastro, ids) in idsPorCadastro)
        {
            var lista = ids.ToList();
            resultado[cadastro] = cadastro switch
            {
                "StatusCliente" => await db.StatusClientes.IgnoreQueryFilters().Where(x => x.EmpresaId == Empresa && lista.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Nome, ct),
                "Origem" => await db.OrigensContato.IgnoreQueryFilters().Where(x => x.EmpresaId == Empresa && lista.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Nome, ct),
                "Ramo" => await db.RamosAtividade.IgnoreQueryFilters().Where(x => x.EmpresaId == Empresa && lista.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Nome, ct),
                "Porte" => await db.PortesEmpresa.IgnoreQueryFilters().Where(x => x.EmpresaId == Empresa && lista.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Nome, ct),
                "Usuario" => await db.Usuarios.IgnoreQueryFilters().Where(x => x.EmpresaId == Empresa && lista.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Nome, ct),
                "Cliente" => await db.Clientes.IgnoreQueryFilters().Where(x => x.EmpresaId == Empresa && lista.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Nome, ct),
                "PessoaContato" => await db.PessoasContato.IgnoreQueryFilters().Where(x => x.EmpresaId == Empresa && lista.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Nome, ct),
                "Moeda" => await db.Moedas.IgnoreQueryFilters().Where(x => lista.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Codigo, ct),
                _ => [],
            };
        }
        return resultado;
    }

    private static RegistroMesclagemDto ResumoDe(EntidadeAlvo tipo, EntidadeBase e) => e switch
    {
        Cliente c => new(c.Id, c.Nome, c.Documento ?? c.Email),
        PessoaContato p => new(p.Id, p.Nome, p.Email ?? p.Telefone),
        Negocio n => new(n.Id, n.Titulo, n.Valor is { } v ? v.ToString("N2", PtBr) : null),
        _ => new(e.Id, $"#{e.Id}", null),
    };

    /// <summary>Responsável que o registro terá depois da mesclagem (só Cliente e Negócio têm responsável).</summary>
    private static long? ResponsavelFinal(EntidadeAlvo tipo, EntidadeBase mantem, EntidadeBase remove, Dictionary<string, string> escolhas)
    {
        if (tipo == EntidadeAlvo.PessoaContato) return null;
        var origem = escolhas.GetValueOrDefault("ResponsavelId") == Remove ? remove : mantem;
        return Ler(origem, "ResponsavelId") as long?;
    }

    // ------------------------------------------------------------------ campos personalizados

    /// <summary>Campos personalizados que o usuário pode ver e que não são calculados por fórmula.</summary>
    private async Task<List<Campo>> CamposPersonalizadosAsync(EntidadeAlvo tipo, CancellationToken ct)
    {
        var campos = await db.Campos.AsNoTracking()
            .Where(c => c.EntidadeAlvo == tipo && !c.Nativo)
            .OrderBy(c => c.Ordem).ThenBy(c => c.Id).ToListAsync(ct);
        var quem = db.QuemAcessaAtual;
        return campos.Where(c => PermissoesCampo.PodeVer(c, quem)
            && !(!string.IsNullOrWhiteSpace(c.Formula) && Infrastructure.Formulas.RecalculadorFormulas.TipoAceitaFormula(c.Tipo))).ToList();
    }

    private Task<List<ValorCampo>> ValoresAtivosAsync(EntidadeAlvo tipo, List<long> registros, CancellationToken ct)
        => db.ValoresCampo.IgnoreQueryFilters().AsNoTracking()
            .Where(v => v.EmpresaId == Empresa && v.EntidadeAlvo == tipo && registros.Contains(v.RegistroId) && v.Ativo)
            .ToListAsync(ct);

    /// <summary>Todos os valores do registro (inclusive inativos), para o índice único (campo, registro, entidade).</summary>
    private Task<List<ValorCampo>> ValoresDoRegistroAsync(EntidadeAlvo tipo, long registroId, CancellationToken ct)
        => db.ValoresCampo.IgnoreQueryFilters()
            .Where(v => v.EmpresaId == Empresa && v.EntidadeAlvo == tipo && v.RegistroId == registroId)
            .ToListAsync(ct);

    private async Task<Dictionary<(EntidadeAlvo, long), string>> NomesDeReferenciaPersonalizadaAsync(
        List<Campo> campos, List<ValorCampo> valores, CancellationToken ct)
    {
        var resultado = new Dictionary<(EntidadeAlvo, long), string>();
        var referencias = campos.Where(c => c.Tipo == TipoCampo.Referencia && c.EntidadeReferencia is not null).ToDictionary(c => c.Id, c => c.EntidadeReferencia!.Value);
        foreach (var grupo in valores.Where(v => v.ReferenciaValorId is not null && referencias.ContainsKey(v.CampoId)).GroupBy(v => referencias[v.CampoId]))
        {
            var nomes = await ReferenciasCampo.NomesAsync(db, grupo.Key, grupo.Select(v => v.ReferenciaValorId!.Value).Distinct().ToList(), ct);
            foreach (var (id, nome) in nomes) resultado[(grupo.Key, id)] = nome;
        }
        return resultado;
    }

    private static string ConversorDuracao(int minutos) => DuracaoCampo.Formatar(minutos);

    private static string? ExibirPersonalizado(Campo c, ValorCampo? v, Dictionary<(EntidadeAlvo, long), string> nomesRef)
    {
        if (v is null) return null;
        string? texto = c.Tipo switch
        {
            TipoCampo.TextoLongo or TipoCampo.Html => v.ValorTextoGrande,
            TipoCampo.Numero => v.ValorInteiro?.ToString(PtBr),
            TipoCampo.Duracao => v.ValorInteiro is { } minutos ? ConversorDuracao(minutos) : null,
            TipoCampo.Consentimento => v.ValorBooleano is { } aceito ? (aceito ? "Aceito" : "Revogado") : null,
            TipoCampo.Assinatura => v.ValorDataHora?.ToString("dd/MM/yyyy HH:mm", PtBr),
            TipoCampo.Decimal or TipoCampo.Moeda or TipoCampo.Percentagem => v.ValorDecimal?.ToString("N2", PtBr),
            TipoCampo.Data or TipoCampo.DataRelativa => v.ValorDataHora?.ToString("dd/MM/yyyy", PtBr),
            TipoCampo.DataHora => v.ValorDataHora?.ToString("dd/MM/yyyy HH:mm", PtBr),
            TipoCampo.Booleano => v.ValorBooleano is { } b ? (b ? "Sim" : "Não") : null,
            TipoCampo.Lista => v.OpcaoValorNome,
            TipoCampo.MultiLista => string.Join(", ", ConversorValorCampo.LerRotulos(v)),
            TipoCampo.Referencia => v.ReferenciaValorId is { } id && c.EntidadeReferencia is { } alvo
                ? nomesRef.GetValueOrDefault((alvo, id), $"#{id}") : null,
            _ => v.ValorTexto,
        };
        return string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();
    }

    private static void CopiarValor(ValorCampo origem, ValorCampo destino)
    {
        destino.ValorTexto = origem.ValorTexto;
        destino.ValorTextoGrande = origem.ValorTextoGrande;
        destino.ValorInteiro = origem.ValorInteiro;
        destino.ValorDecimal = origem.ValorDecimal;
        destino.ValorDataHora = origem.ValorDataHora;
        destino.ValorBooleano = origem.ValorBooleano;
        destino.OpcaoValorId = origem.OpcaoValorId;
        destino.OpcaoValorNome = origem.OpcaoValorNome;
        destino.OpcoesValorIds = [.. origem.OpcoesValorIds];
        destino.ReferenciaValorId = origem.ReferenciaValorId;
        destino.UsuarioValorId = origem.UsuarioValorId;
        destino.UsuarioValorNome = origem.UsuarioValorNome;
        destino.UsuarioValorAvatarUrl = origem.UsuarioValorAvatarUrl;
        destino.ProdutoValorId = origem.ProdutoValorId;
        destino.ProdutoValorNome = origem.ProdutoValorNome;
        destino.ClienteValorId = origem.ClienteValorId;
        destino.ClienteValorNome = origem.ClienteValorNome;
        destino.ClienteValorDocumento = origem.ClienteValorDocumento;
        destino.MoedaValorId = origem.MoedaValorId;
        destino.AnexoValorId = origem.AnexoValorId;
        destino.AnexoValorNome = origem.AnexoValorNome;
    }

    // ------------------------------------------------------------------ aplicar valores escolhidos

    /// <summary>Aplica o que veio do registro que sai; devolve os rótulos dos campos tomados dele (para o histórico).</summary>
    private async Task<List<string>> AplicarEscolhasAsync(
        EntidadeAlvo tipo, EntidadeBase mantem, EntidadeBase remove, Dictionary<string, string> escolhas,
        List<ValorCampo> valoresMantem, List<ValorCampo> valoresRemove, CancellationToken ct)
    {
        var tomados = new List<string>();

        foreach (var d in CamposSistemaMesclagem.De(tipo))
        {
            if (escolhas.GetValueOrDefault(d.Propriedade) != Remove) continue;
            Propriedade(mantem, d.Propriedade).SetValue(mantem, Ler(remove, d));
            tomados.Add(d.Rotulo);
        }

        if (tipo == EntidadeAlvo.Cliente && escolhas.GetValueOrDefault("Documento") == Remove)
        {
            var variantes = DocumentoFiscal.Variantes(((Cliente)mantem).Documento);
            if (variantes.Count > 0)
            {
                var outro = await db.Clientes.AsNoTracking()
                    .Where(c => c.Id != mantem.Id && c.Id != remove.Id && c.Documento != null && variantes.Contains(c.Documento))
                    .Select(c => new { c.Id, c.Nome }).FirstOrDefaultAsync(ct);
                if (outro is not null)
                    throw new RegraNegocioException($"Já existe o cliente \"{outro.Nome}\" (nº {outro.Id}) com este CNPJ/CPF.");
            }
        }

        if (tipo == EntidadeAlvo.Negocio && (escolhas.GetValueOrDefault("ClienteId") == Remove || escolhas.GetValueOrDefault("PessoaContatoId") == Remove))
        {
            var n = (Negocio)mantem;
            if (n.PessoaContatoId is { } contatoId
                && !await db.PessoasContato.AnyAsync(p => p.Id == contatoId && p.ClienteId == n.ClienteId, ct))
                throw new RegraNegocioException("O contato principal escolhido não pertence ao cliente escolhido.");
        }

        var campos = (await CamposPersonalizadosAsync(tipo, ct)).ToDictionary(c => c.Id);
        var quem = db.QuemAcessaAtual;
        foreach (var (chave, escolha) in escolhas.Where(e => e.Key.StartsWith(PrefixoCampo) && e.Value == Remove))
        {
            var campoId = long.Parse(chave[PrefixoCampo.Length..], CultureInfo.InvariantCulture);
            var campo = campos[campoId];
            var origem = valoresRemove.FirstOrDefault(v => v.CampoId == campoId && v.Ativo);
            var destino = valoresMantem.FirstOrDefault(v => v.CampoId == campoId);
            if (origem is null && destino is not { Ativo: true }) continue;
            if (!PermissoesCampo.PodeEditar(campo, quem))
                throw new AcessoNegadoException($"Você não pode editar o campo \"{campo.Nome}\".");

            tomados.Add(campo.Nome);
            if (origem is null)
            {
                // O valor escolhido é "vazio": limpa o campo no registro que fica.
                ConversorValorCampo.Limpar(destino!);
                destino!.Ativo = false;
                destino.AtualizadoEm = DateTime.UtcNow;
                continue;
            }

            if (destino is null)
            {
                destino = new ValorCampo { EmpresaId = Empresa, CampoId = campoId, CampoChave = campo.Chave, RegistroId = mantem.Id, EntidadeAlvo = tipo };
                db.ValoresCampo.Add(destino);
                valoresMantem.Add(destino);
            }
            CopiarValor(origem, destino);
            // O histórico de aceites e revogações acompanha o valor de consentimento escolhido.
            if (campo.Tipo == TipoCampo.Consentimento)
                foreach (var evento in await db.ConsentimentosCampo.Where(e => e.CampoId == campoId && e.EntidadeAlvo == tipo && e.RegistroId == remove.Id).ToListAsync(ct))
                    evento.RegistroId = mantem.Id;
            destino.Ativo = true;
            destino.AtualizadoEm = DateTime.UtcNow;
            await UnicidadeCampo.ExigirAsync(db, campo, destino, mantem.Id, ct);
        }
        return tomados;
    }

    // ------------------------------------------------------------------ vínculos

    private IQueryable<T> Todos<T>(DbSet<T> set) where T : EntidadeBase
        => set.IgnoreQueryFilters().Where(x => x.EmpresaId == Empresa);

    /// <summary>Quantos registros ativos apontam para o registro que sai, por tipo de vínculo (só os que existem).</summary>
    private async Task<List<VinculoMesclagemDto>> ContarVinculosAsync(EntidadeAlvo tipo, long rid, CancellationToken ct)
    {
        var lista = new List<VinculoMesclagemDto>();
        async Task Somar(string rotulo, IQueryable<int> consulta)
        {
            var n = await consulta.CountAsync(ct);
            if (n > 0) lista.Add(new VinculoMesclagemDto(rotulo, n));
        }

        if (tipo == EntidadeAlvo.Cliente)
        {
            await Somar("Contatos", Todos(db.PessoasContato).Where(x => x.Ativo && x.ClienteId == rid).Select(x => 1));
            await Somar("Negócios", Todos(db.Negocios).Where(x => x.Ativo && x.ClienteId == rid).Select(x => 1));
            await Somar("Atividades", Todos(db.Atividades).Where(x => x.Ativo && x.ClienteId == rid).Select(x => 1));
            await Somar("Propostas", Todos(db.Propostas).Where(x => x.Ativo && x.ClienteId == rid).Select(x => 1));
            await Somar("Pedidos", Todos(db.Pedidos).Where(x => x.Ativo && x.ClienteId == rid).Select(x => 1));
            await Somar("Colaboradores", db.ColaboradoresCliente.Where(x => x.ClienteId == rid).Select(x => 1));
        }
        else if (tipo == EntidadeAlvo.PessoaContato)
        {
            await Somar("Negócios", Todos(db.Negocios).Where(x => x.Ativo && x.PessoaContatoId == rid).Select(x => 1));
            await Somar("Atividades", Todos(db.Atividades).Where(x => x.Ativo && x.PessoaContatoId == rid).Select(x => 1));
            await Somar("Propostas", Todos(db.Propostas).Where(x => x.Ativo && x.PessoaContatoId == rid).Select(x => 1));
        }
        else
        {
            await Somar("Atividades", Todos(db.Atividades).Where(x => x.Ativo && x.NegocioId == rid).Select(x => 1));
            await Somar("Propostas", Todos(db.Propostas).Where(x => x.Ativo && x.NegocioId == rid).Select(x => 1));
            await Somar("Pedidos", Todos(db.Pedidos).Where(x => x.Ativo && x.NegocioId == rid).Select(x => 1));
            await Somar("Produtos do negócio", Todos(db.ItensNegocio).Where(x => x.Ativo && x.NegocioId == rid).Select(x => 1));
            await Somar("Colaboradores", db.ColaboradoresNegocio.Where(x => x.NegocioId == rid).Select(x => 1));
        }
        await Somar("Etiquetas", Todos(db.EtiquetasRegistro).Where(x => x.Ativo && x.EntidadeAlvo == tipo && x.RegistroId == rid).Select(x => 1));
        return lista;
    }

    private async Task MoverVinculosAsync(
        EntidadeAlvo tipo, EntidadeBase mantem, EntidadeBase remove, (long? Mantem, long? Remove) responsaveis, long? responsavelFinal, CancellationToken ct)
    {
        var (mid, rid) = (mantem.Id, remove.Id);
        var agora = DateTime.UtcNow;
        DateTime? agoraNulavel = agora;
        var emp = Empresa;

        switch (tipo)
        {
            case EntidadeAlvo.Cliente:
                await Todos(db.PessoasContato).Where(x => x.ClienteId == rid)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.ClienteId, mid).SetProperty(x => x.AtualizadoEm, agoraNulavel), ct);
                await Todos(db.Negocios).Where(x => x.ClienteId == rid)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.ClienteId, mid).SetProperty(x => x.AtualizadoEm, agoraNulavel), ct);
                await Todos(db.Atividades).Where(x => x.ClienteId == rid)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.ClienteId, (long?)mid).SetProperty(x => x.AtualizadoEm, agoraNulavel), ct);
                await Todos(db.Propostas).Where(x => x.ClienteId == rid)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.ClienteId, (long?)mid).SetProperty(x => x.AtualizadoEm, agoraNulavel), ct);
                await Todos(db.Pedidos).Where(x => x.ClienteId == rid)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.ClienteId, (long?)mid).SetProperty(x => x.AtualizadoEm, agoraNulavel), ct);
                await MoverColaboradoresDeClienteAsync(mid, rid, responsaveis, responsavelFinal, ct);
                var cliente = (Cliente)mantem;
                await db.ValoresCampo.IgnoreQueryFilters().Where(v => v.EmpresaId == emp && v.ClienteValorId == rid)
                    .ExecuteUpdateAsync(s => s.SetProperty(v => v.ClienteValorId, (long?)mid)
                        .SetProperty(v => v.ClienteValorNome, cliente.Nome).SetProperty(v => v.ClienteValorDocumento, cliente.Documento), ct);
                break;

            case EntidadeAlvo.PessoaContato:
                await Todos(db.Negocios).Where(x => x.PessoaContatoId == rid)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.PessoaContatoId, (long?)mid).SetProperty(x => x.AtualizadoEm, agoraNulavel), ct);
                await Todos(db.Atividades).Where(x => x.PessoaContatoId == rid)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.PessoaContatoId, (long?)mid).SetProperty(x => x.AtualizadoEm, agoraNulavel), ct);
                await Todos(db.Propostas).Where(x => x.PessoaContatoId == rid)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.PessoaContatoId, (long?)mid).SetProperty(x => x.AtualizadoEm, agoraNulavel), ct);
                break;

            default:
                await Todos(db.Atividades).Where(x => x.NegocioId == rid)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.NegocioId, (long?)mid).SetProperty(x => x.AtualizadoEm, agoraNulavel), ct);
                await Todos(db.Propostas).Where(x => x.NegocioId == rid)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.NegocioId, (long?)mid).SetProperty(x => x.AtualizadoEm, agoraNulavel), ct);
                await Todos(db.Pedidos).Where(x => x.NegocioId == rid)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.NegocioId, (long?)mid).SetProperty(x => x.AtualizadoEm, agoraNulavel), ct);
                await MoverItensEChecklistAsync(mid, rid, ct);
                await MoverColaboradoresDeNegocioAsync(mid, rid, responsaveis, responsavelFinal, ct);
                break;
        }

        // Campos personalizados de referência (de qualquer registro) que apontavam para o que sai.
        var camposReferencia = await db.Campos.IgnoreQueryFilters()
            .Where(c => c.EmpresaId == emp && c.Tipo == TipoCampo.Referencia && c.EntidadeReferencia == tipo)
            .Select(c => c.Id).ToListAsync(ct);
        if (camposReferencia.Count > 0)
            await db.ValoresCampo.IgnoreQueryFilters()
                .Where(v => v.EmpresaId == emp && v.ReferenciaValorId == rid && camposReferencia.Contains(v.CampoId))
                .ExecuteUpdateAsync(s => s.SetProperty(v => v.ReferenciaValorId, (long?)mid), ct);

        await MoverEtiquetasAsync(tipo, mid, rid, ct);
        await MoverAprovacoesAsync(tipo, mantem, mid, rid, agora, ct);

        // Automações: o que estava na fila para o que sai é cancelado; o histórico de execuções acompanha o que fica.
        await db.FilaAutomacao.Where(f => f.EmpresaId == emp && f.EntidadeAlvo == tipo && f.RegistroId == rid
                && (f.Status == StatusFila.Pendente || f.Status == StatusFila.Falha))
            .ExecuteUpdateAsync(s => s.SetProperty(f => f.Status, StatusFila.Cancelado).SetProperty(f => f.FinalizadoEm, (DateTime?)agora), ct);
        await db.FilaAutomacao.Where(f => f.EmpresaId == emp && f.EntidadeAlvo == tipo && f.RegistroId == rid)
            .ExecuteUpdateAsync(s => s.SetProperty(f => f.RegistroId, (long?)mid), ct);
        await db.ExecucoesAutomacao.Where(e => e.EmpresaId == emp && e.EntidadeAlvo == tipo && e.RegistroId == rid)
            .ExecuteUpdateAsync(s => s.SetProperty(e => e.RegistroId, (long?)mid), ct);

        // Histórico de integrações e chaves que já apontavam para o que sai (mesclagem em cadeia).
        await db.LogsIntegracao.IgnoreQueryFilters().Where(l => l.EmpresaId == emp && l.EntidadeAlvo == tipo && l.RegistroId == rid)
            .ExecuteUpdateAsync(s => s.SetProperty(l => l.RegistroId, (long?)mid), ct);
        await db.ChavesExternasMescladas.IgnoreQueryFilters()
            .Where(c => c.EmpresaId == emp && c.EntidadeAlvo == tipo && c.RegistroMantidoId == rid)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.RegistroMantidoId, mid), ct);
    }

    /// <summary>Etiquetas que o que fica ainda não tem passam para ele; as repetidas ficam só no que sai.</summary>
    private async Task MoverEtiquetasAsync(EntidadeAlvo tipo, long mid, long rid, CancellationToken ct)
    {
        var jaTem = await Todos(db.EtiquetasRegistro).Where(e => e.Ativo && e.EntidadeAlvo == tipo && e.RegistroId == mid)
            .Select(e => e.EtiquetaId).ToListAsync(ct);
        await Todos(db.EtiquetasRegistro)
            .Where(e => e.Ativo && e.EntidadeAlvo == tipo && e.RegistroId == rid && !jaTem.Contains(e.EtiquetaId))
            .ExecuteUpdateAsync(s => s.SetProperty(e => e.RegistroId, mid), ct);
    }

    private async Task MoverColaboradoresDeClienteAsync(long mid, long rid, (long? Mantem, long? Remove) responsaveis, long? final, CancellationToken ct)
    {
        var ja = (await db.ColaboradoresCliente.Where(c => c.ClienteId == mid).Select(c => c.UsuarioId).ToListAsync(ct)).ToHashSet();
        var candidatos = (await db.ColaboradoresCliente.Where(c => c.ClienteId == rid).Select(c => c.UsuarioId).ToListAsync(ct)).ToHashSet();
        foreach (var r in new[] { responsaveis.Mantem, responsaveis.Remove }.Where(r => r is not null && r != final)) candidatos.Add(r!.Value);
        candidatos.Remove(final ?? 0);
        foreach (var usuario in candidatos.Where(u => !ja.Contains(u)))
            db.ColaboradoresCliente.Add(new ColaboradorCliente { ClienteId = mid, UsuarioId = usuario });
        await db.ColaboradoresCliente.Where(c => c.ClienteId == rid).ExecuteDeleteAsync(ct);
    }

    private async Task MoverColaboradoresDeNegocioAsync(long mid, long rid, (long? Mantem, long? Remove) responsaveis, long? final, CancellationToken ct)
    {
        var ja = (await db.ColaboradoresNegocio.Where(c => c.NegocioId == mid).Select(c => c.UsuarioId).ToListAsync(ct)).ToHashSet();
        var candidatos = (await db.ColaboradoresNegocio.Where(c => c.NegocioId == rid).Select(c => c.UsuarioId).ToListAsync(ct)).ToHashSet();
        foreach (var r in new[] { responsaveis.Mantem, responsaveis.Remove }.Where(r => r is not null && r != final)) candidatos.Add(r!.Value);
        candidatos.Remove(final ?? 0);
        foreach (var usuario in candidatos.Where(u => !ja.Contains(u)))
            db.ColaboradoresNegocio.Add(new ColaboradorNegocio { NegocioId = mid, UsuarioId = usuario });
        await db.ColaboradoresNegocio.Where(c => c.NegocioId == rid).ExecuteDeleteAsync(ct);
    }

    /// <summary>Produtos entram no fim da lista do que fica; respostas do checklist só passam se o item ainda não foi respondido lá.</summary>
    private async Task MoverItensEChecklistAsync(long mid, long rid, CancellationToken ct)
    {
        var maior = await Todos(db.ItensNegocio).Where(i => i.NegocioId == mid).MaxAsync(i => (int?)i.Ordem, ct) ?? 0;
        await Todos(db.ItensNegocio).Where(i => i.NegocioId == rid)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.NegocioId, mid).SetProperty(i => i.Ordem, i => i.Ordem + maior + 1), ct);

        // O índice único (negócio, item) vale também para linhas inativas: confere todas.
        var respondidos = await Todos(db.RespostasChecklistNegocio).Where(r => r.NegocioId == mid).Select(r => r.ItemChecklistEtapaId).ToListAsync(ct);
        await Todos(db.RespostasChecklistNegocio).Where(r => r.NegocioId == rid && !respondidos.Contains(r.ItemChecklistEtapaId))
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.NegocioId, mid), ct);
    }

    /// <summary>
    /// Solicitações de aprovação do que sai passam para o que fica. Se as duas pontas têm uma em andamento,
    /// a do que sai é encerrada como rejeitada (fica a do que fica), para não haver duas abertas no mesmo registro.
    /// </summary>
    private async Task MoverAprovacoesAsync(EntidadeAlvo tipo, EntidadeBase mantem, long mid, long rid, DateTime agora, CancellationToken ct)
    {
        var emp = Empresa;
        var mantemTemAberta = await Todos(db.SolicitacoesAprovacao)
            .AnyAsync(s => s.EntidadeAlvo == tipo && s.RegistroId == mid && s.Ativo && (s.Status == StatusSolicitacaoAprovacao.Pendente || s.Status == StatusSolicitacaoAprovacao.AprovadoNivel), ct);
        var removeTemAberta = await Todos(db.SolicitacoesAprovacao)
            .AnyAsync(s => s.EntidadeAlvo == tipo && s.RegistroId == rid && s.Ativo && (s.Status == StatusSolicitacaoAprovacao.Pendente || s.Status == StatusSolicitacaoAprovacao.AprovadoNivel), ct);

        if (mantemTemAberta && removeTemAberta)
        {
            DateTime? quando = agora;
            await Todos(db.SolicitacoesAprovacao)
                .Where(s => s.EntidadeAlvo == tipo && s.RegistroId == rid && s.Ativo && (s.Status == StatusSolicitacaoAprovacao.Pendente || s.Status == StatusSolicitacaoAprovacao.AprovadoNivel))
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, StatusSolicitacaoAprovacao.Rejeitado)
                    .SetProperty(x => x.RejeitadoEm, quando)
                    .SetProperty(x => x.ComentarioDecisao, $"Encerrada na mesclagem com #{mid}."), ct);
        }
        else if (removeTemAberta && mantem is Negocio n && n.StatusAprovacao is null)
        {
            // A solicitação em andamento passa para o negócio que fica: ele herda a situação dela.
            n.StatusAprovacao = await db.Negocios.IgnoreQueryFilters().Where(x => x.Id == rid && x.EmpresaId == emp)
                .Select(x => x.StatusAprovacao).FirstOrDefaultAsync(ct);
        }

        await Todos(db.SolicitacoesAprovacao).Where(s => s.EntidadeAlvo == tipo && s.RegistroId == rid)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.RegistroId, mid), ct);
    }

    // ------------------------------------------------------------------ chave externa e histórico

    /// <summary>
    /// A chave externa (ERP, integração) do que sai fica guardada em ChaveExternaMesclada apontando para o que fica:
    /// um evento externo com essa chave encontra o registro que ficou, em vez de recriar o mesclado.
    /// Se o que fica não tem chave, ele a herda e o que sai a perde (nunca há duas chaves iguais ativas).
    /// </summary>
    private Task GuardarChaveExternaAsync(EntidadeAlvo tipo, EntidadeBase mantem, EntidadeBase remove, CancellationToken ct)
    {
        var chave = remove.ChaveExterna?.Trim();
        if (string.IsNullOrEmpty(chave)) return Task.CompletedTask;

        db.ChavesExternasMescladas.Add(new ChaveExternaMesclada
        {
            EmpresaId = Empresa, EntidadeAlvo = tipo, ChaveOrigem = chave, RegistroMantidoId = mantem.Id, RegistroRemovidoId = remove.Id,
        });
        if (string.IsNullOrWhiteSpace(mantem.ChaveExterna))
        {
            mantem.ChaveExterna = chave;
            remove.ChaveExterna = null;
        }
        return Task.CompletedTask;
    }

    private void RegistrarHistorico(EntidadeAlvo tipo, long mid, long rid, string tituloRemove, List<string> tomados, List<VinculoMesclagemDto> vinculos)
    {
        var json = JsonSerializer.Serialize(new
        {
            Mensagem = $"Mesclado com #{rid}",
            RegistroRemovidoId = rid,
            RegistroRemovido = tituloRemove,
            CamposTomadosDoRemovido = tomados,
            VinculosMovidos = vinculos.ToDictionary(v => v.Rotulo, v => v.Quantidade),
        });
        string Corta(string s) => s.Length > 480 ? s[..480] : s;

        db.RegistrosAlteracao.Add(new RegistroAlteracao
        {
            EmpresaId = Empresa, UsuarioId = db.UsuarioIdAtual, UsuarioNome = db.UsuarioNomeAtual, Usuario = db.UsuarioAtual,
            Acao = "Mesclagem", EntidadeAlvo = tipo, RegistroId = mid,
            Titulo = Corta($"Mesclado com #{rid} {tituloRemove}".Trim()), DadosDepois = json,
        });
        db.RegistrosAlteracao.Add(new RegistroAlteracao
        {
            EmpresaId = Empresa, UsuarioId = db.UsuarioIdAtual, UsuarioNome = db.UsuarioNomeAtual, Usuario = db.UsuarioAtual,
            Acao = "Mesclagem", EntidadeAlvo = tipo, RegistroId = rid,
            Titulo = Corta($"Mesclado em #{mid}"),
            DadosDepois = JsonSerializer.Serialize(new { Mensagem = $"Mesclado em #{mid}", RegistroMantidoId = mid }),
        });
    }
}
