using System;
using System.ClientModel;
using System.IO;
using System.Linq;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.OpenApi.Models;
using OpenAI;
using JobHunterApp.Data;
using JobHunterApp.Models;
using JobHunterApp.Services;
using JobHunterApp.Services.AI;
using JobHunterApp.Services.Auth;
using JobHunterApp.Services.Filtering;
using JobHunterApp.Services.Resume;

// MODO UTILITÁRIO CLI: Gerar hash PBKDF2-SHA256 seguro para Auth:AdminPasswordHash (.env / appsettings.Development.json)
if (args.Contains("--hash-password"))
{
    Console.OutputEncoding = System.Text.Encoding.UTF8;
    int idx = Array.IndexOf(args, "--hash-password");
    string password = (idx >= 0 && idx + 1 < args.Length) ? args[idx + 1] : "";
    if (string.IsNullOrEmpty(password))
    {
        Console.Write("Digite a senha para gerar o hash PBKDF2-SHA256: ");
        password = Console.ReadLine() ?? "";
    }
    if (string.IsNullOrWhiteSpace(password))
    {
        Console.WriteLine("Senha vazia cancelada.");
        return;
    }
    var hasher = new PasswordHashService();
    string hash = hasher.HashPassword(password);
    Console.WriteLine("\nHash PBKDF2-SHA256 gerado com sucesso (coloque em Auth:AdminPasswordHash ou AUTH_ADMIN_PASSWORD_HASH):");
    Console.WriteLine(hash);
    return;
}

// MODO DEDICADO: Assistente Visual de Autenticação do Indeed na Área de Trabalho
if (args.Contains("--login-indeed"))
{
    Console.OutputEncoding = System.Text.Encoding.UTF8;
    Console.WriteLine("===============================================================");
    Console.WriteLine("🌐 [JOBHUNTER AI] ABERTURA DE SESSÃO INDEED NA TELA DO USUÁRIO");
    Console.WriteLine("===============================================================");
    Console.WriteLine("👉 A janela real do navegador Chromium está abrindo na sua tela...");
    Console.WriteLine("👉 Faça o login no Indeed (pelo Google ou por código de e-mail).");
    Console.WriteLine("===============================================================");

    using var playwright = await Microsoft.Playwright.Playwright.CreateAsync();
    await using var browser = await playwright.Chromium.LaunchAsync(new Microsoft.Playwright.BrowserTypeLaunchOptions
    {
        Headless = false,
        SlowMo = 50,
        Args = new[]
        {
            "--disable-blink-features=AutomationControlled",
            "--start-maximized",
            "--no-sandbox"
        }
    });

    var context = await browser.NewContextAsync(new Microsoft.Playwright.BrowserNewContextOptions
    {
        ViewportSize = Microsoft.Playwright.ViewportSize.NoViewport,
        Locale = "pt-BR"
    });

    var page = await context.NewPageAsync();
    await page.GotoAsync("https://secure.indeed.com/auth", new() { WaitUntil = Microsoft.Playwright.WaitUntilState.DOMContentLoaded });

    Console.WriteLine("\n⏳ Aguardando você concluir o login no navegador...");

    bool loggedIn = false;
    for (int i = 0; i < 300; i++) // até 10 minutos
    {
        await Task.Delay(2000);
        foreach (var p in context.Pages)
        {
            try
            {
                if (p.Url.Contains("indeed.com") && !p.Url.Contains("/auth") && !p.Url.Contains("/login") && !p.Url.Contains("account/login"))
                {
                    var acc = await p.WaitForSelectorAsync("button#account-menu-button, button[data-testid='account-menu'], a[href*='/account'], a[href*='/profile'], [data-testid='user-avatar'], [data-gnav-element-name='profile']", new() { Timeout = 1500 });
                    if (acc != null)
                    {
                        loggedIn = true;
                        break;
                    }

                    bool noSignIn = await p.EvaluateAsync<bool>("() => !document.querySelector('a[data-gnav-element-name=\"sign-in\"], a[href*=\"secure.indeed.com/auth\"]')");
                    if (noSignIn && p.Url.Contains("indeed.com"))
                    {
                        loggedIn = true;
                        break;
                    }
                }
            }
            catch { }
        }

        if (loggedIn) break;
    }

    if (loggedIn)
    {
        string rootPath = Path.Combine(Directory.GetCurrentDirectory(), "indeed_state.json");
        string binPath = Path.Combine(AppContext.BaseDirectory, "indeed_state.json");
        await context.StorageStateAsync(new() { Path = rootPath });
        try { File.Copy(rootPath, binPath, overwrite: true); } catch { }

        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine("\n🎉🎉🎉 [SUCESSO TOTAL] LOGIN DETECTADO COM SUCESSO! 🎉🎉🎉");
        Console.WriteLine($"💾 Sessão e cookies salvos em: {rootPath}");
        Console.WriteLine("✅ Você NUNCA MAIS precisará fazer login no Indeed!");
        Console.WriteLine("===============================================================");
        Console.ResetColor();
        try { if (OperatingSystem.IsWindows()) Console.Beep(1000, 400); } catch { }
    }
    else
    {
        Console.ForegroundColor = ConsoleColor.Yellow;
        Console.WriteLine("\n⚠️ O tempo limite encerrou ou a janela foi fechada antes de concluir o login.");
        Console.ResetColor();
    }

    Console.WriteLine("\nPressione qualquer tecla para fechar esta janela...");
    try { Console.ReadKey(); } catch { }
    return;
}

