using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using System.Security.Claims;
using System.Text.Json;
using TechToysDominio;
using PlacasInfinity.Web.Components;
using Repositorio;
using PlacasInfinity.Web.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;
using PlacasInfinity.Web.Services.Payments;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;

DatabaseEnvironment.Load();

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.ForwardLimit = 1;

    // Só confia em proxies explicitamente cadastrados. Não limpar KnownProxies/
    // KnownNetworks: isso faria a aplicação aceitar X-Forwarded-* de qualquer origem.
    var trustedProxyIps = Environment.GetEnvironmentVariable("TRUSTED_PROXY_IPS");
    if (!string.IsNullOrWhiteSpace(trustedProxyIps))
    {
        foreach (var value in trustedProxyIps.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (System.Net.IPAddress.TryParse(value, out var proxyIp))
                options.KnownProxies.Add(proxyIp);
            else
                throw new InvalidOperationException("TRUSTED_PROXY_IPS contém um endereço IP inválido.");
        }
    }
});

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/conta";
        options.AccessDeniedPath = "/conta";
        options.Cookie.Name = "PlacasInfinity.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
            ? CookieSecurePolicy.SameAsRequest
            : CookieSecurePolicy.Always;
        options.ExpireTimeSpan = TimeSpan.FromDays(14);
        options.SlidingExpiration = true;
    });
builder.Services.AddAntiforgery(options =>
{
    options.Cookie.Name = "PlacasInfinity.Antiforgery";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
        ? CookieSecurePolicy.SameAsRequest
        : CookieSecurePolicy.Always;
});
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("account", context => RateLimitPartition.GetFixedWindowLimiter(
        partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        factory: _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 10,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
            AutoReplenishment = true
        }));
});
builder.Services.AddScoped<IPasswordHasher<Usuario>, PasswordHasher<Usuario>>();

// Banco de dados compartilhado com o Gestão Infinity
var connectionString = ConnectionStringResolver.Resolve(
    Environment.GetEnvironmentVariable("DATABASE_URL"),
    builder.Configuration.GetConnectionString("DefaultConnection"),
    requireSsl: builder.Environment.IsProduction());

if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException(
        "Connection string não encontrada. Defina a variável DATABASE_URL.");
}

builder.Services.AddDbContextFactory<MyDBContext>(
    options => options.UseNpgsql(connectionString),
    ServiceLifetime.Scoped);
builder.Services.AddScoped<LojaService>();
builder.Services.AddScoped<ContaService>();
builder.Services.AddScoped<CarrinhoState>();
builder.Services.AddOptions<AsaasOptions>()
    .Bind(builder.Configuration.GetSection("Asaas"))
    .Validate(options =>
    {
        if (!builder.Environment.IsProduction()) return true;
        return !string.IsNullOrWhiteSpace(options.ApiKey) &&
               options.BaseUrl.TrimEnd('/').Equals("https://api.asaas.com/v3", StringComparison.OrdinalIgnoreCase) &&
               !string.IsNullOrWhiteSpace(options.WebhookToken) &&
               options.WebhookToken.Length >= 32 &&
               !options.WebhookToken.Any(char.IsWhiteSpace);
    }, "Em Production, configure uma API Key Asaas de produção, BaseUrl https://api.asaas.com/v3/ e WebhookToken aleatório com pelo menos 32 caracteres.")
    .ValidateOnStart();
builder.Services.Configure<LojaOptions>(
    builder.Configuration.GetSection("Loja"));

builder.Services.AddHttpClient<AsaasService>();
builder.Services.AddHttpClient("ProductImages", client =>
{
    client.Timeout = TimeSpan.FromSeconds(15);
    client.DefaultRequestHeaders.UserAgent.ParseAdd("PlacasInfinity-ImageProxy/1.0");
});
builder.Services.AddScoped<AsaasWebhookService>();
// O key ring é compartilhado pelo PostgreSQL/Neon, sem depender de disco persistente.
var dataProtectionRepository = new PostgresXmlRepository(connectionString);
builder.Services.AddDataProtection()
    .SetApplicationName("PlacasInfinity");
builder.Services.Configure<KeyManagementOptions>(options =>
{
    options.XmlRepository = dataProtectionRepository;
});

// Cria somente a tabela auxiliar do Data Protection, se ainda não existir.
// As tabelas e os dados comerciais existentes não são modificados por esta operação.
await PostgresXmlRepository.EnsureTableAsync(connectionString);

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseStatusCodePagesWithReExecute(
    "/not-found",
    createScopeForStatusCodePages: true);

