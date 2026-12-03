namespace PlacasInfinity.Web.Services;

/// <summary>
/// Configuração de entrega da loja. Valor nulo bloqueia o checkout para evitar
/// cobrar o cliente sem uma política de frete definida.
/// </summary>
public sealed class LojaOptions
{
    public decimal? FreteFixo { get; set; }
}