var builder = WebApplication.CreateBuilder(args);

// Oculta o cabeçalho "Server: Kestrel" para não expor tecnologia/versão do servidor web
builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);

// Configurar Banco de Dados SQL Server
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection") 
    ?? "Server=localhost;Database=JobHunterDb;Integrated Security=True;TrustServerCertificate=True;";

builder.Services.AddDbContext<JobHunterDbContext>(options =>
    options.UseSqlServer(connectionString));

// Registrar Memória de Respostas (Answer Memory) e motor de IA via Microsoft.Extensions.AI (IChatClient na nuvem)
builder.Services.AddSingleton<IAnswerMemoryService, AnswerMemoryService>();
builder.Services.AddSingleton<IAiFormAssistant>(sp =>
{
    var config = sp.GetRequiredService<IConfiguration>();
    string apiKey = config["Ai:ApiKey"] ?? config["DeepSeek:ApiKey"] ?? "";
    string baseUrl = config["Ai:BaseUrl"] ?? config["DeepSeek:BaseUrl"] ?? "https://api.deepseek.com";
    string model = config["Ai:Model"] ?? config["DeepSeek:Model"] ?? "deepseek-chat";
    string provider = config["Ai:Provider"] ?? "DeepSeek";

    if (string.IsNullOrWhiteSpace(apiKey))
    {
        return new AiFormAssistant(null, provider, model);
    }

    var openAiOptions = new OpenAIClientOptions
    {
        Endpoint = new Uri(baseUrl.TrimEnd('/'))
    };

    IChatClient chatClient = new OpenAIClient(new ApiKeyCredential(apiKey), openAiOptions)
        .GetChatClient(model)
        .AsIChatClient();

    return new AiFormAssistant(chatClient, provider, model);
});

// Registrar motor puro de filtros de vagas e seletor de currículos (SOLID / DIP)
builder.Services.AddSingleton<IJobFilterEngine, JobFilterEngine>();
builder.Services.AddSingleton<IResumeSelector, ResumeSelector>();

// Registrar servico de automacao como Singleton
builder.Services.AddSingleton<JobHunterService>();

// Registrar Autenticação & Autorização (JWT Bearer + PBKDF2-SHA256 + Rate Limiting contra força bruta)
var authOptions = builder.Configuration.GetSection("Auth").Get<AuthOptions>() ?? new AuthOptions();
builder.Services.AddSingleton(authOptions);
builder.Services.AddSingleton<IPasswordHashService, PasswordHashService>();
builder.Services.AddSingleton<IJwtTokenService, JwtTokenService>();
builder.Services.AddSingleton<IAuthService, AuthService>();

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = JwtTokenService.CreateValidationParameters(authOptions);
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                // Padrão primário: header "Authorization: Bearer <token>".
                // Fallback seguro para navegação de browser (/docs): cookie HttpOnly "jh_access_token".
                if (string.IsNullOrEmpty(context.Token) &&
                    context.Request.Cookies.TryGetValue("jh_access_token", out var cookieToken) &&
                    !string.IsNullOrWhiteSpace(cookieToken))
                {
                    context.Token = cookieToken;
                }
                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization();

// Suporte a Proxy Reverso (Caddy HTTPS na borda): restaura IP real (X-Forwarded-For) e HTTPS (X-Forwarded-Proto)
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.ForwardLimit = 2;
    options.KnownNetworks.Clear();
    options.KnownProxies.Clear();
});

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("login", httpContext =>
    {
        string clientIp = httpContext.Connection.RemoteIpAddress?.ToString()
            ?? httpContext.Request.Headers["X-Forwarded-For"].FirstOrDefault()?.Split(',')[0].Trim()
            ?? "unknown";

        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: clientIp,
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            });
    });
});

// Habilitar OpenAPI / Swagger com suporte nativo a JWT Bearer (Botão Authorize)
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "JobHunter AI API",
        Version = "v1",
        Description = "API de automação de busca, triagem híbrida (regras + LLM) e auditoria de vagas com .NET 8, Playwright, Microsoft.Extensions.AI e JWT Bearer."
    });

    var bearerScheme = new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Description = "Informe seu token JWT no formato: Bearer {seu_token}",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Reference = new OpenApiReference
        {
            Type = ReferenceType.SecurityScheme,
            Id = "Bearer"
        }
    };

    c.AddSecurityDefinition("Bearer", bearerScheme);
    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        { bearerScheme, Array.Empty<string>() }
    });
});

// Habilitar CORS restrito às origens configuradas (padrão local seguro)
var allowedCorsOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>();
if (allowedCorsOrigins == null || allowedCorsOrigins.Length == 0)
{
    allowedCorsOrigins = new[] { "http://localhost:5000", "http://127.0.0.1:5000" };
}

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        policy.WithOrigins(allowedCorsOrigins)
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials();
    });
});

var app = builder.Build();

// Deve rodar antes de SecurityHeaders, RateLimiter e Auth para restaurar IP real e Scheme=https vindos do Caddy
app.UseForwardedHeaders();

// Cabeçalhos HTTP de segurança em todas as respostas (Clickjacking, nosniff, CSP, Referrer, no-store em rotas sensíveis)
app.UseMiddleware<SecurityHeadersMiddleware>();

app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