app.UseForwardedHeaders();
app.UseRouting();
app.UseRateLimiter();
app.UseHttpsRedirection();
app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["X-Frame-Options"] = "DENY";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    context.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
    if (!app.Environment.IsDevelopment())
        context.Response.Headers["Strict-Transport-Security"] = "max-age=31536000; includeSubDomains";
    // Explicit no-fallback directives requested by the ZAP scan.
    context.Response.Headers["Content-Security-Policy"] =
        "default-src 'self'; img-src 'self' https: data:; form-action 'self'; frame-ancestors 'none'";
    if (context.Request.Path.StartsWithSegments("/pedido"))
        context.Response.Headers["Cache-Control"] = "no-store";
    await next();
});
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

static string ObterDestinoLocal(string? destino) =>
    !string.IsNullOrWhiteSpace(destino) && destino.StartsWith("/", StringComparison.Ordinal) &&
    !destino.StartsWith("//", StringComparison.Ordinal) && !destino.Contains('\\')
        ? destino : "/minha-conta";

app.MapPost("/conta/cadastrar", async (HttpContext http, ContaService conta, IAntiforgery antiforgery) =>
{
    if (!http.Request.HasFormContentType)
        return Results.BadRequest("Requisição de cadastro inválida.");
    IFormCollection form;
    try { await antiforgery.ValidateRequestAsync(http); form = await http.Request.ReadFormAsync(); }
    catch (Exception ex) when (ex is InvalidOperationException or BadHttpRequestException or AntiforgeryValidationException)
    { return Results.BadRequest("Formulário inválido ou incompleto. Atualize a página e tente novamente."); }
    if (form is null || form.Count == 0)
        return Results.BadRequest("Formulário de cadastro vazio.");
    var nome = form["Nome"].ToString();
    var email = form["Email"].ToString();
    var senha = form["Senha"].ToString();
    var telefone = form["Telefone"].ToString();
    var aceitouTermos = string.Equals(form["AceiteTermos"].ToString(), "true", StringComparison.OrdinalIgnoreCase);
    var destino = ObterDestinoLocal(form["ReturnUrl"].ToString());
    if (!aceitouTermos) return Results.Redirect("/conta?erro=aceite" + (destino == "/minha-conta" ? "" : "&returnUrl=" + Uri.EscapeDataString(destino)));
    if (!await conta.RegistrarAsync(nome, email, senha, telefone, aceitouTermos))
        return Results.Redirect("/conta?erro=cadastro" + (destino == "/minha-conta" ? "" : "&returnUrl=" + Uri.EscapeDataString(destino)));
    var usuario = await conta.AutenticarAsync(email, senha);
    if (usuario is null) return Results.Redirect("/conta?erro=login");
    await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, ContaService.CriarPrincipal(usuario),
        new Microsoft.AspNetCore.Authentication.AuthenticationProperties
        {
            IsPersistent = true,
            ExpiresUtc = DateTimeOffset.UtcNow.AddDays(14)
        });
    return Results.Redirect(destino);
}).RequireRateLimiting("account");

app.MapPost("/conta/entrar", async (HttpContext http, ContaService conta, IAntiforgery antiforgery) =>
{
    if (!http.Request.HasFormContentType)
        return Results.BadRequest("Requisição de login inválida.");
    IFormCollection form;
    try { await antiforgery.ValidateRequestAsync(http); form = await http.Request.ReadFormAsync(); }
    catch (Exception ex) when (ex is InvalidOperationException or BadHttpRequestException or AntiforgeryValidationException)
    { return Results.BadRequest("Formulário inválido ou incompleto. Atualize a página e tente novamente."); }
    if (form is null || form.Count == 0 || string.IsNullOrWhiteSpace(form["Email"]) || string.IsNullOrWhiteSpace(form["Senha"]))
        return Results.BadRequest("Informe e-mail e senha.");
    var destino = ObterDestinoLocal(form["ReturnUrl"].ToString());
    var usuario = await conta.AutenticarAsync(form["Email"].ToString(), form["Senha"].ToString());
    if (usuario is null) return Results.Redirect("/conta?erro=credenciais" + (destino == "/minha-conta" ? "" : "&returnUrl=" + Uri.EscapeDataString(destino)));
    await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, ContaService.CriarPrincipal(usuario),
        new Microsoft.AspNetCore.Authentication.AuthenticationProperties
        {
            IsPersistent = true,
            ExpiresUtc = DateTimeOffset.UtcNow.AddDays(14)
        });
    return Results.Redirect(destino);
}).RequireRateLimiting("account");

// Exportação LGPD: consulta somente a conta autenticada e não inclui hashes,
 // tokens, identificadores internos do Asaas, QR Codes ou payloads de webhook.
