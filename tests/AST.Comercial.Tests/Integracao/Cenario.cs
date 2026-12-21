using AST.Comercial.Domain.Autorizacao;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AST.Comercial.Tests.Integracao;

/// <summary>
/// Dados fixos dos testes de integração, gravados direto no banco depois dos seeds do startup.
///
/// Empresa A (a do seed, admin@astcomercial.com):
///   - Ana: Vendedor padrão (negócios: ver/editar só os próprios, sem excluir, sem reabrir). Equipe Norte.
///   - Bruno: perfil "Vendedor equipe" (ver e editar da equipe, excluir só os próprios). Equipe Norte.
///   - Caio: Vendedor padrão, sem equipe.
///   - Dora: perfil "Vê tudo, edita os seus" (ver todos, editar e excluir só os próprios).
///   - Edu: perfil "Sem fechamento" (não pode ganhar nem perder).
///   - Gil: Gestor comercial padrão (pode reabrir).
///   - Fabio: Vendedor padrão, dono dos negócios das metas.
/// Empresa B: admin próprio e um negócio, para o isolamento entre empresas.
///
/// Cada teste cria os próprios negócios (CriarNegocioAsync); os dados daqui não são alterados pelos testes.
/// </summary>
public sealed class Cenario
{
    public const string EmailAdminA = "admin@astcomercial.com";
    public const string SenhaAdminA = "admin123";
    public const string EmailAdminB = "admin@empresab.teste";
    public const string EmailAna = "ana@teste.local";
    public const string EmailBruno = "bruno@teste.local";
    public const string EmailCaio = "caio@teste.local";
    public const string EmailDora = "dora@teste.local";
    public const string EmailEdu = "edu@teste.local";
    public const string EmailGil = "gil@teste.local";
    public const string EmailFabio = "fabio@teste.local";

    public long EmpresaA { get; private set; }
    public long EmpresaB { get; private set; }
    public long AdminA { get; private set; }
    public long Ana { get; private set; }
    public long Bruno { get; private set; }
    public long Caio { get; private set; }
    public long Dora { get; private set; }
    public long Edu { get; private set; }
    public long Gil { get; private set; }
    public long Fabio { get; private set; }
    public long EquipeNorte { get; private set; }
    /// <summary>Perfil "Vê tudo, edita os seus" (Dora).</summary>
    public long PerfilVeTudo { get; private set; }
    /// <summary>Perfil Vendedor padrão (Ana, Caio, Fabio).</summary>
    public long PerfilVendedor { get; private set; }

    public long ClienteA { get; private set; }
    public long FunilPadrao { get; private set; }
    public long EtapaPadrao { get; private set; }
    /// <summary>Funil que exige motivo ao perder e produtos ao ganhar.</summary>
    public long FunilRigido { get; private set; }
    public long EtapaRigida { get; private set; }
    public long StatusAberto { get; private set; }
    public long StatusGanho { get; private set; }
    public long StatusPerdido { get; private set; }
    public long MotivoPerda { get; private set; }
    public long EtiquetaVip { get; private set; }
    public long MoedaBrl { get; private set; }
    public long MoedaUsd { get; private set; }
    /// <summary>Tipos de atividade iniciais da empresa A (Tarefa é o padrão).</summary>
    public long TipoTarefa { get; private set; }
    public long TipoLigacao { get; private set; }
    public long TipoTarefaEmpresaB { get; private set; }

    public long NegocioEmpresaB { get; private set; }
    public long ClienteB { get; private set; }

    /// <summary>Calculado: $registro.Valor * 0.1</summary>
    public long CampoComissao { get; private set; }
    /// <summary>Decimal digitado (sem fórmula), usado pelo ValorLiquido.</summary>
    public long CampoDesconto { get; private set; }
    /// <summary>Calculado: Valor - Desconto.</summary>
    public long CampoValorLiquido { get; private set; }
    /// <summary>Texto obrigatório quando Valor &gt; 5000.</summary>
    public long CampoJustificativa { get; private set; }
    /// <summary>Texto bloqueado quando o título é "ERP travado".</summary>
    public long CampoCodigoErp { get; private set; }
    /// <summary>Texto oculto enquanto o desconto estiver vazio.</summary>
    public long CampoMotivoDesconto { get; private set; }
    public string ChaveJustificativa { get; private set; } = "";
    public string ChaveCodigoErp { get; private set; } = "";
    public string ChaveMotivoDesconto { get; private set; } = "";

