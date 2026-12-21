namespace AST.Comercial.Application.Dtos;

/// <summary>Configuração da assinatura eletrônica como a tela vê: as credenciais nunca voltam, só se estão configuradas.</summary>
public record ConfiguracaoAssinaturaDto(
    bool Habilitado, string Provedor, bool Producao, string? Cofre,
    bool TokenConfigurado, bool ChaveSecretaConfigurada, bool SegredoWebhookConfigurado,
    string UrlWebhook, IReadOnlyList<string> Provedores);

/// <summary>Token, chave e segredo vazios mantêm o que já está guardado.</summary>
public record SalvarConfiguracaoAssinaturaDto(
    bool Habilitado, string? Provedor, bool Producao, string? Cofre,
    string? Token, string? ChaveSecreta, string? SegredoWebhook, bool? RemoverCredenciais);

public record SignatarioEntradaDto(string? Nome, string? Email, string? Papel);

public record EnviarAssinaturaRequest(List<SignatarioEntradaDto>? Signatarios, string? Mensagem);

public record SignatarioAssinaturaDto(long Id, string Nome, string Email, string Papel, string Status, DateTime? AssinadoEm);

public record EnvelopeAssinaturaDto(
    long Id, string Provedor, string Status, DateTime CriadoEm, string? EnviadoPor, DateTime? ConcluidoEm,
    string? MotivoRecusa, bool TemPdfAssinado, DateTime? UltimaConsultaEm, IReadOnlyList<SignatarioAssinaturaDto> Signatarios);

public record SugestaoSignatarioDto(string Nome, string Email);

/// <summary>Quem a tela oferece como signatário: o contato da proposta e o responsável da empresa (quando têm e-mail).</summary>
public record SugestoesAssinaturaDto(SugestaoSignatarioDto? Contato, SugestaoSignatarioDto? Responsavel);

/// <summary>Assinatura eletrônica da proposta: se o envio está disponível, sugestões de signatários, o envio atual (o mais recente) e os anteriores.</summary>
public record AssinaturaPropostaDto(bool Disponivel, string? Provedor, SugestoesAssinaturaDto Sugestoes, EnvelopeAssinaturaDto? Atual, IReadOnlyList<EnvelopeAssinaturaDto> Anteriores);

/// <summary>PDF assinado guardado.</summary>
public sealed class ArquivoAssinado(Stream conteudo, string nome) : IDisposable
{
    public Stream Conteudo { get; } = conteudo;
    public string Nome { get; } = nome;
    public void Dispose() => Conteudo.Dispose();
}

public enum ResultadoWebhookAssinatura { Processado, Ignorado, NaoReconhecido, AssinaturaInvalida, ProvedorDesconhecido }