app.MapGet("/privacidade/exportar", async Task<IResult> (HttpContext http, ContaService conta, CancellationToken ct) =>
{
    http.Response.Headers["Cache-Control"] = "no-store, no-cache, must-revalidate";
    http.Response.Headers["Pragma"] = "no-cache";
    if (!int.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var usuarioId))
        return Results.Unauthorized();

    var dados = await conta.ObterExportacaoDadosAsync(usuarioId, ct);
    if (dados is null) return Results.NotFound();

    var json = JsonSerializer.SerializeToUtf8Bytes(dados, new JsonSerializerOptions(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    });
    return Results.File(json, "application/json; charset=utf-8",
        $"placas-infinity-dados-{DateTime.UtcNow:yyyyMMdd}.json");
}).RequireAuthorization();


app.MapPost("/conta/excluir", async (HttpContext http, ContaService conta, IAntiforgery antiforgery) =>
{
    await antiforgery.ValidateRequestAsync(http);
    if (!int.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id)) return Results.Redirect("/conta");
    var resultado = await conta.ExcluirContaAsync(id);
    if (!resultado.Sucesso) return Results.Redirect("/minha-conta?excluirErro=" + Uri.EscapeDataString(resultado.Motivo));
    await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.Redirect("/?contaExcluida=1");
}).RequireAuthorization();

app.MapPost("/conta/sair", async (HttpContext http, IAntiforgery antiforgery) =>
{
    await antiforgery.ValidateRequestAsync(http);
    await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.Redirect("/");
});

app.MapPost("/conta/perfil", async (HttpContext http, ContaService conta, IAntiforgery antiforgery) =>
{
    await antiforgery.ValidateRequestAsync(http);
    if (http.User.Identity?.IsAuthenticated != true) return Results.Redirect("/conta");
    var rawId = http.User.FindFirstValue(ClaimTypes.NameIdentifier);
    if (!int.TryParse(rawId, out var id)) return Results.Redirect("/conta");
    var f = await http.Request.ReadFormAsync();
    var cliente = new Cliente
    {
        Nome = f["Nome"].ToString(), NomeFantasia = f["NomeFantasia"].ToString(),
        TipoCliente = Enum.TryParse<TipoCliente>(f["TipoCliente"].ToString(), out var tipo) ? tipo : TipoCliente.PF,
        CPF = f["CPF"].ToString(), CNPJ = f["CNPJ"].ToString(),
        Telefone = f["Telefone"].ToString(), Endereco = f["Endereco"].ToString(),
        Numero = f["Numero"].ToString(), Complemento = f["Complemento"].ToString(),
        Bairro = f["Bairro"].ToString(), Cidade = f["Cidade"].ToString(),
        Estado = f["Estado"].ToString(), CEP = f["CEP"].ToString()
    };
    if (string.IsNullOrWhiteSpace(cliente.Nome)) return Results.Redirect("/minha-conta?erro=nome");
    await conta.AtualizarClienteAsync(id, cliente);
    var usuarioAtualizado = await conta.ObterUsuarioAsync(id);
    if (usuarioAtualizado is not null)
        await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
            ContaService.CriarPrincipal(usuarioAtualizado),
            new Microsoft.AspNetCore.Authentication.AuthenticationProperties
            {
                IsPersistent = true,
                ExpiresUtc = DateTimeOffset.UtcNow.AddDays(14)
            });
    return Results.Redirect("/minha-conta?salvo=1");
}).RequireAuthorization();

if (app.Environment.IsDevelopment())
{
    app.MapGet("/dev/asaas-status",
        async (AsaasService asaas) =>
        {
            var resultado =
                await asaas.TestarConexaoAsync();

            return Results.Json(new
            {
                conectado = resultado.Sucesso,
                statusHttp = resultado.StatusCode,
                resposta = resultado.Resposta
            });
        });
}