    /// <summary>Título que bloqueia a edição do Valor nativo (regra em Negocio_Valor).</summary>
    public const string TituloValorTravado = "Valor travado";
    /// <summary>Título que torna a previsão de fechamento nativa obrigatória.</summary>
    public const string TituloExigePrevisao = "Exige previsão";
    public const string TituloErpTravado = "ERP travado";

    public static async Task<Cenario> CriarAsync(IServiceProvider servicos)
    {
        using var escopo = servicos.CreateScope();
        var db = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
        var c = new Cenario();

        var admin = await db.Usuarios.IgnoreQueryFilters().SingleAsync(u => u.Email == EmailAdminA);
        c.AdminA = admin.Id;
        c.EmpresaA = admin.EmpresaId;
        db.EmpresaIdAtual = c.EmpresaA;

        c.MoedaBrl = await db.Moedas.IgnoreQueryFilters().Where(m => m.Codigo == "BRL").Select(m => m.Id).SingleAsync();
        c.MoedaUsd = await db.Moedas.IgnoreQueryFilters().Where(m => m.Codigo == "USD").Select(m => m.Id).SingleAsync();

        await c.CriarEmpresaAAsync(db);
        await c.CriarEmpresaBAsync(db);

        var tipos = await db.TiposAtividade.IgnoreQueryFilters().Where(t => t.EmpresaId == c.EmpresaA || t.EmpresaId == c.EmpresaB).ToListAsync();
        c.TipoTarefa = tipos.Single(t => t.EmpresaId == c.EmpresaA && t.Nome == "Tarefa").Id;
        c.TipoLigacao = tipos.Single(t => t.EmpresaId == c.EmpresaA && t.Nome == "Ligação").Id;
        c.TipoTarefaEmpresaB = tipos.Single(t => t.EmpresaId == c.EmpresaB && t.Nome == "Tarefa").Id;
        return c;
    }