// Middleware de Proteção Fail-Closed (quando Auth:Enabled=true e configurado):
// Bloqueia /api/* (exceto /api/auth/*), /app/* (painel), /swagger/*, /docs/* e artefatos sensíveis sem JWT válido.
app.Use(async (context, next) =>
{
    if (authOptions.IsConfigured && !(context.User.Identity?.IsAuthenticated ?? false))
    {
        var protection = ProtectedRoutePolicy.Evaluate(context.Request.Path.Value);
        if (protection == RouteProtectionMode.RequireAuthRedirect)
        {
            context.Response.Redirect("/");
            return;
        }

        if (protection == RouteProtectionMode.RequireAuthJson)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsJsonAsync(new
            {
                error = "Não autenticado. Faça login e envie um token JWT Bearer válido."
            });
            return;
        }
    }

    await next();
});

app.UseSwagger();
app.UseSwaggerUI(c =>
{
    c.SwaggerEndpoint("/swagger/v1/swagger.json", "JobHunter AI API v1");
    c.RoutePrefix = "swagger";
    c.DocumentTitle = "JobHunter AI — Swagger / OpenAPI";
});
app.UseDefaultFiles();
var staticContentTypes = new FileExtensionContentTypeProvider();
staticContentTypes.Mappings[".jsx"] = "text/javascript; charset=utf-8";
app.UseStaticFiles(new StaticFileOptions
{
    ContentTypeProvider = staticContentTypes
});

// =========================================================================
// 0. ENDPOINTS DE AUTENTICAÇÃO (JWT BEARER + RATE LIMITING)
// =========================================================================
app.MapGet("/api/auth/status", (HttpContext http, IAuthService authService) =>
{
    bool isAuthenticated = !authService.IsAuthEnabled || (http.User.Identity?.IsAuthenticated ?? false);
    string? username = http.User.Identity?.IsAuthenticated == true
        ? (http.User.Identity.Name ?? http.User.FindFirstValue(ClaimTypes.Name))
        : (authService.IsAuthEnabled ? null : "local");
    string? role = http.User.Identity?.IsAuthenticated == true
        ? (http.User.FindFirstValue(ClaimTypes.Role) ?? "Admin")
        : (authService.IsAuthEnabled ? null : "Admin");

    return Results.Ok(new
    {
        authEnabled = authService.IsAuthEnabled,
        authenticated = isAuthenticated,
        username,
        role
    });
});

app.MapPost("/api/auth/login", (LoginRequest req, HttpContext http, IAuthService authService) =>
{
    if (!authService.IsAuthEnabled)
    {
        return Results.BadRequest(new { error = "A autenticação JWT não está ativada neste ambiente." });
    }

    var result = authService.Authenticate(req.Username, req.Password);
    if (!result.Success || result.Token == null)
    {
        return Results.Json(new { error = result.ErrorMessage ?? "Credenciais inválidas." }, statusCode: StatusCodes.Status401Unauthorized);
    }

    // Cookie HttpOnly auxiliar para abrir /docs em nova aba após login, mantendo Authorization: Bearer como padrão da API
    http.Response.Cookies.Append("jh_access_token", result.Token.AccessToken, new CookieOptions
    {
        HttpOnly = true,
        SameSite = SameSiteMode.Lax,
        Secure = http.Request.IsHttps,
        Expires = result.Token.ExpiresAtUtc,
        Path = "/"
    });

    return Results.Ok(new
    {
        accessToken = result.Token.AccessToken,
        tokenType = "Bearer",
        expiresAtUtc = result.Token.ExpiresAtUtc,
        username = result.Token.Username,
        role = result.Token.Role
    });
}).RequireRateLimiting("login");

app.MapPost("/api/auth/logout", (HttpContext http) =>
{
    http.Response.Cookies.Delete("jh_access_token", new CookieOptions { Path = "/" });
    return Results.Ok(new { message = "Sessão encerrada com sucesso." });
});

// Endpoints da API

// 1. Obter todas as candidaturas gravadas no SQL Server
app.MapGet("/api/applications", async (JobHunterDbContext db) =>
{
    var list = await db.JobApplications.OrderByDescending(x => x.Id).ToListAsync();
    return Results.Ok(list);
});

// 2. Disparar a automacao com Playwright (Recebe Plataforma, Limite, Stack e Modo)
app.MapPost("/api/hunt/start", (JobHunterService service, HuntOptions req) =>
{
    _ = service.StartHuntAsync(req);
    return Results.Ok(new { message = "Automação iniciada!", options = req });
});

// 2.1 Disparar Pesquisa Geral em Lote (Fila com múltiplos filtros e links diretos salvos)
app.MapPost("/api/hunt/start-batch", (JobHunterService service, List<HuntOptions> batch) =>
{
    if (batch == null || batch.Count == 0)
    {
        return Results.BadRequest(new { message = "A fila de pesquisa geral está vazia." });
    }
    _ = service.StartBatchHuntAsync(batch);
    return Results.Ok(new { message = $"Pesquisa Geral iniciada com {batch.Count} etapa(s) na fila!", count = batch.Count });
});

// 3. Botão de STOP de Emergência
app.MapPost("/api/hunt/stop", (JobHunterService service) =>
{
    service.StopHunt();
    return Results.Ok(new { message = "Sinal de parada enviado com sucesso!" });
});

// 3.1 Inserção do código de verificação 2FA (Indeed)
app.MapPost("/api/hunt/submit-code", (JobHunterService service, SubmitCodeRequest req) =>
{
    service.SetVerificationCode(req.Code);
    return Results.Ok(new { message = "Código de verificação entregue ao robô com sucesso!" });
});

