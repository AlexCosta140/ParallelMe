using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using System.Threading.RateLimiting;
using apiParallelMe.Configuracoes;
using apiParallelMe.Middlewares;
using apiParallelMe.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ParallelMe.Application.Abstractions.Seguranca;
using ParallelMe.Application.Abstractions.Usuarios;
using ParallelMe.Application.DependencyInjection;
using ParallelMe.Domain.Entities.Usuarios;
using ParallelMe.Infrastructure.DependencyInjection;
using ParallelMe.Infrastructure.Repositories.IA;


var builder = WebApplication.CreateBuilder(args);

// --------------------------------------------------
// SERVICOS BASICOS
// --------------------------------------------------

builder.Services.AddControllers();
var origensFlutterWeb = (builder.Configuration.GetSection("FlutterWeb:Origens").Get<string[]>() ?? [])
    .Where(origem => !string.IsNullOrWhiteSpace(origem))
    .Select(origem => origem.Trim().TrimEnd('/'))
    .ToArray();
if (origensFlutterWeb.Length > 0)
{
    if (origensFlutterWeb.Any(origem => !Uri.TryCreate(origem, UriKind.Absolute, out var uri) ||
        (uri.Scheme != "https" && uri.Scheme != "http") ||
        !string.Equals(origem, uri.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase) ||
        !string.IsNullOrEmpty(uri.UserInfo) || origem.Contains('*')))
        throw new InvalidOperationException("FlutterWeb:Origens deve conter origens HTTP ou HTTPS completas e sem curingas.");

    builder.Services.AddCors(opcoes => opcoes.AddPolicy("FlutterWeb", politica => politica
        .WithOrigins(origensFlutterWeb)
        .WithHeaders("Authorization", "Content-Type", "Accept", "If-Match")
        .WithMethods("GET", "POST", "PUT", "PATCH", "DELETE")));
}

builder.Services.AddHealthChecks()
    .AddCheck<ProntidaoBanco>("sql-server", tags: ["prontidao"], timeout: TimeSpan.FromSeconds(3));

builder.Services.AddApplication();

builder.Services.AddInfrastructure(builder.Configuration);
var simularIa = builder.Configuration.GetValue<bool>("IA:SimulacaoLocal:Habilitada");
builder.Services.RemoveAll<IProvedorConversas>();
builder.Services.AddScoped<IProvedorConversas>(services =>
{
    var simulacao = services.GetRequiredService<ConfiguracaoSimulacaoIa>();
    return simulacao.Habilitada
        ? new ProvedorConversasSimulado(simulacao.Atraso, simulacao.Falhar)
        : ActivatorUtilities.CreateInstance<OpenAiConversas>(services);
});
builder.Services.AddSingleton(services => ConfiguracaoSimulacaoIa.Ler(
    services.GetRequiredService<IConfiguration>(), services.GetRequiredService<IHostEnvironment>()));

if (simularIa || !string.IsNullOrWhiteSpace(builder.Configuration["OpenAI:ApiKey"]) ||
    builder.Configuration.GetValue<bool>("OpenAI:ProcessarReservasVencidas"))
    builder.Services.AddHostedService<GeracoesVencidasWorker>();
if (builder.Configuration.GetValue("Armazenamento:ProcessarExpurgoAnexos", true))
    builder.Services.AddHostedService<ExpurgoAnexosHistoriaWorker>();
if (builder.Configuration.GetValue("Missoes:ProcessarLembretes", true))
    builder.Services.AddHostedService<LembretesMissoesWorker>();
if (builder.Configuration.GetValue<bool>("Vidas:ProcessarExpurgos"))
    builder.Services.AddHostedService<ExpurgoVidasWorker>();
if (builder.Configuration.GetValue<bool>("Vidas:ProcessarExpurgoConteudos"))
    builder.Services.AddHostedService<ExpurgoConteudosWorker>();
if (builder.Configuration.GetValue("Armazenamento:ProcessarAlertas", true))
    builder.Services.AddHostedService<AlertasArmazenamentoWorker>();
if (builder.Configuration.GetValue<bool>("Assinaturas:ProcessarEncerramentos"))
    builder.Services.AddHostedService<EncerramentoAssinaturasWorker>();
