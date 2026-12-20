namespace AST.Comercial.Domain.Entidades;

/// <summary>
/// Empresa/Tenant - define o escopo de dados de cada organização
/// </summary>
public class Empresa : EntidadeBase
{
    public string Nome { get; set; } = string.Empty;
    public string? RazaoSocial { get; set; }
    public string? Cnpj { get; set; }
    public string? Telefone { get; set; }
    public string? Email { get; set; }
    public string? Endereco { get; set; }
    public string? Cidade { get; set; }
    public string? Estado { get; set; }
    public string? Cep { get; set; }
    public string? LogoUrl { get; set; }

    /// <summary>
    /// As vendas ganhas seguem para um ERP (ex.: Bimer) e o pedido nasce lá. Quando ligado, o módulo Pedidos
    /// fica desativado para toda a empresa (menu, telas e API).
    /// </summary>
    public bool VendasIntegradasErp { get; set; }

    /// <summary>Nome do ERP, só para exibição (opcional).</summary>
    public string? NomeErp { get; set; }

    /// <summary>Módulos desligados para a empresa toda, inclusive o Administrador (chaves separadas por vírgula). Vazio = todos ligados.</summary>
    public string ModulosDesativados { get; set; } = string.Empty;

    // ---- Política de senha e MFA (padrão = comportamento anterior: só o tamanho mínimo de 8) ----

    /// <summary>Tamanho mínimo da senha.</summary>
    public int SenhaTamanhoMinimo { get; set; } = 8;
    public bool SenhaExigeMaiuscula { get; set; }
    public bool SenhaExigeMinuscula { get; set; }
    public bool SenhaExigeNumero { get; set; }
    public bool SenhaExigeSimbolo { get; set; }

    /// <summary>Dias de validade da senha (0 = não expira).</summary>
    public int SenhaExpiracaoDias { get; set; }

    /// <summary>Avisa o usuário quando faltam até N dias para a senha vencer.</summary>
    public int SenhaAvisoDias { get; set; } = 7;

    /// <summary>Não permite repetir as últimas N senhas (0 = sem histórico).</summary>
    public int SenhaHistoricoQtd { get; set; }

    /// <summary>Todos os usuários precisam ter verificação em duas etapas (TOTP).</summary>
    public bool MfaObrigatorio { get; set; }
    /// <summary>
    /// Fuso horário da conta (id IANA, ex.: America/Sao_Paulo). Define o "hoje" das fórmulas, os horários dos
    /// documentos e e-mails, o briefing do Ast e o horário do gatilho "Periodicamente" das automações.
    /// </summary>
    public string FusoHorario { get; set; } = "America/Sao_Paulo";

    // ---- Aparência (white label). Tudo nulo = aparência padrão do sistema. Só api/aparencia grava estes campos. ----
    /// <summary>Nome exibido do sistema (menu, abas, e-mails). Nulo = "AST Comercial".</summary>
    public string? NomeSistema { get; set; }
    /// <summary>Cor principal em #RRGGBB (botões, menu lateral, cabeçalho dos e-mails).</summary>
    public string? CorPrincipal { get; set; }
    /// <summary>Cor de destaque em #RRGGBB (links, itens ativos, seleção).</summary>
    public string? CorDestaque { get; set; }
    /// <summary>Chave do arquivo da logo no armazenamento. Nunca exposta.</summary>
    [System.Runtime.Serialization.IgnoreDataMember]
    [System.Text.Json.Serialization.JsonIgnore]
    public string? LogoChave { get; set; }
    [System.Runtime.Serialization.IgnoreDataMember]
    [System.Text.Json.Serialization.JsonIgnore]
    public string? LogoTipo { get; set; }
    [System.Runtime.Serialization.IgnoreDataMember]
    [System.Text.Json.Serialization.JsonIgnore]
    public string? FaviconChave { get; set; }
    [System.Runtime.Serialization.IgnoreDataMember]
    [System.Text.Json.Serialization.JsonIgnore]
    public string? FaviconTipo { get; set; }
    /// <summary>Código aleatório da marca: compõe o endereço público da logo e do favicon (imagens que qualquer visitante vê).</summary>
    public string? MarcaToken { get; set; }
    /// <summary>Sobe a cada troca de imagem (evita cache antigo no navegador e nos e-mails).</summary>
    public int MarcaVersao { get; set; }
    // ---- Idioma e região (formatos de número, moeda, data e telefone) ----
    /// <summary>pt-BR (padrão), en-US ou es.</summary>
    public string Idioma { get; set; } = "pt-BR";
    /// <summary>País da conta (ISO 3166-1 alfa-2): define a máscara e o DDI padrão dos telefones. Padrão BR.</summary>
    public string PaisPadrao { get; set; } = "BR";
    // ---- E-mails do sistema ----
    /// <summary>Endereço que recebe cópia oculta (Cco) de todos os e-mails que o sistema envia pela empresa.</summary>
    [System.Runtime.Serialization.IgnoreDataMember]
    [System.Text.Json.Serialization.JsonIgnore]
    public string? EmailCopiaOculta { get; set; }
    // ---- Acesso do suporte ----
    /// <summary>PedirLiberacao (padrão: o suporte só entra com liberação do administrador) ou Permitir (entra só para leitura, sem pedir).</summary>
    [System.Runtime.Serialization.IgnoreDataMember]
    [System.Text.Json.Serialization.JsonIgnore]
    public string SuportePolitica { get; set; } = "PedirLiberacao";
    public ICollection<Usuario> Usuarios { get; set; } = [];
    public ICollection<ValorCampo> OutrasPropriedades { get; set; } = [];
}

