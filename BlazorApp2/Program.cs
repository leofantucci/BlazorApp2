using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.FileProviders;
using System.Threading.RateLimiting;
using System.Net;
using Repositorio;
using BlazorApp2.Components;
using BlazorApp2.Services;
using Resend;

DatabaseEnvironment.Load();

var culturaPtBr = CultureInfo.GetCultureInfo("pt-BR");
CultureInfo.DefaultThreadCurrentCulture = culturaPtBr;
CultureInfo.DefaultThreadCurrentUICulture = culturaPtBr;
CultureInfo.CurrentCulture = culturaPtBr;
CultureInfo.CurrentUICulture = culturaPtBr;

var builder = WebApplication.CreateBuilder(args);

// 1. Serviços do Blazor
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();
builder.Services.AddAntiforgery(options =>
{
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
        ? CookieSecurePolicy.SameAsRequest
        : CookieSecurePolicy.Always;
    options.Cookie.Name = "TechToys_Antiforgery";
});

// 2. Banco de dados e Repositório
var connectionString = Repositorio.ConnectionStringResolver.Resolve(
    Environment.GetEnvironmentVariable("DATABASE_URL"),
    builder.Configuration.GetConnectionString("DefaultConnection"),
    requireSsl: builder.Environment.IsProduction());

if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException("Connection string não encontrada. Defina DATABASE_URL ou ConnectionStrings:DefaultConnection.");
}

// 👇 Serviços de auditoria (ordem: serviço do usuário → interceptor → DbContext)
builder.Services.AddScoped<UsuarioAtualService>();
builder.Services.AddScoped<AuditoriaInterceptor>();

builder.Services.AddDbContextFactory<MyDBContext>((sp, options) =>
{
    var interceptor = sp.GetRequiredService<AuditoriaInterceptor>();
    options.UseNpgsql(connectionString)
           .AddInterceptors(interceptor);
}, ServiceLifetime.Scoped);

builder.Services.AddScoped<RepositorioTechToys>();
builder.Services.AddScoped<CadastroService>();
builder.Services.AddScoped<ProdutoComercialFotoService>();

// 3. Autenticação e Autorização com Cookies
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "TechToys_Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
            ? CookieSecurePolicy.SameAsRequest
            : CookieSecurePolicy.Always;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.Cookie.Path = "/";
        options.Cookie.IsEssential = true;
        options.LoginPath = "/login";
        options.AccessDeniedPath = "/acesso-negado";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
        options.Events = new CookieAuthenticationEvents
        {
            OnRedirectToLogin = context =>
            {
                // Circuitos Blazor e chamadas internas não devem receber um 302 com HTML.
                if (context.Request.Path.StartsWithSegments("/_blazor"))
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    return Task.CompletedTask;
                }

                context.Response.Redirect(context.RedirectUri);
                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("AcessoEquipe", policy =>
        policy.RequireRole("admin", "gerente", "funcionario"));

    options.AddPolicy("AcessoAltoEscalao", policy =>
        policy.RequireRole("admin"));

    // Toda página/endpoint privado por padrão. Páginas públicas precisam de [AllowAnonymous].
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
});

builder.Services.AddCascadingAuthenticationState();
builder.Services.AddHttpContextAccessor();

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("login", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
    options.AddPolicy("upload-fotos", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.User.Identity?.Name ?? httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 8,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
});

// Cabeçalhos encaminhados só são aceitos quando enviados por proxy explicitamente confiável.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.ForwardLimit = 1;
    // Nunca confiar indiscriminadamente em X-Forwarded-For/Proto.
    // Configure TRUSTED_PROXY_IPS com os IPs dos proxies realmente utilizados.
    var trustedProxyIps = Environment.GetEnvironmentVariable("TRUSTED_PROXY_IPS");
    if (!string.IsNullOrWhiteSpace(trustedProxyIps))
    {
        foreach (var value in trustedProxyIps.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (IPAddress.TryParse(value, out var proxyIp))
                options.KnownProxies.Add(proxyIp);
            else
                throw new InvalidOperationException($"IP inválido em TRUSTED_PROXY_IPS: {value}");
        }
    }
});