// 4. Status e logs em tempo real para o React
app.MapGet("/api/hunt/status", (JobHunterService service) =>
{
    return Results.Ok(new
    {
        isRunning = service.IsRunning,
        logs = service.GetRecentLogs()
    });
});

// 4.1 Status do motor Microsoft.Extensions.AI e Memória de Respostas (Answer Memory)
app.MapGet("/api/ai/status", (IAiFormAssistant aiAssistant) =>
{
    return Results.Ok(new
    {
        configured = aiAssistant.IsConfigured,
        provider = aiAssistant.ProviderName,
        model = aiAssistant.ModelName,
        engine = "Microsoft.Extensions.AI (IChatClient)"
    });
});

app.MapGet("/api/ai/memory", async (IAnswerMemoryService memoryService, CancellationToken ct) =>
{
    var items = await memoryService.GetAllAsync(ct);
    return Results.Ok(items);
});

app.MapDelete("/api/ai/memory/{id:int}", async (int id, IAnswerMemoryService memoryService, CancellationToken ct) =>
{
    bool deleted = await memoryService.DeleteAsync(id, ct);
    return deleted ? Results.Ok(new { message = "Resposta removida da memória." }) : Results.NotFound();
});

// 5. Listar os curriculos reais gerados na pasta do usuario
app.MapGet("/api/resumes", (IConfiguration config) =>
{
    string cvDir = config["JobHunter:CvDirectory"] ?? Path.Combine(Directory.GetCurrentDirectory(), "CVs");
    if (!Directory.Exists(cvDir))
    {
        return Results.Ok(Array.Empty<object>());
    }

    var files = Directory.GetFiles(cvDir, "*.docx")
        .Concat(Directory.GetFiles(cvDir, "*.pdf"))
        .Select(f => new
        {
            name = Path.GetFileName(f),
            sizeBytes = new FileInfo(f).Length,
            path = f
        });

    return Results.Ok(files);
});

// 6. Limpar vagas de teste para rodar de novo se quiser
app.MapPost("/api/applications/clear", async (JobHunterDbContext db) =>
{
    db.JobApplications.RemoveRange(db.JobApplications);
    await db.SaveChangesAsync();
    return Results.Ok(new { message = "Tabela JobApplications limpa com sucesso!" });
});

// 6.1 Insistir / Reaplicar em vaga específica individual
app.MapPost("/api/applications/{id:int}/retry", async (int id, JobHunterService service, JobHunterDbContext db) =>
{
    if (service.IsRunning)
    {
        return Results.BadRequest(new { message = "Já existe uma automação ou candidatura em andamento no momento." });
    }

    var appExists = await db.JobApplications.AnyAsync(x => x.Id == id);
    if (!appExists)
    {
        return Results.NotFound(new { message = $"Vaga com ID {id} não encontrada no banco." });
    }

    bool started = await service.RetryApplicationAsync(id);
    if (!started)
    {
        return Results.BadRequest(new { message = "Não foi possível iniciar a reaplicação. Verifique se o serviço está ocupado." });
    }

    return Results.Ok(new { message = $"Reaplicação iniciada para a vaga ID {id}!", applicationId = id });
});

// 6.2 Alteração de status em lote (Trancar, Requer Revisão, Capturada, etc.)
app.MapPost("/api/applications/batch-status", async (BatchStatusRequest req, JobHunterDbContext db) =>
{
    if (req.Ids == null || req.Ids.Count == 0 || string.IsNullOrWhiteSpace(req.Status))
    {
        return Results.BadRequest(new { message = "Nenhuma vaga selecionada ou status inválido." });
    }

    var apps = await db.JobApplications.Where(x => req.Ids.Contains(x.Id)).ToListAsync();
    foreach (var app in apps)
    {
        app.Status = req.Status;
        if (req.Status == "Trancada")
        {
            app.Notes = $"Vaga trancada/encerrada manualmente em lote às {DateTime.Now:dd/MM/yyyy HH:mm:ss}";
        }
        else if (req.Status == "Requer Revisão")
        {
            app.Notes = $"Marcada para revisão manual em lote às {DateTime.Now:dd/MM/yyyy HH:mm:ss}";
        }
        else if (req.Status == "Capturada")
        {
            app.Notes = $"Status restaurado para Capturada em lote às {DateTime.Now:dd/MM/yyyy HH:mm:ss}";
        }
    }
    await db.SaveChangesAsync();

    return Results.Ok(new { message = $"{apps.Count} vaga(s) atualizada(s) para '{req.Status}'!", count = apps.Count });
});

// 6.3 Disparo em lote / sequência para múltiplas vagas selecionadas
app.MapPost("/api/applications/batch-retry", async (BatchRetryRequest req, JobHunterService service, JobHunterDbContext db) =>
{
    if (req.Ids == null || req.Ids.Count == 0)
    {
        return Results.BadRequest(new { message = "Nenhuma vaga selecionada para disparo em sequência." });
    }

    if (service.IsRunning)
    {
        return Results.BadRequest(new { message = "Já existe uma automação ou candidatura em andamento no momento." });
    }

    bool started = await service.RetryBatchApplicationsAsync(req.Ids);
    if (!started)
    {
        return Results.BadRequest(new { message = "Não foi possível iniciar o disparo em lote. Verifique se o serviço está ocupado." });
    }

    return Results.Ok(new { message = $"Disparo em sequência iniciado para {req.Ids.Count} vaga(s)!", count = req.Ids.Count });
});