if (!string.IsNullOrWhiteSpace(builder.Configuration["ConfirmacaoEmail:Smtp:Host"]))
    builder.Services.AddHostedService<ConfirmacaoEmailWorker>();

if (!string.IsNullOrWhiteSpace(builder.Configuration["Armazenamento:Nuvem:ContainerUrl"]))
    builder.Services.AddHostedService<ObjetosPrivadosWorker>();
builder.Services.AddHttpClient("PushFcm");
builder.Services.AddMemoryCache();
builder.Services.AddHttpClient(nameof(ValidadorIdentidadeExterna), cliente => cliente.Timeout = TimeSpan.FromSeconds(8))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddSingleton<ParallelMe.Infrastructure.Repositories.Seguranca.IValidadorIdentidadeExterna, ValidadorIdentidadeExterna>();
builder.Services.AddSingleton<ParallelMe.Infrastructure.Repositories.Notificacoes.ITransportePush>(sp =>
    new ParallelMe.Infrastructure.Repositories.Notificacoes.TransportePushFcm(
        sp.GetRequiredService<IHttpClientFactory>().CreateClient("PushFcm"), builder.Configuration));
if (builder.Configuration.GetValue<bool>("Push:Habilitado"))
    builder.Services.AddHostedService<EntregaPushWorker>();

builder.Services.AddOpenApi();

builder.Services.AddScoped<ITokenService, TokenService>();

// --------------------------------------------------
// CONFIGURACOES JWT
// --------------------------------------------------

var jwtConfiguracoes = builder.Configuration
    .GetSection(JwtConfiguracoes.Secao)
    .Get<JwtConfiguracoes>()
    ?? throw new InvalidOperationException(
        "As configurações JWT não foram encontradas.");

builder.Services.Configure<JwtConfiguracoes>(
    builder.Configuration.GetSection(JwtConfiguracoes.Secao));

if (string.IsNullOrWhiteSpace(jwtConfiguracoes.Issuer))
{
    throw new InvalidOperationException(
        "O emissor do JWT não foi configurado.");
}

if (string.IsNullOrWhiteSpace(jwtConfiguracoes.Audience))
{
    throw new InvalidOperationException(
        "O público-alvo do JWT não foi configurado.");
}

if (jwtConfiguracoes.AccessTokenMinutes is < 1 or > 60)
{
    throw new InvalidOperationException(
        "A duração do JWT deve estar entre 1 e 60 minutos.");
}

var chaveSecretaBase64 =
    builder.Configuration["Jwt:SecretKey"];

if (string.IsNullOrWhiteSpace(chaveSecretaBase64))
{
    throw new InvalidOperationException(
        "A chave secreta JWT não foi configurada.");
}

byte[] chaveSecreta;

try
{
    chaveSecreta = Convert.FromBase64String(
        chaveSecretaBase64);
}
catch (FormatException)
{
    throw new InvalidOperationException(
        "A chave secreta JWT não está em formato Base64 válido.");
}

if (chaveSecreta.Length < 64)
{
    throw new InvalidOperationException(
        "A chave secreta JWT deve possuir pelo menos 64 bytes.");
}



builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;

        options.TokenValidationParameters =
            new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = jwtConfiguracoes.Issuer,

                ValidateAudience = true,
                ValidAudience = jwtConfiguracoes.Audience,

                ValidateIssuerSigningKey = true,
                IssuerSigningKey =
                    new SymmetricSecurityKey(chaveSecreta),

                ValidAlgorithms =
                [
                    SecurityAlgorithms.HmacSha256
                ],

                RequireSignedTokens = true,
                RequireExpirationTime = true,
                ValidateLifetime = true,

                ClockSkew = TimeSpan.FromSeconds(30)
            };

        // --------------------------------------------------
        // VALIDACAO DA SESSAO EM CADA REQUISICAO
        // --------------------------------------------------

        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = async context =>
            {
                var usuarios = context.Principal?.FindAll("sub").ToArray();
                var sessoes = context.Principal?.FindAll("sid").ToArray();
                if (usuarios is not { Length: 1 } || sessoes is not { Length: 1 })
                {
                    context.Fail("Token com identificadores ausentes ou ambíguos.");
                    return;
                }
                var usuarioIdClaim = usuarios[0].Value;
                var sessaoIdClaim = sessoes[0].Value;

                var claimsTrocaSenha = context.Principal?
                    .FindAll("pwd_change_only").ToArray();

                if (claimsTrocaSenha is null || claimsTrocaSenha.Length != 1 ||
                    claimsTrocaSenha[0].Value is not ("true" or "false"))
                {
                    context.Fail("Informação de troca de senha inválida.");
                    return;
                }

                var exigeTrocaSenha = claimsTrocaSenha[0].Value == "true";

                if (!Guid.TryParse(usuarioIdClaim, out var usuarioId) ||
                    !Guid.TryParse(sessaoIdClaim, out var sessaoId) ||
                    usuarioId == Guid.Empty || sessaoId == Guid.Empty)
                {
                    context.Fail("Token sem identificadores válidos.");
                    return;
                }

                try
                {
                    var autenticacaoRepository =
                        context.HttpContext.RequestServices
                            .GetRequiredService<IAutenticacaoRepository>();

                    var usuarioRepository =
                        context.HttpContext.RequestServices
                            .GetRequiredService<IUsuarioRepository>();

                    var sessao =
                        await autenticacaoRepository.ObterSessaoAtivaPorIdAsync(
                            sessaoId,
                            context.HttpContext.RequestAborted);

                    if (sessao is null ||
                        sessao.UsuarioId != usuarioId ||
                        sessao.DataExpiracao <= DateTime.UtcNow)
                    {
                        context.Fail("Sessão inválida ou encerrada.");
                        return;
                    }

                    var usuario =
                        await usuarioRepository.ObterPorIdAsync(
                            usuarioId,
                            context.HttpContext.RequestAborted);

                    if (usuario is null ||
                        usuario.StatusConta != StatusContaEnum.Ativa ||
                        !usuario.EmailConfirmado ||
                        (usuario.BloqueadoAte is not null &&
                         usuario.BloqueadoAte > DateTime.UtcNow))
                    {
                        context.Fail("Conta indisponível.");
                        return;
                    }

                    if (usuario.Credencial is null ||
                        usuario.Credencial.ExigirTrocaSenha != exigeTrocaSenha)
                    {
                        context.Fail("Credencial indisponível ou token desatualizado.");
                        return;
                    }
                }
                catch (OperationCanceledException)
                    when (context.HttpContext.RequestAborted.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    var logger = context.HttpContext.RequestServices
                        .GetRequiredService<ILoggerFactory>()
                        .CreateLogger("ValidacaoJWT");

                    logger.LogError(
                        ex,
                        "Erro ao validar sessão. UsuarioId: {UsuarioId}, SessaoId: {SessaoId}",
                        usuarioId,
                        sessaoId);

                    context.Fail("Não foi possível validar a sessão.");
                }
            }
        };
    });

// --------------------------------------------------
// AUTORIZACAO
// --------------------------------------------------

builder.Services.AddAuthorization(options =>
{
    var acessoCompleto = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .RequireClaim("pwd_change_only", "false")
        .Build();

    // Política padrão para endpoints com [Authorize].
    options.DefaultPolicy = acessoCompleto;

    // Protege também endpoints sem [AllowAnonymous]
    // que não tenham uma política explícita.
    options.FallbackPolicy = acessoCompleto;

    // Política exclusiva para a futura troca obrigatória de senha.
    options.AddPolicy(
        "TrocaSenhaObrigatoria",
        policy =>
        {
            policy.RequireAuthenticatedUser();
            policy.RequireClaim("pwd_change_only", "true");
        });

    // Permite encerrar sessões mesmo quando a troca de senha
    // é obrigatória.
    options.AddPolicy(
        "LogoutAutenticado",
        policy =>
        {
            policy.RequireAuthenticatedUser();
        });
});

