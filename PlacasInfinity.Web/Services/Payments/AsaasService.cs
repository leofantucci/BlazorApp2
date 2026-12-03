using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using TechToysDominio;

namespace PlacasInfinity.Web.Services.Payments;

public sealed class AsaasService
{
    private readonly HttpClient _http;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public AsaasService(HttpClient http, IOptions<AsaasOptions> options)
    {
        var config = options.Value;
        if (!Uri.TryCreate(config.BaseUrl, UriKind.Absolute, out var baseUri) ||
            baseUri.Scheme != Uri.UriSchemeHttps ||
            !new[] { "api-sandbox.asaas.com", "api.asaas.com" }
                .Contains(baseUri.Host, StringComparer.OrdinalIgnoreCase) ||
            !baseUri.AbsolutePath.TrimEnd('/').Equals("/v3", StringComparison.OrdinalIgnoreCase) ||
            !string.IsNullOrEmpty(baseUri.Query) || !string.IsNullOrEmpty(baseUri.Fragment))
            throw new InvalidOperationException(
                "Asaas:BaseUrl deve ser https://api-sandbox.asaas.com/v3/ (Sandbox) ou https://api.asaas.com/v3/ (Produção).");

        _http = http;
        _http.Timeout = TimeSpan.FromSeconds(30);
        _http.BaseAddress = new Uri(baseUri.ToString().TrimEnd('/') + "/");
        if (!string.IsNullOrWhiteSpace(config.ApiKey))
            _http.DefaultRequestHeaders.TryAddWithoutValidation("access_token", config.ApiKey);
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("PlacasInfinity/1.0");
    }

    private void GarantirConfiguracao()
    {
        if (!_http.DefaultRequestHeaders.Contains("access_token"))
            throw new InvalidOperationException("Configure Asaas:ApiKey com a chave correspondente ao ambiente selecionado em Asaas:BaseUrl.");
    }