// 7. Obter status da gravação em vídeo (Playwright auto-capture)
app.MapGet("/api/recordings/status", () =>
{
    string videoPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "recordings", "latest_application.webm");
    if (!File.Exists(videoPath))
    {
        return Results.Ok(new { exists = false });
    }

    var fi = new FileInfo(videoPath);
    return Results.Ok(new
    {
        exists = true,
        sizeBytes = fi.Length,
        url = "/recordings/latest_application.webm",
        updatedAt = fi.LastWriteTimeUtc
    });
});

// 8. Obter telemetria e diagnósticos de IA
app.MapGet("/api/diagnostics", async (JobHunterDbContext db) =>
{
    var list = await db.JobDiagnostics.OrderByDescending(x => x.Id).Take(50).ToListAsync();
    return Results.Ok(list);
});

// 9. Obter histórico de consultas e links de busca utilizados (com filtro opcional por data)
app.MapGet("/api/queries", async (string? date, JobHunterDbContext db) =>
{
    var query = db.JobSearchQueries.AsQueryable();
    if (!string.IsNullOrWhiteSpace(date) && DateTime.TryParse(date, out var parsedDate))
    {
        var start = parsedDate.Date;
        var end = start.AddDays(1);
        query = query.Where(x => x.CreatedAt >= start && x.CreatedAt < end);
    }
    var list = await query.OrderByDescending(x => x.Id).Take(300).ToListAsync();
    return Results.Ok(list);
});

// 9.1 Limpar histórico de consultas de busca
app.MapPost("/api/queries/clear", async (JobHunterDbContext db) =>
{
    db.JobSearchQueries.RemoveRange(db.JobSearchQueries);
    await db.SaveChangesAsync();
    return Results.Ok(new { message = "Histórico de buscas limpo com sucesso!" });
});

// 9.2 Links / Filtros Salvos de Busca (ex: Sugestões do LinkedIn)
app.MapGet("/api/saved-searches", async (JobHunterDbContext db) =>
{
    var list = await db.SavedSearches.OrderByDescending(x => x.Id).ToListAsync();
    return Results.Ok(list);
});

app.MapPost("/api/saved-searches", async (CreateSavedSearchRequest req, JobHunterDbContext db) =>
{
    if (string.IsNullOrWhiteSpace(req.Title) || string.IsNullOrWhiteSpace(req.SearchUrl))
    {
        return Results.BadRequest(new { message = "Título e URL de busca são obrigatórios." });
    }

    var item = new SavedSearch
    {
        Title = req.Title.Trim(),
        SearchUrl = req.SearchUrl.Trim(),
        Description = req.Description?.Trim(),
        CreatedAt = DateTime.UtcNow
    };

    db.SavedSearches.Add(item);
    await db.SaveChangesAsync();
    return Results.Ok(item);
});

app.MapDelete("/api/saved-searches/{id:int}", async (int id, JobHunterDbContext db) =>
{
    var item = await db.SavedSearches.FindAsync(id);
    if (item == null)
    {
        return Results.NotFound(new { message = $"Link salvo #{id} não encontrado." });
    }

    db.SavedSearches.Remove(item);
    await db.SaveChangesAsync();
    return Results.Ok(new { message = "Link salvo excluído com sucesso!" });
});

// 10. Obter logs de auditoria de vagas e motivos de descarte
app.MapGet("/api/audit-logs", async (JobHunterDbContext db) =>
{
    var list = await db.JobAuditLogs.OrderByDescending(x => x.Id).Take(150).ToListAsync();
    return Results.Ok(list);
});

// 11. Exportar log de auditoria em arquivo texto formatado para download
app.MapGet("/api/audit-logs/export", async (JobHunterDbContext db) =>
{
    var list = await db.JobAuditLogs.OrderByDescending(x => x.Id).Take(300).ToListAsync();
    var sb = new System.Text.StringBuilder();
    sb.AppendLine("================================================================================");
    sb.AppendLine($"JOBHUNTER AI - LOG COMPLETO DE AUDITORIA & DESCARTE DE VAGAS");
    sb.AppendLine($"Gerado em: {DateTime.Now:dd/MM/yyyy HH:mm:ss} | Total de registros: {list.Count}");
    sb.AppendLine("================================================================================\n");

    foreach (var item in list)
    {
        sb.AppendLine($"[{item.CreatedAt.ToLocalTime():yyyy-MM-dd HH:mm:ss}] VAGA: {item.JobTitle}");
        sb.AppendLine($"EMPRESA: {item.Company} | LOCAL: {item.Location ?? "N/A"} | PLATAFORMA: {item.Platform}");
        sb.AppendLine($"DECISÃO: {item.Decision.ToUpper()}");
        sb.AppendLine($"MOTIVO / DETALHES: {item.RejectionReason}");
        if (!string.IsNullOrWhiteSpace(item.MatchDetails))
        {
            sb.AppendLine($"INFO TÉCNICA: {item.MatchDetails}");
        }
        if (!string.IsNullOrWhiteSpace(item.JobUrl))
        {
            sb.AppendLine($"LINK: {item.JobUrl}");
        }
        sb.AppendLine(new string('-', 80));
    }

    byte[] bytes = System.Text.Encoding.UTF8.GetBytes(sb.ToString());
    return Results.File(bytes, "text/plain; charset=utf-8", $"jobhunter_audit_log_{DateTime.Now:yyyyMMdd_HHmmss}.txt");
});