builder.Services.AddOptions();
builder.Services.AddHttpClient<ResendClient>();
builder.Services.Configure<ResendClientOptions>(o =>
{
    o.ApiToken = builder.Configuration["Resend:ApiToken"]
                 ?? throw new InvalidOperationException("Resend:ApiToken não configurada.");
});
builder.Services.AddTransient<IResend, ResendClient>();
builder.Services.AddScoped<EmailService>();

// =========================================================================
// A partir daqui, a coleção de serviços vira somente leitura (Read-Only)
// =========================================================================
var app = builder.Build();

app.UseForwardedHeaders();

// 4. Inicializa tabelas
using (var scope = app.Services.CreateScope())
{
    var repo = scope.ServiceProvider.GetRequiredService<RepositorioTechToys>();
    repo.CriarBanco();

    // Bootstrap seguro opcional: só cria o primeiro admin se a tabela Usuario estiver vazia.
    // Não há credenciais padrão no código-fonte.
    var adminInicial = Environment.GetEnvironmentVariable("BOOTSTRAP_ADMIN_LOGIN");
    var senhaAdminInicial = Environment.GetEnvironmentVariable("BOOTSTRAP_ADMIN_PASSWORD");
    if (!string.IsNullOrWhiteSpace(adminInicial) && !string.IsNullOrWhiteSpace(senhaAdminInicial))
        repo.CriarAdminInicialSeVazio(adminInicial, senhaAdminInicial);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

// Opcional: diretório persistente (ex.: disco persistente do Render).
// Sem configuração, as imagens ficam em wwwroot/uploads/produtos.
var diretorioFotosConfigurado = builder.Configuration["PRODUCT_IMAGES_PATH"];
if (!string.IsNullOrWhiteSpace(diretorioFotosConfigurado))
{
    var diretorioFotos = Path.GetFullPath(diretorioFotosConfigurado);
    Directory.CreateDirectory(diretorioFotos);
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = new PhysicalFileProvider(diretorioFotos),
        RequestPath = "/uploads/produtos"
    });
}

// 5. Middlewares de Segurança
app.Use(async (context, next) =>
{
    context.Response.Headers.TryAdd("X-Content-Type-Options", "nosniff");
    context.Response.Headers.TryAdd("X-Frame-Options", "DENY");
    context.Response.Headers.TryAdd("Referrer-Policy", "strict-origin-when-cross-origin");
    context.Response.Headers.TryAdd("Permissions-Policy", "geolocation=(), microphone=(), camera=()");
    await next();
});

app.UseAuthentication();
app.Use(async (context, next) =>
{
    if (context.User.Identity?.IsAuthenticated == true)
    {
        context.Response.Headers["Cache-Control"] = "no-store, no-cache, must-revalidate";
        context.Response.Headers["Pragma"] = "no-cache";
    }
    await next();
});
app.UseRateLimiter();
app.UseAuthorization();
app.UseAntiforgery();

// 6. Endpoint de Login
app.MapPost("/api/auth/login", async (HttpContext context, RepositorioTechToys repo, IAntiforgery antiforgery) =>
{
    context.Response.Headers["Cache-Control"] = "no-store";

    if (!await antiforgery.IsRequestValidAsync(context))
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        return;
    }

    var form = await context.Request.ReadFormAsync();
    string login = form["login"].ToString().Trim();
    string senha = form["senha"].ToString();
    string returnUrl = form["returnUrl"].ToString();

    // Aceita somente destinos locais para impedir open redirect.
    if (!EhUrlLocal(returnUrl))
        returnUrl = "/";

    if (login.Length > 100 || senha.Length > 1024)
    {
        context.Response.Redirect($"/login?erro=invalido&returnUrl={Uri.EscapeDataString(returnUrl)}");
        return;
    }

    var usuario = repo.ValidarUsuario(login, senha);

    if (usuario is null)
    {
        // Mensagem genérica: não revela se o login existe.
        context.Response.Redirect($"/login?erro=invalido&returnUrl={Uri.EscapeDataString(returnUrl)}");
        return;
    }

    // O evento é gravado somente depois da validação correta das credenciais
    // e antes da emissão do cookie de autenticação.
    repo.RegistrarLogin(usuario.Id, usuario.Login);

    var claims = new List<Claim>
    {
        new Claim(ClaimTypes.Name, usuario.Login),
        new Claim(ClaimTypes.Role, usuario.Role)
    };

    var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
    var principal = new ClaimsPrincipal(identity);

    await context.SignInAsync(
        CookieAuthenticationDefaults.AuthenticationScheme,
        principal,
        new AuthenticationProperties { IsPersistent = false, AllowRefresh = true });

    context.Response.Redirect(returnUrl);
}).RequireRateLimiting("login").AllowAnonymous();

