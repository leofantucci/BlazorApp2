using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Microsoft.Extensions.Options;
using Repositorio;
using TechToysDominio;

namespace PlacasInfinity.Web.Services.Payments;

public sealed class AsaasWebhookService(
    IDbContextFactory<MyDBContext> contextFactory,
    IOptions<AsaasOptions> options,
    AsaasService asaasService,
    ILogger<AsaasWebhookService> logger)
{
    public bool ValidarToken(string? recebido)
    {
        var esperado = options.Value.WebhookToken;
        if (string.IsNullOrWhiteSpace(esperado) || string.IsNullOrWhiteSpace(recebido)) return false;
        var a = Encoding.UTF8.GetBytes(esperado);
        var b = Encoding.UTF8.GetBytes(recebido);
        return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
    }

    public async Task ProcessarAsync(string json, CancellationToken ct = default)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var eventId = GetString(root, "id");
        var eventName = GetString(root, "event");
        if (string.IsNullOrWhiteSpace(eventId) || string.IsNullOrWhiteSpace(eventName))
            throw new InvalidOperationException("Webhook sem identificador ou tipo de evento.");
        if (!root.TryGetProperty("payment", out var payment) || payment.ValueKind != JsonValueKind.Object)
            throw new InvalidOperationException("Webhook sem objeto payment.");

        var paymentId = GetString(payment, "id");
        var externalReference = GetString(payment, "externalReference");
        var status = GetString(payment, "status") ?? eventName;
        var value = payment.TryGetProperty("value", out var valueElement) && valueElement.TryGetDecimal(out var parsedValue)
            ? parsedValue : (decimal?)null;
        if (string.IsNullOrWhiteSpace(paymentId)) throw new InvalidOperationException("Webhook sem ID de cobrança.");
        if (string.IsNullOrWhiteSpace(externalReference) ||
            !externalReference.StartsWith("venda-", StringComparison.Ordinal))
            throw new InvalidOperationException("Webhook sem referência externa válida.");
        if (!value.HasValue || value.Value <= 0)
            throw new InvalidOperationException("Webhook sem valor de cobrança válido.");
        if (eventName is not ("PAYMENT_CONFIRMED" or "PAYMENT_RECEIVED" or "PAYMENT_DELETED" or
            "PAYMENT_REFUNDED" or "PAYMENT_PARTIALLY_REFUNDED"))
            throw new InvalidOperationException("Tipo de evento Asaas não permitido.");
        var statusEsperado = eventName switch
        {
            "PAYMENT_CONFIRMED" => "CONFIRMED",
            "PAYMENT_RECEIVED" => "RECEIVED",
            "PAYMENT_DELETED" => "DELETED",
            "PAYMENT_REFUNDED" => "REFUNDED",
            "PAYMENT_PARTIALLY_REFUNDED" => "PARTIALLY_REFUNDED",
            _ => string.Empty
        };
        if (!string.Equals(status, statusEsperado, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Status da cobrança incompatível com o evento recebido.");

        await using var db = await contextFactory.CreateDbContextAsync(ct);
        if (await db.AsaasWebhookEventos.AnyAsync(e => e.EventoExternoId == eventId, ct)) return;

        // O webhook é autenticado pelo token, mas o estado financeiro é conferido diretamente no Asaas.
        var remoto = await asaasService.ObterCobrancaAsync(paymentId, ct);
        var statusRemotoCompativel = statusEsperado switch
        {
            "CONFIRMED" => remoto.Status is "CONFIRMED" or "RECEIVED",
            "RECEIVED" => remoto.Status == "RECEIVED",
            "DELETED" => remoto.Status == "DELETED",
            "REFUNDED" => remoto.Status == "REFUNDED",
            "PARTIALLY_REFUNDED" => remoto.Status == "PARTIALLY_REFUNDED",
            _ => false
        };
        if (!string.Equals(remoto.ExternalReference, externalReference, StringComparison.Ordinal) ||
            remoto.Value != value.Value || !statusRemotoCompativel)
            throw new InvalidOperationException("A consulta ao Asaas não confirmou os dados financeiros do webhook.");

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        db.AsaasWebhookEventos.Add(new AsaasWebhookEvento
        {
            EventoExternoId = eventId,
            TipoEvento = eventName,
            PagamentoExternoId = paymentId,
            RecebidoEmUtc = DateTime.UtcNow,
            Processado = false
        });

        var registro = await db.Pagamento
            .Include(p => p.VendaComercial)
            .FirstOrDefaultAsync(p => p.TransacaoExternaId == paymentId, ct);

        if (registro is not null)
        {
            // Compartilha o mesmo lock da recuperação de PIX e serializa eventos distintos da mesma venda.
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock(73142, {registro.VendaComercialId})", ct);
            await db.Entry(registro).ReloadAsync(ct);
            await db.Entry(registro.VendaComercial).ReloadAsync(ct);

            if (!string.Equals(externalReference, $"venda-{registro.VendaComercialId}", StringComparison.Ordinal))
                throw new InvalidOperationException("A referência externa do webhook não corresponde à venda.");
            if (value.HasValue && value.Value != registro.Valor)
                throw new InvalidOperationException("O valor informado pelo webhook não corresponde ao pagamento registrado.");

            registro.StatusProvedor = remoto.Status ?? status;
            // Persistir somente metadados necessários; o payload bruto pode conter dados pessoais.
            registro.PayloadRetorno = JsonSerializer.Serialize(new { id = paymentId, status, evento = eventName });
            switch (eventName)
            {
                case "PAYMENT_CONFIRMED":
                case "PAYMENT_RECEIVED":
                    // Ambos representam pagamento confirmado pelo provedor; não aguardar evento secundário.
                    registro.Status = StatusPagamento.Aprovado;
                    registro.DataConfirmacaoUtc ??= DateTime.UtcNow;
                    if (registro.VendaComercial.Status == StatusVendaComercial.AguardandoPagamento)
                    {
                        registro.VendaComercial.Status = StatusVendaComercial.Pago;
                        registro.VendaComercial.Historico.Add(new ControleComercial
                        {
                            Status = StatusVendaComercial.Pago,
                            DataHoraUtc = DateTime.UtcNow,
                            Observacao = "Pagamento PIX confirmado pelo Asaas."
                        });
                    }
                    break;
                case "PAYMENT_DELETED":
                    if (registro.Status == StatusPagamento.Pendente)
                    {
                        registro.Status = StatusPagamento.Cancelado;
                        registro.VendaComercial.Historico.Add(new ControleComercial
                        {
                            Status = registro.VendaComercial.Status,
                            DataHoraUtc = DateTime.UtcNow,
                            Observacao = "Cobrança PIX cancelada no Asaas; pedido mantido para nova tentativa de pagamento."
                        });
                    }
                    break;
                case "PAYMENT_REFUNDED":
                    registro.Status = StatusPagamento.Estornado;
                    registro.VendaComercial.Historico.Add(new ControleComercial
                    {
                        Status = registro.VendaComercial.Status,
                        DataHoraUtc = DateTime.UtcNow,
                        Observacao = "Estorno integral confirmado pelo Asaas."
                    });
                    break;
                case "PAYMENT_PARTIALLY_REFUNDED":
                    // O enum interno não possui estorno parcial; o status do provedor e o histórico preservam o evento.
                    registro.VendaComercial.Historico.Add(new ControleComercial
                    {
                        Status = registro.VendaComercial.Status,
                        DataHoraUtc = DateTime.UtcNow,
                        Observacao = "Estorno parcial registrado pelo Asaas."
                    });
                    break;
                case "PAYMENT_CREDIT_CARD_CAPTURE_REFUSED":
                    registro.Status = StatusPagamento.Recusado;
                    break;
            }
        }
        else
        {
            logger.LogWarning("Webhook Asaas {EventId}: cobrança {PaymentId} não encontrada no banco local.", eventId, paymentId);
            // Retorna erro ao Asaas para que ele tente entregar novamente após a conciliação.
            throw new InvalidOperationException("Cobrança do webhook ainda não localizada no banco local.");
        }

        var evento = db.AsaasWebhookEventos.Local.First(e => e.EventoExternoId == eventId);
        evento.Processado = true;
        try
        {
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            await transaction.RollbackAsync(ct);
            // O Asaas pode reenviar o mesmo evento simultaneamente; índice único garante idempotência.
            logger.LogInformation("Evento Asaas duplicado ignorado: {EventId}.", eventId);
        }
    }

    private static string? GetString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