// --------------------------------------------------
// LIMITACAO DE REQUISICOES
// --------------------------------------------------

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode =
        StatusCodes.Status429TooManyRequests;

    options.AddPolicy("CadastroUsuario", context =>
    {
        var ip = context.Connection.RemoteIpAddress?.ToString()
                 ?? "IP-NAO-IDENTIFICADO";

        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: ip,
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            });
    });

    options.AddPolicy("LeituraInicializacaoPublica", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "IP-NAO-IDENTIFICADO",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 30,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));

    options.AddPolicy("LoginUsuario", context =>
    {
        var ip = context.Connection.RemoteIpAddress?.ToString()
                 ?? "IP-NAO-IDENTIFICADO";

        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: ip,
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            });
    });

    options.AddPolicy("ReautenticacaoSensivel", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.User.FindFirst("sub")?.Value ?? context.Connection.RemoteIpAddress?.ToString() ?? "IP-NAO-IDENTIFICADO",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(15),
                QueueLimit = 0,
                AutoReplenishment = true
            }));

    options.AddPolicy("GeracaoConversa", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "IP-NAO-IDENTIFICADO",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 12,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));

    options.AddPolicy("EscritaChatVida", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.User.FindFirst("sub")?.Value ?? context.Connection.RemoteIpAddress?.ToString() ?? "IP-NAO-IDENTIFICADO",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 60,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));

    options.AddPolicy("PesquisaHistoricoVida", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.User.FindFirst("sub")?.Value ?? context.Connection.RemoteIpAddress?.ToString() ?? "IP-NAO-IDENTIFICADO",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 30,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));

    options.OnRejected = async (context, cancellationToken) =>
    {
        context.HttpContext.Response.ContentType =
            "application/problem+json";

        var problema = new
        {
            type = "about:blank",
            title = "Limite de tentativas excedido",
            status = StatusCodes.Status429TooManyRequests,
            detail = "Você realizou muitas solicitações. Aguarde um minuto e tente novamente."
        };

        await context.HttpContext.Response.WriteAsJsonAsync(
            problema,
            cancellationToken);
    };
});

// --------------------------------------------------
// CONSTRUCAO DA APLICACAO
// --------------------------------------------------

var app = builder.Build();
_ = app.Services.GetRequiredService<ConfiguracaoSimulacaoIa>();

app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
    {
        context.Response.OnStarting(() =>
        {
            context.Response.Headers["Cache-Control"] = "no-store";
            context.Response.Headers["Pragma"] = "no-cache";
            return Task.CompletedTask;
        });
    }
    await next(context);
});

app.UseMiddleware<TratamentoErrosMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("../openapi/v1.json", "ParallelMe API v1");
    });
}

app.UseHttpsRedirection();

var pastaFlutter = builder.Configuration["FlutterWeb:DiretorioBuild"];
if (!string.IsNullOrWhiteSpace(pastaFlutter))
{
    var diretorio = Path.GetFullPath(pastaFlutter, app.Environment.ContentRootPath);
    if (!File.Exists(Path.Combine(diretorio, "index.html")) ||
        !File.Exists(Path.Combine(diretorio, "flutter_bootstrap.js")))
        throw new InvalidOperationException("FlutterWeb:DiretorioBuild deve apontar para o build Web do Flutter.");

    var arquivos = new PhysicalFileProvider(diretorio);
    app.Lifetime.ApplicationStopped.Register(arquivos.Dispose);
    var tipos = new FileExtensionContentTypeProvider();
    tipos.Mappings[".wasm"] = "application/wasm";

    app.UseWhen(context => !context.Request.Path.StartsWithSegments("/api") &&
        !context.Request.Path.StartsWithSegments("/health") &&
        !context.Request.Path.StartsWithSegments("/openapi"), web =>
    {
        web.UseDefaultFiles(new DefaultFilesOptions { FileProvider = arquivos });
        web.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = arquivos,
            ContentTypeProvider = tipos,
            OnPrepareResponse = resposta => resposta.Context.Response.Headers.CacheControl = "no-cache"
        });
    });
}

app.UseRouting();

if (origensFlutterWeb.Length > 0)
    app.UseCors("FlutterWeb");

app.UseAuthentication();

app.UseRateLimiter();

app.UseAuthorization();

app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = registro => registro.Tags.Contains("prontidao")
}).AllowAnonymous();

app.MapControllers();

app.Run();


public partial class Program
{
}