// 12. Limpar logs de auditoria se desejar
app.MapPost("/api/audit-logs/clear", async (JobHunterDbContext db) =>
{
    db.JobAuditLogs.RemoveRange(db.JobAuditLogs);
    await db.SaveChangesAsync();
    return Results.Ok(new { message = "Auditoria limpa com sucesso!" });
});

// 13. Abrir arquivo de log bruto em formato texto no navegador (estilo log do IIS)
app.MapGet("/api/logs/raw", () =>
{
    string logPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "logs", "execution.log");
    if (!File.Exists(logPath))
    {
        return Results.Text($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [INFO] Nenhum log de execução registrado ainda.", "text/plain; charset=utf-8");
    }
    return Results.File(logPath, "text/plain; charset=utf-8");
});

// 14. Download do arquivo de log físico (.log / .txt)
app.MapGet("/api/logs/download", () =>
{
    string logPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "logs", "execution.log");
    if (!File.Exists(logPath))
    {
        return Results.NotFound("Arquivo de log ainda não gerado.");
    }
    return Results.File(logPath, "text/plain; charset=utf-8", $"jobhunter_execution_{DateTime.Now:yyyyMMdd_HHmmss}.log");
});

// 15. Limpar arquivo de log bruto
app.MapPost("/api/logs/clear", () =>
{
    JobHunterService.ClearLogFile();
    return Results.Ok(new { message = "Arquivo de log físico limpo com sucesso!" });
});

// 16. Portal de Documentação Viva (leitura direta dos arquivos Markdown do repositório)
app.MapGet("/docs", () =>
{
    string htmlPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "docs", "index.html");
    return File.Exists(htmlPath)
        ? Results.File(htmlPath, "text/html; charset=utf-8")
        : Results.NotFound("Portal de documentação não encontrado.");
}).ExcludeFromDescription();

app.MapGet("/api/docs/manifest", () =>
{
    string rootDir = Directory.GetCurrentDirectory();
    object[] catalog = new object[]
    {
        // Visão do Usuário / Negócio
        new { id = "user-guia-rapido", audience = "user", group = "Primeiros Passos", title = "Guia Rápido de Uso", description = "Como configurar perfil, currículos, login e rodar sua primeira busca segura.", path = "docs/user/guia-rapido.md", icon = "fa-rocket" },
        new { id = "user-filtros-modos", audience = "user", group = "Operação & Negócio", title = "Filtros, Modos e Regras", description = "CaptureOnly vs RealApply, Super Filtros, Links Salvos, triagem e auditoria.", path = "docs/user/filtros-e-modos.md", icon = "fa-sliders-h" },
        new { id = "user-solucao-problemas", audience = "user", group = "Suporte", title = "Solução de Problemas (FAQ)", description = "Código 2FA do Indeed, sessão expirada, mudança de layout do LinkedIn e saldo IA.", path = "docs/user/solucao-problemas.md", icon = "fa-life-ring" },

        // Visão do Desenvolvedor / Técnico
        new { id = "dev-visao-geral", audience = "dev", group = "Visão Geral", title = "README do Projeto", description = "Apresentação técnica, stack, recursos principais e visão geral do repositório.", path = "README.md", icon = "fa-home" },
        new { id = "dev-setup", audience = "dev", group = "Ambiente", title = "Setup Local e Segurança", description = "Pré-requisitos (.NET 8, SQL Server, Playwright), segredos e perfil de exemplo.", path = "docs/dev/setup-local.md", icon = "fa-terminal" },
        new { id = "dev-arquitetura", audience = "dev", group = "Arquitetura", title = "Arquitetura, Fluxos e Banco", description = "Diagramas Mermaid, pipeline de scraping/triagem, modelos e schema SQL Server.", path = "docs/dev/arquitetura.md", icon = "fa-project-diagram" },
        new { id = "dev-roadmap", audience = "dev", group = "Evolução", title = "Roadmap: SOLID, Clean Code & IA", description = "Registro de dívida técnica e plano estruturado de refatoração e evolução futura.", path = "docs/dev/roadmap-evolucao.md", icon = "fa-road" },
        new { id = "dev-adr-001", audience = "dev", group = "Decisões (ADRs)", title = "ADR 001 — Playwright e Sessões", description = "Por que automação via Playwright com StorageState e suporte ao layout SDUI.", path = "docs/dev/adr/001-automacao-playwright-sessao.md", icon = "fa-balance-scale" },
        new { id = "dev-adr-002", audience = "dev", group = "Decisões (ADRs)", title = "ADR 002 — Triagem Híbrida (Regras + LLM)", description = "Por que combinar regras determinísticas em C# com IA apenas onde agrega valor.", path = "docs/dev/adr/002-triagem-hibrida-regras-e-llm.md", icon = "fa-brain" },
        new { id = "dev-adr-003", audience = "dev", group = "Decisões (ADRs)", title = "ADR 003 — Microsoft.Extensions.AI e AI-First", description = "Migração para IChatClient na nuvem, lote JSON AI-First por etapa e Memória de Respostas (LearnedAnswers).", path = "docs/dev/adr/003-microsoft-extensions-ai-e-motor-ai-first.md", icon = "fa-microchip" },
        new { id = "dev-adr-004", audience = "dev", group = "Decisões (ADRs)", title = "ADR 004 — Autenticação JWT Bearer e PBKDF2", description = "Proteção de APIs com JWT Bearer, hash PBKDF2-SHA256, Rate Limiting e middleware Fail-Closed.", path = "docs/dev/adr/004-autenticacao-jwt-bearer-e-protecao-api.md", icon = "fa-shield-alt" }
    };

    var enriched = catalog.Select((dynamic item) =>
    {
        string full = Path.Combine(rootDir, ((string)item.path).Replace('/', Path.DirectorySeparatorChar));
        bool exists = File.Exists(full);
        DateTime? updatedAt = exists ? File.GetLastWriteTimeUtc(full) : null;
        return new
        {
            item.id,
            item.audience,
            item.group,
            item.title,
            item.description,
            item.path,
            item.icon,
            exists,
            updatedAt
        };
    });

    return Results.Ok(new
    {
        appName = "JobHunter AI",
        swaggerUrl = "/swagger",
        docs = enriched
    });
}).WithTags("Documentação");

