namespace TechToysDominio;

/// <summary>Configuração persistida da loja, compartilhada entre gestão e checkout.</summary>
public sealed class ConfiguracaoLoja
{
    public int Id { get; set; }
    public decimal FreteFixo { get; set; }
    public DateTime AtualizadoEmUtc { get; set; } = DateTime.UtcNow;
}