// Fotos de produtos: o painel de gestão e a loja são serviços separados no Render.
// A loja pode servir um diretório local persistente (PRODUCT_IMAGES_PATH) ou buscar
// somente arquivos WEBP do serviço de gestão (PRODUCT_IMAGES_BASE_URL).
app.MapGet("/uploads/produtos/{fileName}", async (
    string fileName,
    HttpContext http,
    IHttpClientFactory clients,
    IWebHostEnvironment environment,
    IConfiguration configuration,
    ILogger<Program> logger,
    CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(fileName) ||
        fileName != Path.GetFileName(fileName) ||
        !System.Text.RegularExpressions.Regex.IsMatch(fileName, @"^produto-[0-9]+-[a-fA-F0-9]{32}\.webp$"))
        return Results.NotFound();

    var configuredPath = configuration["PRODUCT_IMAGES_PATH"];
    var imageDirectory = !string.IsNullOrWhiteSpace(configuredPath)
        ? Path.GetFullPath(configuredPath)
        : Path.Combine(environment.WebRootPath ?? Path.Combine(environment.ContentRootPath, "wwwroot"), "uploads", "produtos");
    var localFile = Path.Combine(imageDirectory, fileName);
    if (File.Exists(localFile))
    {
        http.Response.Headers.CacheControl = "public,max-age=86400";
        return Results.File(localFile, "image/webp");
    }

    var baseUrl = configuration["PRODUCT_IMAGES_BASE_URL"];
    if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var baseUri) ||
        (baseUri.Scheme != Uri.UriSchemeHttps && !environment.IsDevelopment()))
        return Results.NotFound();

    try
    {
        var source = new Uri(baseUri.ToString().TrimEnd('/') + "/uploads/produtos/" + Uri.EscapeDataString(fileName));
        using var response = await clients.CreateClient("ProductImages").GetAsync(source, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode ||
            response.Content.Headers.ContentLength is > 5 * 1024 * 1024 ||
            response.Content.Headers.ContentType?.MediaType is not "image/webp")
            return Results.NotFound();

        await using var input = await response.Content.ReadAsStreamAsync(ct);
        await using var output = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await input.ReadAsync(buffer.AsMemory(), ct)) > 0)
        {
            if (output.Length + read > 5 * 1024 * 1024)
                return Results.NotFound();
            await output.WriteAsync(buffer.AsMemory(0, read), ct);
        }

        var bytes = output.ToArray();
        if (bytes.Length < 20 ||
            !bytes.AsSpan(0, 4).SequenceEqual("RIFF"u8) ||
            !bytes.AsSpan(8, 4).SequenceEqual("WEBP"u8))
            return Results.NotFound();

        http.Response.Headers.CacheControl = "public,max-age=86400";
        return Results.File(bytes, "image/webp");
    }
    catch (OperationCanceledException) when (ct.IsCancellationRequested)
    {
        throw;
    }
    catch (Exception ex)
    {
        logger.LogWarning(ex, "Não foi possível obter a foto pública do produto {FileName}.", fileName);
        return Results.NotFound();
    }
}).AllowAnonymous();

app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();

// Readiness probe: além de responder HTTP, confirma que o PostgreSQL está acessível.
app.MapGet("/health/ready", async (IDbContextFactory<MyDBContext> factory, CancellationToken ct) =>
{
    try
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var conectado = await db.Database.CanConnectAsync(ct);
        return conectado
            ? Results.Ok(new { status = "ready", database = "ok" })
            : Results.Json(new { status = "not_ready", database = "unavailable" }, statusCode: StatusCodes.Status503ServiceUnavailable);
    }
    catch
    {
        return Results.Json(new { status = "not_ready", database = "unavailable" }, statusCode: StatusCodes.Status503ServiceUnavailable);
    }
}).AllowAnonymous();

app.MapPost("/webhooks/asaas", async Task<IResult> (HttpRequest request, AsaasWebhookService webhook, CancellationToken ct) =>
{
    var token = request.Headers["asaas-access-token"].FirstOrDefault();
    if (!webhook.ValidarToken(token))
        return Results.Unauthorized();

    if (request.ContentLength is > 65536)
        return Results.BadRequest(new { erro = "Payload maior que 64 KB." });
    if (request.ContentType is null ||
        !request.ContentType.StartsWith("application/json", StringComparison.OrdinalIgnoreCase))
        return Results.BadRequest(new { erro = "Content-Type deve ser application/json." });

    using var reader = new StreamReader(request.Body);
    var buffer = new char[8192];
    var bodyBuilder = new System.Text.StringBuilder();
    int lidos;
    while ((lidos = await reader.ReadAsync(buffer.AsMemory(), ct)) > 0)
    {
        if (bodyBuilder.Length + lidos > 65536)
            return Results.BadRequest(new { erro = "Payload maior que 64 KB." });
        bodyBuilder.Append(buffer, 0, lidos);
    }
    var body = bodyBuilder.ToString();
    if (string.IsNullOrWhiteSpace(body))
        return Results.BadRequest(new { erro = "Payload vazio." });

    try
    {
        await webhook.ProcessarAsync(body, ct);
        return Results.Ok(new { recebido = true });
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "Falha ao processar webhook do Asaas.");
        return Results.Problem("Não foi possível processar o webhook.", statusCode: 500);
    }
}).AllowAnonymous();

app.MapStaticAssets();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
