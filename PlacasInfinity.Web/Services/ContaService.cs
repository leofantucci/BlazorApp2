using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using Repositorio;
using TechToysDominio;
using Npgsql;

namespace PlacasInfinity.Web.Services;

public sealed class ContaService(
    IDbContextFactory<MyDBContext> factory,
    IPasswordHasher<Usuario> hasher)
{
    public async Task<UsuarioComercial?> ObterUsuarioAsync(int id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Set<UsuarioComercial>().Include(x => x.Cliente)
            .FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public async Task<bool> RegistrarAsync(string nome, string email, string senha, string telefone, bool aceitouTermos,
        CancellationToken ct = default)
    {
        nome ??= string.Empty; email ??= string.Empty; senha ??= string.Empty; telefone ??= string.Empty;
        email = email.Trim().ToLowerInvariant();
        if (!aceitouTermos) return false;
        if (string.IsNullOrWhiteSpace(nome) || nome.Trim().Length > 100 ||
            !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(email) || email.Length > 150 ||
            senha.Length < 8 || senha.Length > 128 || (telefone?.Length ?? 0) > 20)
            return false;

        await using var db = await factory.CreateDbContextAsync(ct);
        if (await db.Set<Usuario>().AnyAsync(x => x.Login.ToLower() == email, ct))
            return false;

        var cliente = new Cliente
        {
            Nome = nome.Trim(), Email = email,
            Telefone = string.IsNullOrWhiteSpace(telefone) ? null : telefone.Trim(),
            TipoCliente = TipoCliente.PF,
            AceiteTermosEmUtc = DateTime.UtcNow,
            VersaoTermosAceita = "2026-12-04"
        };
        var usuario = new UsuarioComercial
        {
            Login = email, Role = "cliente", Cliente = cliente
        };
        usuario.SenhaHash = hasher.HashPassword(usuario, senha);
        db.Set<UsuarioComercial>().Add(usuario);
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Dois cadastros simultâneos com o mesmo e-mail: o índice único do banco é a autoridade final.
            return false;
        }
    }

    public async Task<UsuarioComercial?> AutenticarAsync(string email, string senha, CancellationToken ct = default)
    {
        email ??= string.Empty; senha ??= string.Empty;
        email = email.Trim().ToLowerInvariant();
        if (email.Length == 0 || senha.Length == 0 ||
            !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(email) || email.Length > 150)
            return null;
        await using var db = await factory.CreateDbContextAsync(ct);
        var usuario = await db.Set<UsuarioComercial>().Include(x => x.Cliente)
            .FirstOrDefaultAsync(x => x.Login.ToLower() == email, ct);
        if (usuario is null || !usuario.Ativo || usuario.ExcluidoEm is not null || usuario.SenhaHash is null) return null;
        var result = hasher.VerifyHashedPassword(usuario, usuario.SenhaHash, senha);
        return result == PasswordVerificationResult.Failed ? null : usuario;
    }

    public async Task AtualizarClienteAsync(int usuarioId, Cliente dados, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var usuario = await db.Set<UsuarioComercial>().Include(x => x.Cliente)
            .FirstOrDefaultAsync(x => x.Id == usuarioId, ct)
            ?? throw new InvalidOperationException("Conta não encontrada.");
        var c = usuario.Cliente;
        c.Nome = dados.Nome.Trim(); c.NomeFantasia = dados.NomeFantasia;
        c.TipoCliente = dados.TipoCliente; c.CPF = dados.CPF; c.CNPJ = dados.CNPJ;
        c.Telefone = dados.Telefone; c.Endereco = dados.Endereco; c.Numero = dados.Numero;
        c.Complemento = dados.Complemento; c.Bairro = dados.Bairro; c.Cidade = dados.Cidade;
        c.Estado = dados.Estado?.ToUpperInvariant(); c.CEP = dados.CEP;
        await db.SaveChangesAsync(ct);
    }

    public async Task<Cliente?> ObterClienteAsync(int usuarioId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Set<UsuarioComercial>().Where(x => x.Id == usuarioId)
            .Select(x => x.Cliente).AsNoTracking().FirstOrDefaultAsync(ct);
    }

    public async Task<object?> ObterExportacaoDadosAsync(int usuarioId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);

        // Primeiro resolve o vínculo usuário -> cliente; nenhum ID vindo da URL/formulário
        // é aceito como substituto da identidade autenticada.
        var conta = await db.Set<UsuarioComercial>()
            .AsNoTracking()
            .Where(u => u.Id == usuarioId)
            .Select(u => new
            {
                u.Login,
                ClienteId = u.Cliente.Id,
                Cliente = new
                {
                    u.Cliente.Nome,
                    u.Cliente.NomeFantasia,
                    TipoPessoa = u.Cliente.TipoCliente,
                    u.Cliente.CPF,
                    u.Cliente.CNPJ,
                    u.Cliente.Email,
                    u.Cliente.Telefone,
                    u.Cliente.Endereco,
                    u.Cliente.Numero,
                    u.Cliente.Complemento,
                    u.Cliente.Bairro,
                    u.Cliente.Cidade,
                    u.Cliente.Estado,
                    u.Cliente.CEP
                }
            })
            .FirstOrDefaultAsync(ct);

        if (conta is null) return null;

        var pedidos = await db.VendaComercial
            .AsNoTracking()
            .Where(v => v.ClienteId == conta.ClienteId)
            .OrderByDescending(v => v.Data_Hora)
            .Select(v => new
            {
                v.Id,
                v.Data_Hora,
                v.Status,
                v.EnderecoEntrega,
                v.CidadeEntrega,
                v.EstadoEntrega,
                v.CEPEntrega,
                v.Subtotal,
                v.Frete,
                v.Desconto,
                v.Total,
                Itens = v.ItensVenda.Select(i => new
                {
                    Produto = i.ProdutoComercial.Nome,
                    i.Quantidade,
                    i.PrecoUnitario,
                    i.Subtotal
                }).ToList(),
                Pagamentos = v.Pagamentos.Select(pg => new
                {
                    pg.DataHora,
                    pg.Valor,
                    pg.Status,
                    pg.Metodo,
                    pg.Provedor,
                    pg.DataConfirmacaoUtc
                }).ToList()
            })
            .ToListAsync(ct);

        return new
        {
            ExportadoEmUtc = DateTime.UtcNow,
            IdentificacaoDaConta = conta.Login,
            DadosCadastrais = conta.Cliente,
            Pedidos = pedidos,
            InformacoesSobreCompartilhamento = new[]
            {
                "Asaas: dados necessários à identificação do pagador e ao processamento/acompanhamento da cobrança, conforme a operação.",
                "Render: infraestrutura de hospedagem e processamento da aplicação.",
                "NeonDB: infraestrutura de banco de dados PostgreSQL."
            }
        };
    }

    public async Task<List<VendaComercial>> ListarPedidosAsync(int usuarioId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.VendaComercial.AsNoTracking()
            .Where(v => db.Set<UsuarioComercial>().Any(u => u.Id == usuarioId && u.ClienteId == v.ClienteId))
            .Include(v => v.ItensVenda).ThenInclude(i => i.ProdutoComercial)
            .Include(v => v.Pagamentos)
            .Include(v => v.Historico)
            .OrderByDescending(v => v.Data_Hora).ToListAsync(ct);
    }


    public async Task<(bool Sucesso, string Motivo)> ExcluirContaAsync(int usuarioId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var usuario = await db.Set<UsuarioComercial>().Include(x => x.Cliente)
            .FirstOrDefaultAsync(x => x.Id == usuarioId, ct);
        if (usuario is null) return (false, "Conta não encontrada.");
        var clienteId = usuario.ClienteId;
        if (clienteId is null) return (false, "Cadastro de cliente não encontrado.");
        var pedidos = await db.VendaComercial.Where(v => v.ClienteId == clienteId).Include(v => v.Pagamentos).ToListAsync(ct);
        if (pedidos.Any(v => (v.Status == StatusVendaComercial.EmProducao || v.Status == StatusVendaComercial.Enviado) &&
            v.Pagamentos.Any(p => p.Status == StatusPagamento.Aprovado)))
            return (false, "Há pedido pago em produção ou transporte. Aguarde a entrega ou entre em contato com o suporte.");

        var temVinculos = pedidos.Count > 0 || await db.Pagamento.AnyAsync(p => p.ClienteId == clienteId, ct) ||
            await db.PlacaNFC.AnyAsync(p => p.ClienteId == clienteId, ct);
        if (!temVinculos)
        {
            db.Set<UsuarioComercial>().Remove(usuario); // cascade remove Cliente quando sem vínculos
            await db.SaveChangesAsync(ct);
            return (true, "Conta excluída.");
        }

        usuario.Ativo = false; usuario.ExcluidoEm = DateTime.UtcNow;
        usuario.SenhaHash = null; usuario.Senha = string.Empty;
        usuario.Login = $"excluido_{usuario.Id}@anonimizado.local";
        var c = usuario.Cliente;
        c.Nome = "Usuário excluído"; c.NomeFantasia = null; c.Email = null; c.Telefone = null;
        c.Endereco = null; c.Numero = null; c.Complemento = null; c.Bairro = null; c.Cidade = null;
        c.Estado = null; c.CEP = null; c.CPF = null; c.CNPJ = null; c.AsaasCustomerId = null;
        await db.SaveChangesAsync(ct);
        return (true, "Conta desativada e dados pessoais anonimizados.");
    }

    public static ClaimsPrincipal CriarPrincipal(UsuarioComercial usuario)
    {
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, usuario.Id.ToString()),
            new Claim(ClaimTypes.Name, usuario.Cliente?.Nome ?? usuario.Login),
            new Claim(ClaimTypes.Email, usuario.Login),
            new Claim(ClaimTypes.Role, "cliente")
        };
        return new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
    }
}