app.MapGet("/api/docs/content", async (string path) =>
{
    if (string.IsNullOrWhiteSpace(path))
        return Results.BadRequest(new { message = "Parâmetro 'path' é obrigatório." });

    string normalized = path.Replace('\\', '/').Trim().TrimStart('/');
    if (normalized.Contains("..") || !normalized.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
        return Results.BadRequest(new { message = "Caminho de documentação inválido." });

    bool isAllowed = normalized.Equals("README.md", StringComparison.OrdinalIgnoreCase)
        || normalized.StartsWith("docs/", StringComparison.OrdinalIgnoreCase);

    if (!isAllowed)
        return Results.Forbid();

    string rootDir = Path.GetFullPath(Directory.GetCurrentDirectory());
    string fullPath = Path.GetFullPath(Path.Combine(rootDir, normalized.Replace('/', Path.DirectorySeparatorChar)));

    if (!fullPath.StartsWith(rootDir, StringComparison.OrdinalIgnoreCase) || !File.Exists(fullPath))
        return Results.NotFound(new { message = $"Documento '{normalized}' não encontrado." });

    string content = await File.ReadAllTextAsync(fullPath, System.Text.Encoding.UTF8);
    var fi = new FileInfo(fullPath);

    return Results.Ok(new
    {
        path = normalized,
        content,
        updatedAt = fi.LastWriteTimeUtc
    });
}).WithTags("Documentação");


// Inicializar tabelas se necessário
using (var scope = app.Services.CreateScope())
{
    try
    {
        var db = scope.ServiceProvider.GetRequiredService<JobHunterDbContext>();
        db.Database.EnsureCreated();
        db.Database.ExecuteSqlRaw(@"
            IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'JobDiagnostics')
            BEGIN
                CREATE TABLE JobDiagnostics (
                    Id INT IDENTITY(1,1) PRIMARY KEY,
                    JobApplicationId INT NULL,
                    JobTitle NVARCHAR(255) NOT NULL,
                    Company NVARCHAR(255) NOT NULL,
                    StepNumber INT NOT NULL,
                    IssueDetected NVARCHAR(500) NOT NULL,
                    AiDiagnosis NVARCHAR(MAX) NULL,
                    AiActionsExecuted NVARCHAR(MAX) NULL,
                    Resolved BIT NOT NULL DEFAULT 0,
                    CreatedAt DATETIME2 NOT NULL DEFAULT GETUTCDATE()
                );
            END

            IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'JobSearchQueries')
            BEGIN
                CREATE TABLE JobSearchQueries (
                    Id INT IDENTITY(1,1) PRIMARY KEY,
                    Platform NVARCHAR(100) NOT NULL DEFAULT 'LinkedIn',
                    SearchUrl NVARCHAR(MAX) NOT NULL,
                    QueryParams NVARCHAR(500) NOT NULL DEFAULT '',
                    Scope NVARCHAR(50) NOT NULL DEFAULT 'All',
                    TargetStack NVARCHAR(100) NOT NULL DEFAULT 'Auto',
                    DatePosted NVARCHAR(50) NOT NULL DEFAULT 'all',
                    ResultsFound INT NOT NULL DEFAULT 0,
                    CreatedAt DATETIME2 NOT NULL DEFAULT GETUTCDATE()
                );
            END

            IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'JobAuditLogs')
            BEGIN
                CREATE TABLE JobAuditLogs (
                    Id INT IDENTITY(1,1) PRIMARY KEY,
                    JobTitle NVARCHAR(255) NOT NULL,
                    Company NVARCHAR(255) NOT NULL,
                    Location NVARCHAR(255) NULL,
                    JobUrl NVARCHAR(1000) NULL,
                    Platform NVARCHAR(50) NOT NULL DEFAULT 'LinkedIn',
                    Decision NVARCHAR(50) NOT NULL,
                    RejectionReason NVARCHAR(500) NOT NULL,
                    MatchDetails NVARCHAR(MAX) NULL,
                    CreatedAt DATETIME2 NOT NULL DEFAULT GETUTCDATE()
                );
            END

            IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'SavedSearches')
            BEGIN
                CREATE TABLE SavedSearches (
                    Id INT IDENTITY(1,1) PRIMARY KEY,
                    Title NVARCHAR(255) NOT NULL,
                    SearchUrl NVARCHAR(MAX) NOT NULL,
                    Description NVARCHAR(500) NULL,
                    CreatedAt DATETIME2 NOT NULL DEFAULT GETUTCDATE()
                );
            END

            IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'LearnedAnswers')
            BEGIN
                CREATE TABLE LearnedAnswers (
                    Id INT IDENTITY(1,1) PRIMARY KEY,
                    NormalizedQuestion NVARCHAR(400) NOT NULL UNIQUE,
                    OriginalQuestion NVARCHAR(500) NOT NULL,
                    FieldType NVARCHAR(50) NOT NULL DEFAULT 'text',
                    Answer NVARCHAR(1000) NOT NULL,
                    Source NVARCHAR(50) NOT NULL DEFAULT 'AI',
                    HitCount INT NOT NULL DEFAULT 1,
                    LastUsedAt DATETIME2 NOT NULL DEFAULT GETUTCDATE(),
                    CreatedAt DATETIME2 NOT NULL DEFAULT GETUTCDATE()
                );
            END
        ");

        // Pre-seed com as sugestões salvas do LinkedIn caso a tabela esteja vazia
        if (!db.SavedSearches.Any())
        {
            db.SavedSearches.AddRange(
                new SavedSearch
                {
                    Title = "Filtro 1: Desenvolvedor Web / Full Stack (Preferências)",
                    SearchUrl = "https://www.linkedin.com/jobs/search-results/?currentJobId=4455015571&keywords=Desenvolvedor%20da%20web%20or%20Desenvolvedor%20or%20Desenvolvedor%20full%20stack%2C%20on-site%20or%20hybrid&origin=PREFERENCES_LANDING&originToLandingJobPostings=4455015571%2C4474283161%2C4468311944&geoId=106005988",
                    Description = "Sugestão direta do LinkedIn gerada pelas preferências de cargo (Desenvolvedor Web / Full Stack).",
                    CreatedAt = DateTime.UtcNow
                },
                new SavedSearch
                {
                    Title = "Filtro 2: Senior Full Stack Developer .NET (Qualificações)",
                    SearchUrl = "https://www.linkedin.com/jobs/search-results/?currentJobId=4471214670&showHowYouFit=HOW_YOU_FIT&keywords=senior%20full%20stack%20developer%20.net&origin=QUALIFICATION_LANDING&referralSearchId=zp1TtiIq0YjsaZX39PvZbg%3D%3D&geoId=90009580&f_AL=true",
                    Description = "Sugestão direta do LinkedIn baseada nas qualificações do perfil (Senior Full Stack .NET com Easy Apply).",
                    CreatedAt = DateTime.UtcNow
                }
            );
            db.SaveChanges();
            Console.WriteLine("[SYNC DB] Links sugeridos do LinkedIn inseridos com sucesso na tabela SavedSearches!");
        }

        // Sincronizar candidaturas confirmadas enviadas no perfil do LinkedIn do Bruno
        var sqlDev = db.JobApplications.FirstOrDefault(j => j.JobTitle.Contains("SQL Developer") && j.Company.Contains("InterEx"));
        if (sqlDev != null && sqlDev.Status != "Candidatada")
        {
            sqlDev.Status = "Candidatada";
            sqlDev.AppliedAt = DateTime.UtcNow.AddHours(-1);
            db.SaveChanges();
            Console.WriteLine("[SYNC DB] SQL Developer (InterEx Group) sincronizada para Candidatada!");
        }

        var aclJob = db.JobApplications.FirstOrDefault(j => j.Company.Contains("ACL") || j.JobTitle.Contains("Data Engineer"));
        if (aclJob != null)
        {
            if (aclJob.Status != "Candidatada")
            {
                aclJob.Status = "Candidatada";
                aclJob.AppliedAt = DateTime.UtcNow.AddHours(-1);
                db.SaveChanges();
            }
        }
        else
        {
            db.JobApplications.Add(new JobApplication
            {
                Platform = "LinkedIn",
                ExternalJobId = "acl-data-engineer",
                JobTitle = "Data Engineer",
                Company = "ACL (Powered by DataArt)",
                Location = "América Latina (Remoto)",
                JobUrl = "https://www.linkedin.com/my-items/saved-jobs/",
                DetectedStack = "DotNet_Backend",
                ResumeUsed = "Bruno_Nascimento_CV_NET_Backend_EN.docx",
                Status = "Candidatada",
                IsSimulation = false,
                Notes = "Candidatura confirmada enviada diretamente pelo LinkedIn.",
                AppliedAt = DateTime.UtcNow.AddHours(-1),
                CreatedAt = DateTime.UtcNow.AddHours(-1)
            });
            db.SaveChanges();
            Console.WriteLine("[SYNC DB] Data Engineer (ACL) registrada como Candidatada!");
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[AVISO DB INIT] {ex.Message}");
    }
}

Console.WriteLine("==================================================");
Console.WriteLine("🚀 JobHunterApp rodando com suporte a STOP & Limites!");
Console.WriteLine("🌐 Painel React disponível em: http://localhost:5000");
Console.WriteLine("📖 Portal de Documentação em:  http://localhost:5000/docs");
Console.WriteLine("⚡ Swagger / OpenAPI em:       http://localhost:5000/swagger");
Console.WriteLine("==================================================");

var configuredUrls = Environment.GetEnvironmentVariable("ASPNETCORE_URLS");
if (string.IsNullOrWhiteSpace(configuredUrls))
{
    app.Run("http://localhost:5000");
}
else
{
    app.Run();
}
 
public record BatchStatusRequest(List<int> Ids, string Status);
public record BatchRetryRequest(List<int> Ids);
public record CreateSavedSearchRequest(string Title, string SearchUrl, string? Description);
public record SubmitCodeRequest(string Code);
public record LoginRequest(string Username, string Password);