    private async Task CriarEmpresaAAsync(AppDbContext db)
    {
        var e = EmpresaA;
        var funil = await db.Funis.OrderBy(f => f.Ordem).FirstAsync();
        FunilPadrao = funil.Id;
        EtapaPadrao = await db.EtapasFunil.Where(x => x.FunilId == funil.Id).OrderBy(x => x.Ordem).Select(x => x.Id).FirstAsync();
        StatusAberto = await db.StatusNegocios.Where(s => s.TipoBase == TipoStatusNegocio.Aberto).Select(s => s.Id).FirstAsync();
        StatusGanho = await db.StatusNegocios.Where(s => s.TipoBase == TipoStatusNegocio.Ganho).Select(s => s.Id).FirstAsync();
        StatusPerdido = await db.StatusNegocios.Where(s => s.TipoBase == TipoStatusNegocio.Perdido).Select(s => s.Id).FirstAsync();

        var rigido = new Funil { EmpresaId = e, Nome = "Funil rígido", Ordem = 2, ExigirMotivoAoPerder = true, ExigirItensAoGanhar = true };
        db.Funis.Add(rigido);
        var motivo = new MotivoPerda { EmpresaId = e, Nome = "Preço" };
        db.MotivosPerda.Add(motivo);
        var vip = new Etiqueta { EmpresaId = e, Nome = "VIP", Cor = "#f1c40f" };
        db.Etiquetas.Add(vip);
        var cliente = new Cliente { EmpresaId = e, Nome = "Cliente de testes" };
        db.Clientes.Add(cliente);
        await db.SaveChangesAsync();
        FunilRigido = rigido.Id;
        MotivoPerda = motivo.Id;
        EtiquetaVip = vip.Id;
        ClienteA = cliente.Id;

        var etapaRigida = new EtapaFunil { EmpresaId = e, FunilId = rigido.Id, Nome = "Única", Ordem = 1 };
        db.EtapasFunil.Add(etapaRigida);
        await db.SaveChangesAsync();
        EtapaRigida = etapaRigida.Id;

        // Perfis
        var perfis = await db.PerfisAcesso.Where(p => p.Padrao).ToListAsync();
        var vendedor = perfis.Single(p => p.Base == PerfilUsuario.Vendedor);
        var gestor = perfis.Single(p => p.Base == PerfilUsuario.Gerente);
        var equipe = await ClonarPerfilAsync(db, vendedor, "Vendedor equipe", p =>
        {
            p.Escopo = EscopoVisibilidade.Equipe;
            p.EscopoEditar = EscopoVisibilidade.Equipe;
            p.PodeExcluir = true;
            p.EscopoExcluir = EscopoVisibilidade.Proprios;
        });
        var veTudo = await ClonarPerfilAsync(db, vendedor, "Vê tudo, edita os seus", p =>
        {
            p.Escopo = EscopoVisibilidade.Todos;
            p.EscopoEditar = EscopoVisibilidade.Proprios;
            p.PodeExcluir = true;
            p.EscopoExcluir = EscopoVisibilidade.Proprios;
        });
        var semFechamento = await ClonarPerfilAsync(db, vendedor, "Sem fechamento", p => p.PodeGanharPerder = false);

        // Usuários
        var hash = BCrypt.Net.BCrypt.HashPassword(ApiFixture.SenhaPadrao);
        Usuario Novo(string nome, string email, PerfilAcesso perfil) => new()
        {
            EmpresaId = e, Nome = nome, Email = email, SenhaHash = hash, Tipo = TipoUsuario.Normal,
            Perfil = perfil.Base, PerfilAcessoId = perfil.Id, EmailConfirmado = true, Ativo = true,
        };
        var ana = Novo("Ana", EmailAna, vendedor);
        var bruno = Novo("Bruno", EmailBruno, equipe);
        var caio = Novo("Caio", EmailCaio, vendedor);
        var dora = Novo("Dora", EmailDora, veTudo);
        var edu = Novo("Edu", EmailEdu, semFechamento);
        var gil = Novo("Gil", EmailGil, gestor);
        var fabio = Novo("Fabio", EmailFabio, vendedor);
        db.Usuarios.AddRange(ana, bruno, caio, dora, edu, gil, fabio);
        await db.SaveChangesAsync();
        (Ana, Bruno, Caio, Dora, Edu, Gil, Fabio) = (ana.Id, bruno.Id, caio.Id, dora.Id, edu.Id, gil.Id, fabio.Id);

        (PerfilVeTudo, PerfilVendedor) = (veTudo.Id, vendedor.Id);
        var norte = new Equipe { EmpresaId = e, Nome = "Norte" };
        db.Equipes.Add(norte);
        await db.SaveChangesAsync();
        db.MembrosEquipe.AddRange(
            new MembroEquipe { EmpresaId = e, EquipeId = norte.Id, UsuarioId = Ana, Papel = PapelEquipe.Membro },
            new MembroEquipe { EmpresaId = e, EquipeId = norte.Id, UsuarioId = Bruno, Papel = PapelEquipe.Lider });
        EquipeNorte = norte.Id;
        await db.SaveChangesAsync();

        await CriarCamposAsync(db);
    }

    private async Task CriarCamposAsync(AppDbContext db)
    {
        var e = EmpresaA;
        var chaves = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Campo Novo(string nome, TipoCampo tipo, Action<Campo>? ajuste = null)
        {
            var campo = new Campo { EmpresaId = e, Nome = nome, Tipo = tipo, EntidadeAlvo = EntidadeAlvo.Negocio, Visivel = true, Ativo = true };
            campo.GerarChaveLegivel(chaves);
            chaves.Add(campo.Chave);
            ajuste?.Invoke(campo);
            db.Campos.Add(campo);
            return campo;
        }

        var comissao = Novo("Comissão teste", TipoCampo.Decimal, c => c.Formula = "$registro.Valor * 0.1");
        var desconto = Novo("Desconto teste", TipoCampo.Decimal);
        var liquido = Novo("Valor líquido teste", TipoCampo.Decimal,
            c => c.Formula = "($registro.Valor || 0) - ($campos.DescontoTeste || 0)");
        var justificativa = Novo("Justificativa teste", TipoCampo.Texto, c => c.FormulaObrigatoriedade = "$registro.Valor > 5000");
        var erp = Novo("Código ERP teste", TipoCampo.Texto, c => c.FormulaSomenteLeitura = $"$registro.Titulo == '{TituloErpTravado}'");
        var motivoDesconto = Novo("Motivo do desconto teste", TipoCampo.Texto, c => c.FormulaVisibilidade = "vazio($campos.DescontoTeste)");

        // Regras em campos nativos (aplicadas no SaveChanges para gravações de usuários).
        var nativos = await db.Campos.Where(c => c.Nativo && c.EntidadeAlvo == EntidadeAlvo.Negocio).ToListAsync();
        nativos.Single(c => c.Chave == "Negocio_Valor").FormulaSomenteLeitura = $"$registro.Titulo == '{TituloValorTravado}'";
        nativos.Single(c => c.Chave == "Negocio_PrevisaoFechamento").FormulaObrigatoriedade = $"$registro.Titulo == '{TituloExigePrevisao}'";

        await db.SaveChangesAsync();
        (CampoComissao, CampoDesconto, CampoValorLiquido, CampoJustificativa, CampoCodigoErp, CampoMotivoDesconto)
            = (comissao.Id, desconto.Id, liquido.Id, justificativa.Id, erp.Id, motivoDesconto.Id);
        (ChaveJustificativa, ChaveCodigoErp, ChaveMotivoDesconto) = (justificativa.Chave, erp.Chave, motivoDesconto.Chave);
    }