    public async Task<(bool Sucesso, int StatusCode, string Resposta)> TestarConexaoAsync(CancellationToken ct = default)
    {
        GarantirConfiguracao();
        using var response = await _http.GetAsync("myAccount/status/", ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        return (response.IsSuccessStatusCode, (int)response.StatusCode, body);
    }

    public async Task<string> CriarClienteAsync(Cliente cliente, CancellationToken ct = default)
    {
        GarantirConfiguracao();
        var documento = SomenteDigitos(cliente.Documento);
        if (documento.Length is not (11 or 14))
            throw new InvalidOperationException("Informe um CPF ou CNPJ válido para gerar o PIX.");

        var body = new Dictionary<string, object?>
        {
            ["name"] = string.IsNullOrWhiteSpace(cliente.Nome) ? throw new InvalidOperationException("Nome do cliente obrigatório.") : cliente.Nome.Trim(),
            ["cpfCnpj"] = documento,
            ["email"] = cliente.Email,
            ["mobilePhone"] = string.IsNullOrWhiteSpace(cliente.Telefone) ? null : SomenteDigitos(cliente.Telefone),
            ["externalReference"] = $"cliente-{cliente.Id}",
            ["notificationDisabled"] = true
        };
        using var response = await _http.PostAsJsonAsync("customers", body, JsonOptions, ct);
        var json = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException(ExtrairErro(json, (int)response.StatusCode));
        var result = JsonSerializer.Deserialize<AsaasCustomerResponse>(json, JsonOptions);
        return !string.IsNullOrWhiteSpace(result?.Id)
            ? result.Id
            : throw new InvalidOperationException("O Asaas não retornou o identificador do cliente.");
    }

    public async Task<AsaasPaymentResponse> CriarCobrancaPixAsync(string customerId, int vendaId, decimal valor, DateOnly vencimento, CancellationToken ct = default)
    {
        GarantirConfiguracao();
        if (string.IsNullOrWhiteSpace(customerId) || customerId.Length > 80)
            throw new InvalidOperationException("Identificador de cliente Asaas inválido.");
        if (vendaId <= 0 || valor < 5m || valor > 1_000_000m)
            throw new InvalidOperationException("O pedido deve ter um valor entre R$ 5,00 e R$ 1.000.000,00 para gerar uma cobrança PIX.");
        var body = new
        {
            customer = customerId,
            billingType = "PIX",
            value = valor,
            dueDate = vencimento.ToString("yyyy-MM-dd"),
            description = $"Pedido Placas Infinity #{vendaId}",
            externalReference = $"venda-{vendaId}"
        };
        using var response = await _http.PostAsJsonAsync("payments", body, JsonOptions, ct);
        var json = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException(ExtrairErro(json, (int)response.StatusCode));
        return JsonSerializer.Deserialize<AsaasPaymentResponse>(json, JsonOptions)
            ?? throw new InvalidOperationException("Resposta inválida ao criar cobrança no Asaas.");
    }

    public async Task<IReadOnlyList<AsaasPaymentResponse>> ListarCobrancasPorReferenciaAsync(string externalReference, CancellationToken ct = default)
    {
        GarantirConfiguracao();
        if (string.IsNullOrWhiteSpace(externalReference) || externalReference.Length > 100)
            throw new InvalidOperationException("Referência externa inválida para consulta de cobranças.");
        using var response = await _http.GetAsync($"payments?externalReference={Uri.EscapeDataString(externalReference)}&limit=100", ct);
        var json = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException(ExtrairErro(json, (int)response.StatusCode));
        var result = JsonSerializer.Deserialize<AsaasPaymentListResponse>(json, JsonOptions);
        return result?.Data is { } data ? data : Array.Empty<AsaasPaymentResponse>();
    }

    public async Task<bool> ClienteExisteAsync(string customerId, string documentoEsperado, CancellationToken ct = default)
    {
        GarantirConfiguracao();
        if (string.IsNullOrWhiteSpace(customerId) || customerId.Length > 80)
            return false;

        using var response = await _http.GetAsync($"customers/{Uri.EscapeDataString(customerId)}", ct);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            return false;

        var json = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException(ExtrairErro(json, (int)response.StatusCode));

        var cliente = JsonSerializer.Deserialize<AsaasCustomerResponse>(json, JsonOptions);
        return !string.IsNullOrWhiteSpace(cliente?.Id) &&
               string.Equals(SomenteDigitos(cliente.CpfCnpj), SomenteDigitos(documentoEsperado), StringComparison.Ordinal);
    }

    public async Task<AsaasPaymentResponse?> ObterCobrancaSeExistirAsync(string paymentId, CancellationToken ct = default)
    {
        GarantirConfiguracao();
        if (string.IsNullOrWhiteSpace(paymentId) || paymentId.Length > 150)
            throw new InvalidOperationException("Identificador de cobrança Asaas inválido.");

        using var response = await _http.GetAsync($"payments/{Uri.EscapeDataString(paymentId)}", ct);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            return null;

        var json = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException(ExtrairErro(json, (int)response.StatusCode));
        return JsonSerializer.Deserialize<AsaasPaymentResponse>(json, JsonOptions)
            ?? throw new InvalidOperationException("Resposta inválida ao consultar cobrança no Asaas.");
    }

    public async Task<AsaasPaymentResponse> ObterCobrancaAsync(string paymentId, CancellationToken ct = default)
    {
        return await ObterCobrancaSeExistirAsync(paymentId, ct)
            ?? throw new InvalidOperationException("A cobrança não foi encontrada no ambiente Asaas configurado. Confira se a chave e a URL pertencem ao mesmo ambiente.");
    }

    public async Task CancelarCobrancaAsync(string paymentId, CancellationToken ct = default)
    {
        GarantirConfiguracao();
        if (string.IsNullOrWhiteSpace(paymentId) || paymentId.Length > 150)
            throw new InvalidOperationException("Identificador de cobrança Asaas inválido.");
        using var response = await _http.DeleteAsync($"payments/{Uri.EscapeDataString(paymentId)}", ct);
        if (response.IsSuccessStatusCode) return;
        var json = await response.Content.ReadAsStringAsync(ct);
        throw new InvalidOperationException(ExtrairErro(json, (int)response.StatusCode));
    }

    public async Task<AsaasPixQrCodeResponse> ObterQrCodePixAsync(string paymentId, CancellationToken ct = default)
    {
        GarantirConfiguracao();
        using var response = await _http.GetAsync($"payments/{Uri.EscapeDataString(paymentId)}/pixQrCode", ct);
        var json = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException(ExtrairErro(json, (int)response.StatusCode));
        return JsonSerializer.Deserialize<AsaasPixQrCodeResponse>(json, JsonOptions)
            ?? throw new InvalidOperationException("O Asaas não retornou os dados do QR Code PIX.");
    }

    private static string ExtrairErro(string json, int status)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Array)
            {
                var messages = errors.EnumerateArray()
                    .Select(e => e.TryGetProperty("description", out var d) ? d.GetString() : null)
                    .Where(x => !string.IsNullOrWhiteSpace(x));
                var joined = string.Join("; ", messages);
                if (!string.IsNullOrWhiteSpace(joined)) return $"Asaas (HTTP {status}): {joined}";
            }
        }
        catch { }
        return $"Falha na API do Asaas (HTTP {status}). Verifique os dados do cliente e as configurações da conta Sandbox.";
    }

    private static string SomenteDigitos(string? valor) => new((valor ?? string.Empty).Where(char.IsDigit).ToArray());
}

public sealed class AsaasCustomerResponse
{
    public string? Id { get; set; }
    public string? CpfCnpj { get; set; }
}
public sealed class AsaasPaymentListResponse { public List<AsaasPaymentResponse>? Data { get; set; } }
public sealed class AsaasPaymentResponse
{
    public string? Id { get; set; }
    public string? Status { get; set; }
    public string? BillingType { get; set; }
    public decimal Value { get; set; }
    public string? ExternalReference { get; set; }
    public string? Customer { get; set; }
}
public sealed class AsaasPixQrCodeResponse
{
    public string? EncodedImage { get; set; }
    public string? Payload { get; set; }
    public string? ExpirationDate { get; set; }

    public DateTime? ExpirationDateUtc
    {
        get
        {
            if (string.IsNullOrWhiteSpace(ExpirationDate))
                return null;

            if (DateTimeOffset.TryParse(
                    ExpirationDate,
                    System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.AssumeUniversal,
                    out var data))
                return data.UtcDateTime;

            return null;
        }
    }
}
