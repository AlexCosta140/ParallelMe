using ParallelMe.Infrastructure.Repositories.Admin;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using ParallelMe.Domain.Entities.Seguranca;
using ParallelMe.Domain.Entities.Usuarios;
using ParallelMe.Application.Abstractions.Notificacoes;
using ParallelMe.Application.DTOs.Notificacoes;
using ParallelMe.Infrastructure.Repositories.Notificacoes;
using ParallelMe.Infrastructure.Repositories.Usuarios;
using System.Text;
using System.Text.Json;

using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Security;

namespace ParallelMe.Tests.Integration.Notificacoes;

[CollectionDefinition("Outbox SQL exclusivo", DisableParallelization = true)]
public sealed class OutboxSqlCollection;

[Collection("Outbox SQL exclusivo")]
public sealed class NotificacoesEmailSqlIntegrationTests
{
    private const string Issuer = "ParallelMe.Tests";
    private static readonly byte[] Chave = Enumerable.Range(0, 64).Select(i => (byte)i).ToArray();

    [Fact]
    public async Task CaixaEAlertasProtegemDadosEEnfileiramApenasParaInscritos()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        var opcoes = new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(conexao).Options;
        await using var db = new ParallelMeDbContext(opcoes);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());

        var operador = NovoUsuario();
        var usuario = NovoUsuario();
        var uid = operador.UsuarioId;
        var titular = usuario.UsuarioId;
        var perfil = Guid.NewGuid();
        var admin = Guid.NewGuid();
        var primeira = Guid.NewGuid();
        var segunda = Guid.NewGuid();
        var anterior = Guid.NewGuid();
        const string caixa = "/api/notificacoes";
        const string preferencias = caixa + "/preferencias/alertas-cota/email";
        const string fila = "/api/admin/notificacoes/email";

        using var fabrica = new FabricaApi(conexao, opcoes);
        using var cliente = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var equipe = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        try
        {
            db.AddRange(operador, usuario);
            await db.SaveChangesAsync();
            var sessaoEquipe = Sessao.Criar(uid, null, null, null, DateTime.UtcNow.AddMinutes(30));
            var sessaoUsuario = Sessao.Criar(titular, null, null, null, DateTime.UtcNow.AddMinutes(30));
            db.AddRange(sessaoEquipe, sessaoUsuario);
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT admin.Administradores (AdministradorId, UsuarioId) VALUES ({admin}, {uid});
                INSERT admin.PerfisAcesso (PerfilAcessoId, Codigo, Nome) VALUES ({perfil}, {perfil.ToString("N")}, N'Monitor de teste');
                INSERT admin.AdministradorPerfis (AdministradorId, PerfilAcessoId) VALUES ({admin}, {perfil});
                INSERT admin.PerfilPermissoes (PerfilAcessoId, PermissaoId)
                SELECT {perfil}, PermissaoId FROM admin.Permissoes WHERE Codigo = 'NOTIFICACOES.CONSULTAR_ENTREGAS_EMAIL';
                """);

            await Conferir(cliente.GetAsync(preferencias), HttpStatusCode.Unauthorized);
            Autenticar(cliente, sessaoUsuario);
            Autenticar(equipe, sessaoEquipe);
            await Conferir(cliente.GetAsync(fila), HttpStatusCode.Forbidden);

            var estadoInicial = await cliente.GetFromJsonAsync<PreferenciaAlertaCotaEmail[]>(preferencias);
            Assert.Equal(4, estadoInicial!.Length);
            Assert.All(estadoInicial, e => Assert.False(e.Inscrito));
            await InserirAlertaAsync(db, anterior, titular, DateTime.UtcNow.AddMinutes(-1), arquivada: true);

            Assert.All(await Salvar<PreferenciaAlertaCotaEmail[]>(cliente.PutAsync(preferencias, null), HttpStatusCode.OK),
                e => Assert.True(e.Inscrito));
            await InserirAlertaAsync(db, primeira, titular, null);

            var rotaAlerta = $"{caixa}/{primeira}";
            Assert.False((await cliente.GetFromJsonAsync<NotificacaoUsuario>(rotaAlerta))!.Lida);
            await Conferir(equipe.GetAsync(rotaAlerta), HttpStatusCode.NotFound);
            await Conferir(equipe.DeleteAsync($"{rotaAlerta}/lida"), HttpStatusCode.NotFound);
            await Conferir(cliente.PutAsync($"{caixa}/lidas", null), HttpStatusCode.OK);
            Assert.True((await cliente.GetFromJsonAsync<NotificacaoUsuario>(rotaAlerta))!.Lida);
            Assert.False((await cliente.GetFromJsonAsync<NotificacaoUsuario>($"{caixa}/{anterior}"))!.Lida);
            await Conferir(cliente.DeleteAsync($"{rotaAlerta}/lida"), HttpStatusCode.NoContent);
            Assert.Null((await cliente.GetFromJsonAsync<NotificacaoUsuario>(rotaAlerta))!.DataLeitura);

            using var escopo = fabrica.Services.CreateScope();
            var alertas = escopo.ServiceProvider.GetRequiredService<AlertasCotaEmail>();
            var confirmacao = escopo.ServiceProvider.GetRequiredService<ConfirmacaoEmail>();
            Assert.Equal(1, await alertas.EnfileirarAsync(default));
            Assert.Equal(0, await alertas.EnfileirarAsync(default));
            Assert.False(await db.Database.SqlQuery<int>($"""
                SELECT 1 AS [Value] FROM notificacoes.EmailOutbox WHERE EmailOutboxId = {anterior}
                """).AnyAsync());
            var transporte = new TransporteTeste();
            var entrega = new EntregaConfirmacaoEmail(db, confirmacao, transporte);
            Assert.True(await entrega.ProcessarAsync(default));
            Assert.Equal(usuario.Email, Assert.Single(transporte.Destinos));

            var itens = await equipe.GetFromJsonAsync<EntregaEmail[]>($"{fila}?tipo=ALERTA_COTA_ARMAZENAMENTO&status=ENVIADO");
            Assert.Contains(itens!, e => e.EmailOutboxId == primeira);
            using var detalhe = await equipe.GetFromJsonAsync<JsonDocument>($"{fila}/{primeira}");
            Assert.Equal("ENVIADO", detalhe!.RootElement.GetProperty("status").GetString());
            Assert.DoesNotContain(usuario.Email, detalhe.RootElement.GetRawText());
            Assert.False(detalhe.RootElement.TryGetProperty("corpoCifrado", out _));
            Assert.Equal("SUCESSO", Assert.Single((await equipe.GetFromJsonAsync<TentativaEmail[]>($"{fila}/{primeira}/tentativas"))!).Resultado);
            Assert.Contains((await equipe.GetFromJsonAsync<TotalEntregaEmail[]>($"{fila}/resumo?horas=1"))!,
                e => e.Status == "ENVIADO" && e.Total >= 1);

            await InserirAlertaAsync(db, segunda, titular, null);
            Assert.Equal(1, await alertas.EnfileirarAsync(default));
            Assert.All(await Salvar<PreferenciaAlertaCotaEmail[]>(cliente.DeleteAsync(preferencias), HttpStatusCode.OK),
                e => Assert.False(e.Inscrito));
            Assert.True(await entrega.ProcessarAsync(default));
            Assert.Single(transporte.Destinos);
            Assert.Equal("CANCELADO", (await equipe.GetFromJsonAsync<EntregaEmail>($"{fila}/{segunda}"))!.Status);
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE t FROM notificacoes.EmailOutboxTentativas t JOIN notificacoes.EmailOutbox e
                    ON e.EmailOutboxId = t.EmailOutboxId WHERE e.UsuarioId = {titular};
                DELETE notificacoes.EmailOutbox WHERE UsuarioId = {titular};
                DELETE notificacoes.Notificacoes WHERE UsuarioId = {titular};
                DELETE notificacoes.PreferenciasUsuario WHERE UsuarioId = {titular};
                DELETE admin.AdministradorPerfis WHERE AdministradorId = {admin};
                DELETE admin.PerfilPermissoes WHERE PerfilAcessoId = {perfil};
                DELETE admin.PerfisAcesso WHERE PerfilAcessoId = {perfil};
                DELETE admin.Administradores WHERE AdministradorId = {admin};
                DELETE seguranca.Sessoes WHERE UsuarioId IN ({uid}, {titular});
                DELETE usuarios.Credenciais WHERE UsuarioId IN ({uid}, {titular});
                DELETE usuarios.Usuarios WHERE UsuarioId IN ({uid}, {titular});
                """);
        }
    }

    [Fact]
    public async Task ManutencaoPublicaUmAvisoERevogaNaCaixaAoCancelar()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        var opcoes = new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(conexao).Options;
        await using var db = new ParallelMeDbContext(opcoes);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());

        var operador = NovoUsuario();
        var uid = operador.UsuarioId;
        var admin = Guid.NewGuid();
        var perfil = Guid.NewGuid();
        var avisoId = Guid.Empty;
        using var fabrica = new FabricaApi(conexao, opcoes);
        using var publico = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var equipe = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        const string rota = "/api/admin/sistema/manutencoes";
        const string status = "/api/status/manutencoes";

        try
        {
            db.Add(operador);
            await db.SaveChangesAsync();
            var sessao = Sessao.Criar(uid, null, null, null, DateTime.UtcNow.AddMinutes(30));
            db.Add(sessao);
            await db.SaveChangesAsync();
            await Conferir(publico.GetAsync(rota), HttpStatusCode.Unauthorized);
            Autenticar(equipe, sessao);
            await Conferir(equipe.GetAsync(rota), HttpStatusCode.Forbidden);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT admin.Administradores (AdministradorId, UsuarioId) VALUES ({admin}, {uid});
                INSERT admin.PerfisAcesso (PerfilAcessoId, Codigo, Nome) VALUES ({perfil}, {perfil.ToString("N")}, N'Manutenção');
                INSERT admin.AdministradorPerfis (AdministradorId, PerfilAcessoId) VALUES ({admin}, {perfil});
                INSERT admin.PerfilPermissoes (PerfilAcessoId, PermissaoId)
                SELECT {perfil}, PermissaoId FROM admin.Permissoes
                WHERE Codigo IN ('SISTEMA.CONSULTAR_MANUTENCOES','SISTEMA.GERIR_MANUTENCOES');
                """);

            var conteudo = new ConteudoAviso("Manutenção de teste", "Aviso de manutenção planejada",
                DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1));
            const string motivo = "Validação do aviso de manutenção";
            var criado = await Salvar<AvisoManutencao>(equipe.PostAsJsonAsync(rota, new { conteudo, motivo }), HttpStatusCode.Created);
            avisoId = criado.AvisoId;
            var detalhe = $"{rota}/{avisoId}";
            Assert.Contains((await equipe.GetFromJsonAsync<AvisoManutencao[]>(rota + "?estado=RASCUNHO"))!, a => a.AvisoId == avisoId);
            Assert.Equal("RASCUNHO", (await equipe.GetFromJsonAsync<AvisoManutencao>(detalhe))!.Estado);
            Assert.DoesNotContain((await publico.GetFromJsonAsync<AvisoManutencaoPublico[]>(status))!, a => a.AvisoId == avisoId);
            var editar = new { conteudo = conteudo with { Titulo = "Manutenção revisada" }, criado.VersaoRegistro, motivo };
            var editado = await Salvar<AvisoManutencao>(equipe.PutAsJsonAsync(detalhe, editar), HttpStatusCode.OK);
            await Conferir(equipe.PutAsJsonAsync(detalhe, editar), HttpStatusCode.Conflict);
            var publicar = new { estado = "PUBLICADO", editado.VersaoRegistro, motivo };
            var publicado = await Salvar<AvisoManutencao>(equipe.PatchAsJsonAsync(detalhe + "/estado", publicar), HttpStatusCode.OK);
            await Conferir(equipe.PatchAsJsonAsync(detalhe + "/estado", publicar), HttpStatusCode.Conflict);
            Assert.Contains((await publico.GetFromJsonAsync<AvisoManutencaoPublico[]>(status))!,
                a => a.AvisoId == avisoId && a.Titulo == "Manutenção revisada");

            var notificacao = await db.Database.SqlQuery<Guid>($"""
                SELECT NotificacaoId AS [Value] FROM notificacoes.Notificacoes
                WHERE UsuarioId = {uid} AND EntidadeId = {avisoId}
                """).SingleAsync();
            await Conferir(equipe.GetAsync($"/api/notificacoes/{notificacao}"), HttpStatusCode.OK);
            var cancelar = new { estado = "CANCELADO", publicado.VersaoRegistro, motivo };
            await Conferir(equipe.PatchAsJsonAsync(detalhe + "/estado", cancelar), HttpStatusCode.OK);
            await Conferir(equipe.GetAsync($"/api/notificacoes/{notificacao}"), HttpStatusCode.NotFound);
            Assert.DoesNotContain((await publico.GetFromJsonAsync<AvisoManutencaoPublico[]>(status))!, a => a.AvisoId == avisoId);
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE notificacoes.Notificacoes WHERE EntidadeTipo = 'AVISO_MANUTENCAO' AND EntidadeId = {avisoId};
                DELETE admin.AvisosManutencao WHERE AvisoId = {avisoId};
                DELETE admin.AuditoriaAdministrativa WHERE AdministradorUsuarioId = {uid};
                DELETE admin.AdministradorPerfis WHERE AdministradorId = {admin};
                DELETE admin.PerfilPermissoes WHERE PerfilAcessoId = {perfil};
                DELETE admin.PerfisAcesso WHERE PerfilAcessoId = {perfil};
                DELETE admin.Administradores WHERE AdministradorId = {admin};
                DELETE seguranca.Sessoes WHERE UsuarioId = {uid};
                DELETE usuarios.Credenciais WHERE UsuarioId = {uid};
                DELETE usuarios.Usuarios WHERE UsuarioId = {uid};
                """);
        }
    }

    [Fact]
    public async Task PushEntregaUmaVezEExcluiTokenAoEncerrarSessao()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        var opcoes = new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(conexao).Options;
        await using var db = new ParallelMeDbContext(opcoes);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());
        var usuario = NovoUsuario();
        var uid = usuario.UsuarioId;
        var sessao = Sessao.Criar(uid, null, null, null, DateTime.UtcNow.AddMinutes(30));
        var alerta = Guid.NewGuid();
        var anterior = Guid.NewGuid();
        var configuracao = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Push:Habilitado"] = "true",
            ["Push:ChaveCifragem"] = Convert.ToBase64String(Chave[..32])
        }).Build();
        var transporte = new PushTeste();
        var push = new DispositivosPush(db, transporte, configuracao);
        try
        {
            db.Add(usuario);
            await db.SaveChangesAsync();
            db.Add(sessao);
            await db.SaveChangesAsync();
            await InserirAlertaAsync(db, anterior, uid, DateTime.UtcNow.AddMinutes(-1));
            var token = Guid.NewGuid().ToString("N");
            var dispositivo = await push.RegistrarAsync(uid, sessao.SessaoId, token, default);
            Assert.NotNull(dispositivo);
            Assert.Equal(dispositivo, await push.RegistrarAsync(uid, sessao.SessaoId, token, default));
            Assert.Equal(dispositivo, Assert.Single(await push.ListarAsync(uid, sessao.SessaoId, default)));
            await InserirAlertaAsync(db, alerta, uid, DateTime.UtcNow.AddMilliseconds(100));
            await push.ProcessarAsync(default);
            await push.ProcessarAsync(default);
            Assert.Equal((token, alerta), Assert.Single(transporte.Entregas));
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE seguranca.Sessoes SET StatusSessao = 'ENCERRADA', DataEncerramento = SYSUTCDATETIME(), MotivoEncerramento = 'TESTE' WHERE SessaoId = {sessao.SessaoId}
                """);
            Assert.Empty(await push.ListarAsync(uid, sessao.SessaoId, default));
            Assert.Empty(await db.Database.SqlQuery<int>($"""
                SELECT 1 AS [Value] FROM notificacoes.FilaPush WHERE NotificacaoId = {alerta}
                """).ToListAsync());
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE notificacoes.DispositivosPush WHERE UsuarioId = {uid};
                DELETE notificacoes.Notificacoes WHERE UsuarioId = {uid};
                DELETE seguranca.Sessoes WHERE UsuarioId = {uid};
                DELETE usuarios.Credenciais WHERE UsuarioId = {uid};
                DELETE usuarios.Usuarios WHERE UsuarioId = {uid};
                """);
        }
    }

    private sealed class PushTeste : ITransportePush
    {
        public List<(string Token, Guid Notificacao)> Entregas { get; } = [];
        public Task<ResultadoPush> EnviarAsync(string token, Guid notificacao, CancellationToken ct)
        {
            Entregas.Add((token, notificacao));
            return Task.FromResult(ResultadoPush.Enviado);
        }
    }

    private static Task InserirAlertaAsync(ParallelMeDbContext db, Guid id, Guid usuario, DateTime? criacao, bool arquivada = false)
        => db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT notificacoes.Notificacoes (NotificacaoId, UsuarioId, TipoNotificacaoId, Titulo, Mensagem,
                Prioridade, EntidadeTipo, DataCriacao, Arquivada)
            SELECT {id}, {usuario}, TipoNotificacaoId, N'Cota de teste', N'Teste de notificação',
                'NORMAL', 'ARMAZENAMENTO', COALESCE({criacao}, SYSUTCDATETIME()), {arquivada}
            FROM notificacoes.Tipos WHERE Codigo = 'ARMAZENAMENTO_70';
            """);

    private sealed class TransporteTeste : ITransporteEmailTransacional
    {
        public List<string> Destinos { get; } = [];
        public Task EnviarAsync(string destino, string assunto, string corpo, CancellationToken ct)
        {
            Destinos.Add(destino);
            return Task.CompletedTask;
        }
    }

    private static async Task Conferir(Task<HttpResponseMessage> chamada, HttpStatusCode esperado)
    {
        using var resposta = await chamada;
        Assert.Equal(esperado, resposta.StatusCode);
    }

    private static async Task<T> Salvar<T>(Task<HttpResponseMessage> chamada, HttpStatusCode esperado) where T : class
    {
        using var resposta = await chamada;
        Assert.Equal(esperado, resposta.StatusCode);
        return Assert.IsType<T>(await resposta.Content.ReadFromJsonAsync<T>());
    }

    private static Usuario NovoUsuario()
    {
        var email = $"avisos-email-{Guid.NewGuid():N}@parallelme.local";
        var hash = new PasswordHasher().GerarHash("AcessoAdministrativoTeste123!");
        var agora = DateTime.UtcNow;
        var usuario = Usuario.Criar("Administração", "Teste", email, email.ToUpperInvariant(),
            new DateOnly(1990, 1, 1), "1.0", agora, "1.0", agora,
            hash.PasswordHash, hash.AlgoritmoHash, hash.ParametrosHash);
        usuario.ConfirmarEmail();
        return usuario;
    }

    private static void Autenticar(HttpClient cliente, Sessao sessao)
    {
        var jwt = new JwtSecurityToken(Issuer, Issuer, [
            new Claim("sub", sessao.UsuarioId.ToString()),
            new Claim("sid", sessao.SessaoId.ToString()),
            new Claim("pwd_change_only", "false")
        ],
            expires: DateTime.UtcNow.AddMinutes(10),
            signingCredentials: new SigningCredentials(new SymmetricSecurityKey(Chave), SecurityAlgorithms.HmacSha256));
        cliente.DefaultRequestHeaders.Authorization = new("Bearer", new JwtSecurityTokenHandler().WriteToken(jwt));
    }

    private sealed class FabricaApi(string conexao, DbContextOptions<ParallelMeDbContext> opcoes) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:ParallelMe"] = conexao,
                ["OpenAI:ApiKey"] = "",
                ["ConfirmacaoEmail:Smtp:Host"] = "",
                ["ConfirmacaoEmail:ChaveOutbox"] = Convert.ToBase64String(Chave[..32]),
                ["Jwt:Issuer"] = Issuer,
                ["Jwt:Audience"] = Issuer,
                ["Jwt:SecretKey"] = Convert.ToBase64String(Chave)
            }));
            builder.ConfigureTestServices(services =>
            {
                services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, jwt =>
                {
                    jwt.TokenValidationParameters.ValidIssuer = Issuer;
                    jwt.TokenValidationParameters.ValidAudience = Issuer;
                    jwt.TokenValidationParameters.IssuerSigningKey = new SymmetricSecurityKey(Chave);
                });
                services.RemoveAll<ParallelMeDbContext>();
                services.AddScoped(_ => new ParallelMeDbContext(opcoes));
            });
        }
    }
}