    private async Task CriarEmpresaBAsync(AppDbContext db)
    {
        var empresa = new Empresa { Nome = "Empresa B", RazaoSocial = "Empresa B Ltda", Email = EmailAdminB, Ativo = true };
        db.Empresas.Add(empresa);
        await db.SaveChangesAsync();
        EmpresaB = empresa.Id;
        db.EmpresaIdAtual = EmpresaB;

        var admin = new Usuario
        {
            EmpresaId = EmpresaB, Nome = "Admin B", Email = EmailAdminB, SenhaHash = BCrypt.Net.BCrypt.HashPassword(ApiFixture.SenhaPadrao),
            Tipo = TipoUsuario.Normal, Perfil = PerfilUsuario.Administrador, EmailConfirmado = true, Ativo = true,
        };
        db.Usuarios.Add(admin);
        await db.SaveChangesAsync();
        await SeedDados.CriarDadosPadraoEmpresaAsync(db, EmpresaB);
        await SeedCamposNativos.SeedAsync(db, EmpresaB);
        await SeedPermissoes.SeedAsync(db, EmpresaB);

        var cliente = new Cliente { EmpresaId = EmpresaB, Nome = "Cliente da empresa B", ResponsavelId = admin.Id };
        db.Clientes.Add(cliente);
        await db.SaveChangesAsync();
        ClienteB = cliente.Id;

        var funil = await db.Funis.FirstAsync();
        var etapa = await db.EtapasFunil.Where(x => x.FunilId == funil.Id).OrderBy(x => x.Ordem).FirstAsync();
        var negocio = new Negocio
        {
            EmpresaId = EmpresaB, Titulo = "Negócio secreto da B", ClienteId = cliente.Id, FunilId = funil.Id, EtapaId = etapa.Id,
            ResponsavelId = admin.Id, Valor = 999,
        };
        db.Negocios.Add(negocio);
        await db.SaveChangesAsync();
        NegocioEmpresaB = negocio.Id;
        db.EmpresaIdAtual = EmpresaA;
    }

    /// <summary>Novo perfil com as permissões do perfil base; o ajuste vale para a linha de Negócio.</summary>
    private static async Task<PerfilAcesso> ClonarPerfilAsync(AppDbContext db, PerfilAcesso origem, string nome, Action<PermissaoPerfil> ajusteNegocio)
    {
        var perfil = new PerfilAcesso { EmpresaId = origem.EmpresaId, Nome = nome, Base = origem.Base, Ordem = 10 };
        db.PerfisAcesso.Add(perfil);
        await db.SaveChangesAsync();

        var linhas = await db.PermissoesPerfil.AsNoTracking().Where(p => p.PerfilAcessoId == origem.Id).ToListAsync();
        foreach (var o in linhas)
        {
            var p = new PermissaoPerfil
            {
                EmpresaId = origem.EmpresaId, Perfil = origem.Base, PerfilAcessoId = perfil.Id, Entidade = o.Entidade,
                PodeVer = o.PodeVer, PodeCriar = o.PodeCriar, PodeEditar = o.PodeEditar, PodeExcluir = o.PodeExcluir,
                Escopo = o.Escopo, EscopoEditar = o.EscopoEditar, EscopoExcluir = o.EscopoExcluir,
                PodeGanharPerder = o.PodeGanharPerder, PodeReabrir = o.PodeReabrir, PodeRemanejar = o.PodeRemanejar,
            };
            if (o.Entidade == CatalogoEntidades.Negocio) ajusteNegocio(p);
            db.PermissoesPerfil.Add(p);
        }
        await db.SaveChangesAsync();
        return perfil;
    }
}