// 7. Endpoint de Logout (POST + validação antifalsificação explícita)
app.MapPost("/api/auth/logout", async (HttpContext context, IAntiforgery antiforgery) =>
{
    if (!await antiforgery.IsRequestValidAsync(context))
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        return;
    }

    await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    context.Response.Redirect("/login");
});

// Upload de fotos comerciais: somente admin/gerente, POST + antiforgery,
// limite de requisições e validação/decodificação real do WEBP no serviço.
app.MapPost("/api/produtos-comerciais/{id:int}/foto",
    async (int id, HttpContext http, ProdutoComercialFotoService fotos, IAntiforgery antiforgery, CancellationToken ct) =>
    {
        var limite = http.Features.Get<IHttpMaxRequestBodySizeFeature>();
        if (limite is { IsReadOnly: false }) limite.MaxRequestBodySize = 6 * 1024 * 1024;
        if (http.Request.ContentLength is > 6 * 1024 * 1024)
            return Results.Redirect($"/produtos-comerciais/editar/{id}?fotoErro={Uri.EscapeDataString("A imagem deve ter no máximo 5 MB.")}");

        try
        {
            await antiforgery.ValidateRequestAsync(http);
            if (!http.Request.HasFormContentType)
                return Results.Redirect($"/produtos-comerciais/editar/{id}?fotoErro={Uri.EscapeDataString("Envie o arquivo pelo formulário de foto WEBP.")}");

            var form = await http.Request.ReadFormAsync(ct);
            var arquivo = form.Files.GetFile("foto");
            var resultado = await fotos.SalvarAsync(id, arquivo, ct);
            return Results.Redirect($"/produtos-comerciais/editar/{id}?{(resultado.Sucesso ? "fotoOk=" : "fotoErro=")}{Uri.EscapeDataString(resultado.Mensagem)}");
        }
        catch (AntiforgeryValidationException)
        {
            return Results.BadRequest("Solicitação inválida. Atualize a página e tente novamente.");
        }
        catch (BadHttpRequestException)
        {
            return Results.BadRequest("Arquivo inválido ou maior que o limite permitido.");
        }
    })
    .RequireAuthorization(policy => policy.RequireRole("admin", "gerente"))
    .RequireRateLimiting("upload-fotos");

app.MapPost("/api/produtos-comerciais/{id:int}/foto/remover",
    async (int id, HttpContext http, ProdutoComercialFotoService fotos, IAntiforgery antiforgery, CancellationToken ct) =>
    {
        try
        {
            await antiforgery.ValidateRequestAsync(http);
            var resultado = await fotos.RemoverAsync(id, ct);
            return Results.Redirect($"/produtos-comerciais/editar/{id}?{(resultado.Sucesso ? "fotoOk=" : "fotoErro=")}{Uri.EscapeDataString(resultado.Mensagem)}");
        }
        catch (AntiforgeryValidationException)
        {
            return Results.BadRequest("Solicitação inválida. Atualize a página e tente novamente.");
        }
    })
    .RequireAuthorization(policy => policy.RequireRole("admin", "gerente"))
    .RequireRateLimiting("upload-fotos");

// Health check público para o Render e para monitoramento.
app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();

// 8. Mapeamento do Blazor
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode()
    .AllowAnonymous();

static bool EhUrlLocal(string? url)
{
    if (string.IsNullOrWhiteSpace(url))
        return false;

    return url.StartsWith("/", StringComparison.Ordinal)
        && !url.StartsWith("//", StringComparison.Ordinal)
        && !url.Contains('\\')
        && !url.Any(char.IsControl);
}

app.Run();
