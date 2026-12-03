using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using System.Security.Cryptography;
using System.Text;
using System.ComponentModel.DataAnnotations;
using Repositorio;
using TechToysDominio;
using PlacasInfinity.Web.Services.Payments;

namespace PlacasInfinity.Web.Services;

public sealed class ItemCarrinhoInput
{
    public int ProdutoComercialId { get; set; }
    public int Quantidade { get; set; } = 1;
}

public sealed class CheckoutInput
{
    [Required, StringLength(100)] public string Nome { get; set; } = string.Empty;
    [Required, EmailAddress, StringLength(150)] public string Email { get; set; } = string.Empty;
    [Required, StringLength(18, MinimumLength = 11)] public string Documento { get; set; } = string.Empty;
    public string Telefone { get; set; } = string.Empty;
    [Required, StringLength(200)] public string Endereco { get; set; } = string.Empty;
    [Required, StringLength(100)] public string Cidade { get; set; } = string.Empty;
    [Required, StringLength(2, MinimumLength = 2)] public string Estado { get; set; } = string.Empty;
    [Required, StringLength(20)] public string CEP { get; set; } = string.Empty;
    public string? Observacoes { get; set; }
}

public sealed class LojaService(
    IDbContextFactory<MyDBContext> contextFactory,
    AsaasService asaasService,
    IOptions<AsaasOptions> asaasOptions,
    IOptions<LojaOptions> lojaOptions)
{
    public decimal? FreteFixo => lojaOptions.Value.FreteFixo;
    public bool FreteConfigurado => FreteFixo.HasValue && FreteFixo.Value >= 0m && FreteFixo.Value <= 10000m;
    // Chave opaca assinada: o ID sequencial do pedido, sozinho, nunca autoriza acesso.
    public string GerarChaveAcessoPedido(int vendaId)
    {
        var segredo = asaasOptions.Value.WebhookToken;
        if (string.IsNullOrWhiteSpace(segredo))
            throw new InvalidOperationException("Configure Asaas:WebhookToken para proteger o acesso aos pedidos.");
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(segredo));
        return Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes($"pedido:{vendaId}")));
    }

    public bool ValidarChaveAcessoPedido(int vendaId, string? chave)
    {
        if (string.IsNullOrWhiteSpace(chave) || chave.Length != 64) return false;
        try
        {
            var esperada = Convert.FromHexString(GerarChaveAcessoPedido(vendaId));
            var recebida = Convert.FromHexString(chave);
            return CryptographicOperations.FixedTimeEquals(esperada, recebida);
        }
        catch (FormatException) { return false; }
    }

    public async Task<List<ProdutoComercial>> ListarProdutosAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await db.ProdutoComercial.AsNoTracking()
            .Where(p => p.Disponivel)
            .OrderBy(p => p.Nome)
            .ToListAsync(cancellationToken);
    }

    public async Task<ProdutoComercial?> ObterProdutoAsync(int id, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await db.ProdutoComercial.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == id && p.Disponivel, cancellationToken);
    }

    public async Task<CheckoutInput?> ObterCheckoutClienteAsync(int usuarioComercialId, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var c = await db.Set<UsuarioComercial>().Where(u => u.Id == usuarioComercialId)
            .Select(u => u.Cliente).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        if (c is null) return null;
        return new CheckoutInput
        {
            Nome = c.Nome, Email = c.Email ?? string.Empty, Documento = c.Documento, Telefone = c.Telefone ?? string.Empty,
            Endereco = string.Join(", ", new[] { c.Endereco, c.Numero, c.Complemento, c.Bairro }.Where(x => !string.IsNullOrWhiteSpace(x))),
            Cidade = c.Cidade ?? string.Empty, Estado = c.Estado ?? string.Empty, CEP = c.CEP ?? string.Empty
        };
    }

    public async Task<int> CriarVendaAsync(CheckoutInput dados, IReadOnlyCollection<ItemCarrinhoInput> itens,
        int usuarioComercialId, CancellationToken cancellationToken = default)
    {
        if (usuarioComercialId <= 0)
            throw new UnauthorizedAccessException("É necessário estar autenticado para finalizar a compra.");
        if (itens.Count == 0) throw new InvalidOperationException("Adicione ao menos um produto.");
        if (string.IsNullOrWhiteSpace(dados.Nome) || dados.Nome.Trim().Length > 100 ||
            string.IsNullOrWhiteSpace(dados.Email) || dados.Email.Trim().Length > 150 ||
            !new EmailAddressAttribute().IsValid(dados.Email.Trim()))
            throw new InvalidOperationException("Informe nome e e-mail válidos.");
        if (string.IsNullOrWhiteSpace(dados.Endereco) || dados.Endereco.Trim().Length > 200 ||
            string.IsNullOrWhiteSpace(dados.Cidade) || dados.Cidade.Trim().Length > 100 ||
            string.IsNullOrWhiteSpace(dados.Estado) || dados.Estado.Trim().Length != 2 ||
            string.IsNullOrWhiteSpace(dados.CEP) || dados.CEP.Trim().Length > 20 ||
            (dados.Telefone?.Length ?? 0) > 20 || (dados.Observacoes?.Length ?? 0) > 1000)
            throw new InvalidOperationException("Confira os dados de endereço, telefone e observações.");

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var agrupados = itens.GroupBy(i => i.ProdutoComercialId)
            .Select(g => new ItemCarrinhoInput { ProdutoComercialId = g.Key, Quantidade = g.Sum(x => x.Quantidade) })
            .ToList();
        if (agrupados.Any(i => i.Quantidade is < 1 or > 50))
            throw new InvalidOperationException("A quantidade por produto deve estar entre 1 e 50.");

        var ids = agrupados.Select(i => i.ProdutoComercialId).ToList();
        var produtos = await db.ProdutoComercial
            .Where(p => ids.Contains(p.Id) && p.Disponivel)
            .ToDictionaryAsync(p => p.Id, cancellationToken);
        if (produtos.Count != ids.Count)
            throw new InvalidOperationException("Um ou mais produtos não estão mais disponíveis.");

        var email = dados.Email.Trim().ToLowerInvariant();
        var conta = await db.Set<UsuarioComercial>().Include(u => u.Cliente)
            .FirstOrDefaultAsync(u => u.Id == usuarioComercialId, cancellationToken)
            ?? throw new InvalidOperationException("Sua sessão expirou. Entre novamente.");
        var cliente = conta.Cliente;
        if (!string.Equals(cliente.Email, email, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("O e-mail do pedido deve corresponder ao e-mail da sua conta.");
        cliente.Nome = dados.Nome.Trim();
        cliente.Telefone = string.IsNullOrWhiteSpace(dados.Telefone) ? cliente.Telefone : dados.Telefone.Trim();
        // Mantém os dados básicos atualizados para preencher automaticamente as próximas compras.
        cliente.Endereco = dados.Endereco.Trim();
        // O checkout recebe o endereço completo em um único campo; evita concatenar
        // novamente número/complemento/bairro antigos no próximo preenchimento automático.
        cliente.Numero = null;
        cliente.Complemento = null;
        cliente.Bairro = null;
        cliente.Cidade = dados.Cidade.Trim();
        cliente.Estado = dados.Estado.Trim().ToUpperInvariant();
        cliente.CEP = dados.CEP.Trim();

        var documento = new string((dados.Documento ?? string.Empty).Where(char.IsDigit).ToArray());
        if (documento.Length == 11 && ValidarCpf(documento))
        {
            cliente.CPF = documento;
            cliente.CNPJ = null;
            cliente.TipoCliente = TipoCliente.PF;
        }
        else if (documento.Length == 14 && ValidarCnpj(documento))
        {
            cliente.CNPJ = documento;
            cliente.CPF = null;
            cliente.TipoCliente = TipoCliente.PJ;
        }
        else
        {
            throw new InvalidOperationException("Informe um CPF ou CNPJ válido para gerar o PIX.");
        }

        var freteFixo = lojaOptions.Value.FreteFixo;
        if (!freteFixo.HasValue || freteFixo.Value < 0m || freteFixo.Value > 10000m)
            throw new InvalidOperationException(
                "O frete ainda não foi configurado pela loja. Entre em contato com o atendimento.");

        var venda = new VendaComercial
        {
            Cliente = cliente,
            Data_Hora = DateTime.UtcNow,
            Status = StatusVendaComercial.AguardandoPagamento,
            Frete = freteFixo.Value,
            EnderecoEntrega = dados.Endereco.Trim(),
            CidadeEntrega = dados.Cidade.Trim(),
            EstadoEntrega = dados.Estado.Trim().ToUpperInvariant(),
            CEPEntrega = dados.CEP.Trim(),
            Observacoes = string.IsNullOrWhiteSpace(dados.Observacoes) ? null : dados.Observacoes.Trim()
        };

        foreach (var item in agrupados)
        {
            var produto = produtos[item.ProdutoComercialId];
            if (produto.Preco <= 0) throw new InvalidOperationException($"O produto {produto.Nome} possui preço inválido.");
            var subtotal = produto.Preco * item.Quantidade;
            venda.ItensVenda.Add(new VendaComercialItem
            {
                ProdutoComercial = produto,
                Quantidade = item.Quantidade,
                PrecoUnitario = produto.Preco,
                Subtotal = subtotal
            });
            venda.Subtotal += subtotal;
        }

        venda.Total = venda.Subtotal + venda.Frete - venda.Desconto;
        if (venda.Total <= 0 || venda.Total > 1_000_000m)
            throw new InvalidOperationException("O total do pedido está fora do limite permitido.");
        venda.Historico.Add(new ControleComercial
        {
            Status = StatusVendaComercial.AguardandoPagamento,
            DataHoraUtc = DateTime.UtcNow,
            Observacao = "Pedido recebido pela loja online."
        });
        venda.Pagamentos.Add(new Pagamento
        {
            Cliente = cliente,
            Valor = venda.Total,
            Status = StatusPagamento.Pendente,
            Metodo = "PIX",
            Provedor = "Asaas",
            StatusProvedor = "PENDING"
        });

        db.VendaComercial.Add(venda);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return venda.Id;
    }

    public async Task GerarCobrancaPixAsync(int vendaId, string? chaveAcesso, CancellationToken cancellationToken = default)
    {
        if (!ValidarChaveAcessoPedido(vendaId, chaveAcesso))
            throw new UnauthorizedAccessException("Acesso ao pedido não autorizado.");

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // Lock transacional do PostgreSQL: serializa tentativas concorrentes inclusive entre réplicas do Render.
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(73142, {vendaId})", cancellationToken);

        var venda = await db.VendaComercial
            .Include(v => v.Cliente)
            .Include(v => v.Pagamentos)
            .FirstOrDefaultAsync(v => v.Id == vendaId, cancellationToken)
            ?? throw new InvalidOperationException("Pedido não encontrado.");

        if (venda.Status == StatusVendaComercial.Cancelado)
            throw new InvalidOperationException("Este pedido foi cancelado e não aceita pagamento.");

        var pagamento = venda.Pagamentos.OrderByDescending(p => p.Id).FirstOrDefault()
            ?? throw new InvalidOperationException("Pagamento do pedido não encontrado.");

        if (venda.Pagamentos.Any(p => p.Status == StatusPagamento.Aprovado))
        {
            await transaction.CommitAsync(cancellationToken);
            return;
        }

        var expiracaoTratada = false;
        if ((pagamento.Status is StatusPagamento.Pendente or StatusPagamento.Cancelado) &&
            !string.IsNullOrWhiteSpace(pagamento.TransacaoExternaId))
        {
            // Nunca confia apenas na validade local do QR: consulta o estado real no provedor.
<<<<<<< HEAD
            var remoto = await asaasService.ObterCobrancaSeExistirAsync(pagamento.TransacaoExternaId, cancellationToken);
            if (remoto is null)
            {
                // O ID pode pertencer ao outro ambiente Asaas (Sandbox/Produção).
                // Não reutiliza QR nem ID remoto que não existe no ambiente atualmente configurado.
                pagamento.Status = StatusPagamento.Cancelado;
                pagamento.PixQrCodeBase64 = null;
                pagamento.PixCopiaECola = null;
                pagamento.PixExpiracaoUtc = null;
                await db.SaveChangesAsync(cancellationToken);

                pagamento = new Pagamento
                {
                    VendaComercialId = venda.Id,
                    ClienteId = venda.ClienteId,
                    Valor = venda.Total,
                    Status = StatusPagamento.Pendente,
                    Metodo = "PIX",
                    Provedor = "Asaas",
                    StatusProvedor = "PENDING"
                };
                db.Pagamento.Add(pagamento);
                await db.SaveChangesAsync(cancellationToken);
                expiracaoTratada = true;
            }
            else
            {
                if (!string.Equals(remoto.ExternalReference, $"venda-{venda.Id}", StringComparison.Ordinal) ||
                    remoto.Value != pagamento.Valor)
                    throw new InvalidOperationException("A cobrança consultada não corresponde ao valor e ao pedido registrados.");

                pagamento.StatusProvedor = remoto.Status;
                if (remoto.Status is "CONFIRMED" or "RECEIVED")
                {
                    ConfirmarPagamentoLocal(venda, pagamento);
                    await db.SaveChangesAsync(cancellationToken);
                    await transaction.CommitAsync(cancellationToken);
                    return;
                }

                if (remoto.Status is "PENDING" or "AWAITING_RISK_ANALYSIS")
                {
                    if (pagamento.Status != StatusPagamento.Pendente)
                        throw new InvalidOperationException("O status local e o status do Asaas divergem. A cobrança não será substituída automaticamente.");

                    if (pagamento.PixExpiracaoUtc.HasValue && pagamento.PixExpiracaoUtc.Value <= DateTime.UtcNow)
                    {
                        // QR expirado não é reutilizado: cancela a cobrança antiga e confirma o cancelamento no provedor.
                        await asaasService.CancelarCobrancaAsync(pagamento.TransacaoExternaId!, cancellationToken);
                        var aposCancelamento = await asaasService.ObterCobrancaAsync(pagamento.TransacaoExternaId!, cancellationToken);
                        if (aposCancelamento.Status != "DELETED")
                            throw new InvalidOperationException("O Asaas ainda não confirmou o cancelamento da cobrança expirada. Tente consultar novamente.");
                        pagamento.Status = StatusPagamento.Cancelado;
                        pagamento.StatusProvedor = aposCancelamento.Status;
                        pagamento.PixQrCodeBase64 = null;
                        pagamento.PixCopiaECola = null;
                        pagamento.PixExpiracaoUtc = null;
                        await db.SaveChangesAsync(cancellationToken);
                        pagamento = new Pagamento
                        {
                            VendaComercialId = venda.Id,
                            ClienteId = venda.ClienteId,
                            Valor = venda.Total,
                            Status = StatusPagamento.Pendente,
                            Metodo = "PIX",
                            Provedor = "Asaas",
                            StatusProvedor = "PENDING"
                        };
                        db.Pagamento.Add(pagamento);
                        await db.SaveChangesAsync(cancellationToken);
                        expiracaoTratada = true;
                    }
                    else
                    {
                        if (string.IsNullOrWhiteSpace(pagamento.PixQrCodeBase64) || string.IsNullOrWhiteSpace(pagamento.PixCopiaECola))
                            await ObterEPersistirQrCodeAsync(pagamento, cancellationToken);
                        await db.SaveChangesAsync(cancellationToken);
                        await transaction.CommitAsync(cancellationToken);
                        return;
                    }
                }

                if (!expiracaoTratada)
                {
                    if (remoto.Status is not ("OVERDUE" or "DELETED"))
                        throw new InvalidOperationException($"O Asaas retornou o status {remoto.Status ?? "desconhecido"}. Nenhuma nova cobrança foi criada.");

                    pagamento.Status = StatusPagamento.Cancelado;
=======
            var remoto = await asaasService.ObterCobrancaAsync(pagamento.TransacaoExternaId, cancellationToken);
            if (!string.Equals(remoto.ExternalReference, $"venda-{venda.Id}", StringComparison.Ordinal) ||
                remoto.Value != pagamento.Valor)
                throw new InvalidOperationException("A cobrança consultada não corresponde ao valor e ao pedido registrados.");

            pagamento.StatusProvedor = remoto.Status;
            if (remoto.Status is "CONFIRMED" or "RECEIVED")
            {
                ConfirmarPagamentoLocal(venda, pagamento);
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return;
            }

            if (remoto.Status is "PENDING" or "AWAITING_RISK_ANALYSIS")
            {
                if (pagamento.Status != StatusPagamento.Pendente)
                    throw new InvalidOperationException("O status local e o status do Asaas divergem. A cobrança não será substituída automaticamente.");

                if (pagamento.PixExpiracaoUtc.HasValue && pagamento.PixExpiracaoUtc.Value <= DateTime.UtcNow)
                {
                    // QR expirado não é reutilizado: cancela a cobrança antiga e confirma o cancelamento no provedor.
                    await asaasService.CancelarCobrancaAsync(pagamento.TransacaoExternaId!, cancellationToken);
                    var aposCancelamento = await asaasService.ObterCobrancaAsync(pagamento.TransacaoExternaId!, cancellationToken);
                    if (aposCancelamento.Status != "DELETED")
                        throw new InvalidOperationException("O Asaas ainda não confirmou o cancelamento da cobrança expirada. Tente consultar novamente.");
                    pagamento.Status = StatusPagamento.Cancelado;
                    pagamento.StatusProvedor = aposCancelamento.Status;
>>>>>>> origin/main
                    pagamento.PixQrCodeBase64 = null;
                    pagamento.PixCopiaECola = null;
                    pagamento.PixExpiracaoUtc = null;
                    await db.SaveChangesAsync(cancellationToken);
<<<<<<< HEAD

                    // Preserva o registro anterior e cria uma nova tentativa vinculada à mesma venda.
=======
>>>>>>> origin/main
                    pagamento = new Pagamento
                    {
                        VendaComercialId = venda.Id,
                        ClienteId = venda.ClienteId,
                        Valor = venda.Total,
                        Status = StatusPagamento.Pendente,
                        Metodo = "PIX",
                        Provedor = "Asaas",
                        StatusProvedor = "PENDING"
                    };
                    db.Pagamento.Add(pagamento);
                    await db.SaveChangesAsync(cancellationToken);
<<<<<<< HEAD
                }
=======
                    expiracaoTratada = true;
                }
                else
                {
                    if (string.IsNullOrWhiteSpace(pagamento.PixQrCodeBase64) || string.IsNullOrWhiteSpace(pagamento.PixCopiaECola))
                        await ObterEPersistirQrCodeAsync(pagamento, cancellationToken);
                    await db.SaveChangesAsync(cancellationToken);
                    await transaction.CommitAsync(cancellationToken);
                    return;
                }
            }

            if (!expiracaoTratada)
            {
                if (remoto.Status is not ("OVERDUE" or "DELETED"))
                    throw new InvalidOperationException($"O Asaas retornou o status {remoto.Status ?? "desconhecido"}. Nenhuma nova cobrança foi criada.");

                pagamento.Status = StatusPagamento.Cancelado;
                pagamento.PixQrCodeBase64 = null;
                pagamento.PixCopiaECola = null;
                pagamento.PixExpiracaoUtc = null;
                await db.SaveChangesAsync(cancellationToken);

                // Preserva o registro anterior e cria uma nova tentativa vinculada à mesma venda.
                pagamento = new Pagamento
                {
                    VendaComercialId = venda.Id,
                    ClienteId = venda.ClienteId,
                    Valor = venda.Total,
                    Status = StatusPagamento.Pendente,
                    Metodo = "PIX",
                    Provedor = "Asaas",
                    StatusProvedor = "PENDING"
                };
                db.Pagamento.Add(pagamento);
                await db.SaveChangesAsync(cancellationToken);
>>>>>>> origin/main
            }
        }
        else if (pagamento.Status != StatusPagamento.Pendente)
        {
            // Não reabre pagamento recusado/estornado/cancelado sem consulta confiável ao registro anterior.
            throw new InvalidOperationException("A última tentativa de pagamento não está pendente. Atualize o pedido para consultar sua situação.");
        }

<<<<<<< HEAD
        if (!string.IsNullOrWhiteSpace(venda.Cliente.AsaasCustomerId) &&
            !await asaasService.ClienteExisteAsync(venda.Cliente.AsaasCustomerId, venda.Cliente.Documento, cancellationToken))
        {
            // IDs de clientes não são compartilhados entre Sandbox e Produção.
            // Descarta apenas o vínculo remoto inválido; os dados locais do cliente são preservados.
            venda.Cliente.AsaasCustomerId = null;
            await db.SaveChangesAsync(cancellationToken);
        }

=======
>>>>>>> origin/main
        if (string.IsNullOrWhiteSpace(venda.Cliente.AsaasCustomerId))
        {
            var customerId = await asaasService.CriarClienteAsync(venda.Cliente, cancellationToken);
            venda.Cliente.AsaasCustomerId = customerId;
            await db.SaveChangesAsync(cancellationToken);
        }

        if (string.IsNullOrWhiteSpace(pagamento.TransacaoExternaId))
        {
            // Reconcilia cobranças que o Asaas pode ter criado antes de uma falha/timeout HTTP.
            // IDs já vinculados a tentativas anteriores nunca são reutilizados nesta tentativa.
            var idsConhecidos = venda.Pagamentos
                .Where(p => !string.IsNullOrWhiteSpace(p.TransacaoExternaId))
                .Select(p => p.TransacaoExternaId!)
                .ToHashSet(StringComparer.Ordinal);
            var cobrancasRemotas = await asaasService.ListarCobrancasPorReferenciaAsync(
                $"venda-{venda.Id}", cancellationToken);
            var recuperavel = cobrancasRemotas
                .Where(c => !string.IsNullOrWhiteSpace(c.Id) && !idsConhecidos.Contains(c.Id) &&
                            c.Value == pagamento.Valor &&
                            string.Equals(c.ExternalReference, $"venda-{venda.Id}", StringComparison.Ordinal))
                .OrderByDescending(c => c.Status is "CONFIRMED" or "RECEIVED")
                .FirstOrDefault(c => c.Status is "PENDING" or "CONFIRMED" or "RECEIVED");

            if (recuperavel is not null)
            {
                pagamento.TransacaoExternaId = recuperavel.Id;
                pagamento.StatusProvedor = recuperavel.Status;
                if (recuperavel.Status is "CONFIRMED" or "RECEIVED")
                {
                    ConfirmarPagamentoLocal(venda, pagamento);
                    await db.SaveChangesAsync(cancellationToken);
                    await transaction.CommitAsync(cancellationToken);
                    return;
                }
                await db.SaveChangesAsync(cancellationToken);
            }
            else
            {
                var hojeBrasil = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow,
                    TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo"));
                var cobranca = await asaasService.CriarCobrancaPixAsync(
                    venda.Cliente.AsaasCustomerId!, venda.Id, pagamento.Valor,
                    DateOnly.FromDateTime(hojeBrasil.AddDays(1)), cancellationToken);
                if (string.IsNullOrWhiteSpace(cobranca.Id))
                    throw new InvalidOperationException("O Asaas criou uma resposta sem ID de cobrança.");
                pagamento.TransacaoExternaId = cobranca.Id;
                pagamento.StatusProvedor = cobranca.Status ?? "PENDING";
                await db.SaveChangesAsync(cancellationToken);
            }
        }

        // Persiste o ID remoto antes de buscar o QR. Se o endpoint do QR falhar,
        // a próxima tentativa reutiliza a mesma cobrança em vez de criar outra.
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        if (pagamento.Status == StatusPagamento.Pendente &&
            (string.IsNullOrWhiteSpace(pagamento.PixQrCodeBase64) || string.IsNullOrWhiteSpace(pagamento.PixCopiaECola)))
        {
            await ObterEPersistirQrCodeAsync(pagamento, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task ObterEPersistirQrCodeAsync(Pagamento pagamento, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(pagamento.TransacaoExternaId))
            throw new InvalidOperationException("A cobrança ainda não possui identificador no Asaas.");
        var qr = await asaasService.ObterQrCodePixAsync(pagamento.TransacaoExternaId, ct);
        var imagem = qr.EncodedImage?.Trim();
        if (!string.IsNullOrWhiteSpace(imagem) && imagem.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase))
            imagem = imagem[(imagem.IndexOf(',') + 1)..];
        if (string.IsNullOrWhiteSpace(imagem) || string.IsNullOrWhiteSpace(qr.Payload))
            throw new InvalidOperationException("O Asaas criou a cobrança, mas ainda não disponibilizou a imagem e o código PIX.");
        try { _ = Convert.FromBase64String(imagem); }
        catch (FormatException) { throw new InvalidOperationException("O Asaas retornou uma imagem de QR Code inválida."); }
        if (imagem.Length > 100000 || qr.Payload.Trim().Length > 2000)
            throw new InvalidOperationException("Os dados do QR Code excederam o limite permitido para armazenamento.");
        pagamento.PixQrCodeBase64 = imagem;
        pagamento.PixCopiaECola = qr.Payload.Trim();
        pagamento.PixExpiracaoUtc = qr.ExpirationDateUtc;
    }

    private static void ConfirmarPagamentoLocal(VendaComercial venda, Pagamento pagamento)
    {
        pagamento.Status = StatusPagamento.Aprovado;
        pagamento.DataConfirmacaoUtc ??= DateTime.UtcNow;
        if (venda.Status == StatusVendaComercial.AguardandoPagamento)
        {
            venda.Status = StatusVendaComercial.Pago;
            venda.Historico.Add(new ControleComercial
            {
                Status = StatusVendaComercial.Pago,
                DataHoraUtc = DateTime.UtcNow,
                Observacao = "Pagamento PIX confirmado pelo Asaas."
            });
        }
    }

    public async Task<(VendaComercial? Venda, Pagamento? Pagamento)> ObterPedidoPagamentoAsync(
        int vendaId, string? chaveAcesso, int? usuarioComercialId = null, CancellationToken cancellationToken = default)
    {
        if (!ValidarChaveAcessoPedido(vendaId, chaveAcesso))
            return (null, null);
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var venda = await db.VendaComercial.AsNoTracking()
            .Include(v => v.ItensVenda).ThenInclude(i => i.ProdutoComercial)
            .Include(v => v.Pagamentos)
            .Include(v => v.Historico)
            .FirstOrDefaultAsync(v => v.Id == vendaId, cancellationToken);
        if (venda is not null && usuarioComercialId.HasValue &&
            !await db.Set<UsuarioComercial>().AnyAsync(u => u.Id == usuarioComercialId.Value && u.ClienteId == venda.ClienteId, cancellationToken))
            return (null, null);
        return (venda, venda?.Pagamentos
            .OrderByDescending(p => p.Status == StatusPagamento.Aprovado)
            .ThenByDescending(p => p.Id)
            .FirstOrDefault());
    }


    private static bool ValidarCpf(string cpf)
    {
        if (cpf.Length != 11 || cpf.Distinct().Count() == 1) return false;
        static int Digito(string s, int pesoInicial)
        {
            var soma = 0;
            for (var i = 0; i < s.Length; i++) soma += (s[i] - '0') * (pesoInicial - i);
            var resto = soma % 11;
            return resto < 2 ? 0 : 11 - resto;
        }
        return Digito(cpf[..9], 10) == cpf[9] - '0' &&
               Digito(cpf[..10], 11) == cpf[10] - '0';
    }

    private static bool ValidarCnpj(string cnpj)
    {
        if (cnpj.Length != 14 || cnpj.Distinct().Count() == 1) return false;
        static int Calcular(string valor, int[] pesos)
        {
            var soma = 0;
            for (var i = 0; i < pesos.Length; i++) soma += (valor[i] - '0') * pesos[i];
            var resto = soma % 11;
            return resto < 2 ? 0 : 11 - resto;
        }
        var primeiro = Calcular(cnpj[..12], new[] { 5,4,3,2,9,8,7,6,5,4,3,2 });
        var segundo = Calcular(cnpj[..12] + primeiro, new[] { 6,5,4,3,2,9,8,7,6,5,4,3,2 });
        return primeiro == cnpj[12] - '0' && segundo == cnpj[13] - '0';
    }
}
