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
using ParallelMe.Application.Abstractions.Privacidade;
using System.Security.Cryptography;

using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Security;

namespace ParallelMe.Tests.Integration.Privacidade;

public sealed class EncerramentoContaSqlIntegrationTests
{
    private const string Issuer = "ParallelMe.Tests";
    private static readonly byte[] Chave = Enumerable.Range(0, 64).Select(i => (byte)i).ToArray();

    [Fact]
    public async Task ContaSoEncerraDepoisDeResolverPendenciasERevogaSessoes()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        var opcoes = new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(conexao).Options;
        await using var db = new ParallelMeDbContext(opcoes);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());

        var titular = NovoUsuario();
        var operador = NovoUsuario();
        var uid = titular.UsuarioId;
        var outro = operador.UsuarioId;
        var vida = Guid.NewGuid();
        var pagamento = Guid.NewGuid();
        var admin = Guid.NewGuid();
        var perfil = Guid.NewGuid();
        const string rota = "/api/privacidade/encerramentos";
        const string painel = "/api/admin/privacidade/encerramentos";
        const string senha = "AcessoAdministrativoTeste123!";

        using var fabrica = new FabricaApi(conexao, opcoes);
        using var cliente = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var outroDispositivo = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var equipe = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        try
        {
            db.AddRange(titular, operador);
            await db.SaveChangesAsync();
            var sessao = Sessao.Criar(uid, null, null, null, DateTime.UtcNow.AddMinutes(30));
            var sessaoOutro = Sessao.Criar(uid, null, null, null, DateTime.UtcNow.AddMinutes(30));
            var sessaoOperador = Sessao.Criar(outro, null, null, null, DateTime.UtcNow.AddMinutes(30));
            db.AddRange(sessao, sessaoOutro, sessaoOperador);
            await db.SaveChangesAsync();
            db.Add(TokenAtualizacao.Criar(sessaoOutro.SessaoId, RandomNumberGenerator.GetBytes(32), sessaoOutro.DataExpiracao));
            await db.SaveChangesAsync();

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT admin.Administradores (AdministradorId, UsuarioId) VALUES ({admin}, {outro});
                INSERT admin.PerfisAcesso (PerfilAcessoId, Codigo, Nome) VALUES ({perfil}, {perfil.ToString("N")}, N'Privacidade de teste');
                INSERT admin.AdministradorPerfis (AdministradorId, PerfilAcessoId) VALUES ({admin}, {perfil});
                INSERT admin.PerfilPermissoes (PerfilAcessoId, PermissaoId)
                SELECT {perfil}, PermissaoId FROM admin.Permissoes WHERE Codigo = 'PRIVACIDADE.ATENDER_SOLICITACOES';
                INSERT vidas.Vidas (VidaId, Nome) VALUES ({vida}, N'Vida de teste');
                INSERT vidas.Participantes (VidaId, UsuarioId, Papel) VALUES ({vida}, {uid}, 1), ({vida}, {outro}, 2);
                INSERT pagamentos.Transacoes (TransacaoId, UsuarioId, TipoOrigem, ChaveIdempotencia, Valor)
                VALUES ({pagamento}, {uid}, 'CREDITOS', {pagamento.ToString("D")}, 5);
                """);

            await Conferir(cliente.GetAsync($"{rota}/prontidao"), HttpStatusCode.Unauthorized);
            Autenticar(cliente, sessao);
            Autenticar(outroDispositivo, sessaoOutro);
            Autenticar(equipe, sessaoOperador);
            await Conferir(cliente.GetAsync(painel), HttpStatusCode.Forbidden);
            var previsao = (await cliente.GetFromJsonAsync<ResumoEncerramentoConta>($"{rota}/prontidao"))!;
            Assert.False(previsao.PodeEncerrar);
            Assert.Equal(1, previsao.VidasPendentes);
            Assert.Equal(vida, Assert.Single((await cliente.GetFromJsonAsync<VidaDoTitular[]>($"{rota}/vidas-pendentes"))!).VidaId);
            Assert.Equal(1, (await cliente.GetFromJsonAsync<PendenciasFinanceirasConta>($"{rota}/pendencias-financeiras"))!.Pagamentos);

            var inicial = await Salvar<PedidoEncerramentoConta>(cliente.PostAsync(rota, null), HttpStatusCode.Created);
            var inicialRota = $"{rota}/{inicial.EncerramentoId}";
            Assert.Equal(inicial, await Salvar<PedidoEncerramentoConta>(cliente.PostAsync(rota, null), HttpStatusCode.Created));
            Assert.Equal(inicial, await cliente.GetFromJsonAsync<PedidoEncerramentoConta>(inicialRota));
            await Conferir(equipe.GetAsync(inicialRota), HttpStatusCode.NotFound);
            await Conferir(equipe.DeleteAsync(inicialRota), HttpStatusCode.NotFound);
            await Conferir(cliente.DeleteAsync(inicialRota), HttpStatusCode.NoContent);
            await Conferir(cliente.DeleteAsync(inicialRota), HttpStatusCode.NoContent);
            Assert.Equal(new[] { "SOLICITADO", "CANCELADO" },
                (await cliente.GetFromJsonAsync<EventoEncerramentoConta[]>($"{inicialRota}/historico"))!.Select(e => e.Acao));

            var pendente = await Salvar<PedidoEncerramentoConta>(cliente.PostAsync(rota, null), HttpStatusCode.Created);
            Assert.Equal(2, (await cliente.GetFromJsonAsync<PedidoEncerramentoConta[]>(rota))!.Length);
            var confirmar = $"{rota}/{pendente.EncerramentoId}/confirmacao";
            await Conferir(cliente.PostAsJsonAsync(confirmar, new ConfirmarEncerramentoConta("SenhaIncorreta123!", true)),
                HttpStatusCode.Forbidden);
            await Conferir(cliente.PostAsJsonAsync(confirmar, new ConfirmarEncerramentoConta(senha, false)),
                HttpStatusCode.BadRequest);
            await Conferir(cliente.PostAsJsonAsync(confirmar, new ConfirmarEncerramentoConta(senha, true)),
                HttpStatusCode.Conflict);

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE vidas.Participantes SET Papel = 2 WHERE VidaId = {vida} AND UsuarioId = {uid};
                UPDATE vidas.Participantes SET Papel = 1 WHERE VidaId = {vida} AND UsuarioId = {outro};
                UPDATE pagamentos.Transacoes SET StatusTransacao = 'CANCELADA' WHERE TransacaoId = {pagamento};
                """);
            Assert.True((await cliente.GetFromJsonAsync<ResumoEncerramentoConta>($"{rota}/prontidao"))!.PodeEncerrar);
            var exportacao = await Salvar<ExportacaoDadosPessoais>(cliente.PostAsJsonAsync("/api/privacidade/exportacoes",
                new CriarExportacaoDados(senha)), HttpStatusCode.Created);
            await Conferir(cliente.PostAsJsonAsync(confirmar, new ConfirmarEncerramentoConta(senha, true)),
                HttpStatusCode.NoContent);
            await Conferir(cliente.GetAsync(rota), HttpStatusCode.Unauthorized);
            await Conferir(outroDispositivo.GetAsync(rota), HttpStatusCode.Unauthorized);

            var pedidos = (await equipe.GetFromJsonAsync<PedidoEncerramentoAdministrativo[]>($"{painel}?status=CONCLUIDO"))!;
            Assert.Contains(pedidos, p => p.EncerramentoId == pendente.EncerramentoId && p.UsuarioId == uid);
            Assert.Equal(StatusContaEnum.Encerrada, await db.Usuarios.Where(u => u.UsuarioId == uid)
                .Select(u => u.StatusConta).SingleAsync());
            Assert.NotNull(await db.TokensAtualizacao.Where(t => t.SessaoId == sessaoOutro.SessaoId)
                .Select(t => t.DataRevogacao).SingleAsync());
            Assert.NotNull(await db.Database.SqlQuery<DateTime?>($"""
                SELECT RevogadaEm AS [Value] FROM privacidade.ExportacoesDadosPessoais
                WHERE ExportacaoId = {exportacao.ExportacaoId}
                """).SingleAsync());
            Assert.True(await db.Vidas.AnyAsync(v => v.VidaId == vida));
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE e FROM privacidade.EventosEncerramentoConta e JOIN privacidade.EncerramentosConta p
                    ON p.EncerramentoId = e.EncerramentoId WHERE p.UsuarioId = {uid};
                DELETE privacidade.EncerramentosConta WHERE UsuarioId = {uid};
                DELETE privacidade.ExportacoesDadosPessoais WHERE UsuarioId = {uid};
                DELETE pagamentos.Transacoes WHERE TransacaoId = {pagamento};
                DELETE vidas.Participantes WHERE VidaId = {vida};
                DELETE vidas.Vidas WHERE VidaId = {vida};
                DELETE admin.AdministradorPerfis WHERE AdministradorId = {admin};
                DELETE admin.PerfilPermissoes WHERE PerfilAcessoId = {perfil};
                DELETE admin.PerfisAcesso WHERE PerfilAcessoId = {perfil};
                DELETE admin.Administradores WHERE AdministradorId = {admin};
                DELETE t FROM seguranca.TokensAtualizacao t JOIN seguranca.Sessoes s ON t.SessaoId = s.SessaoId
                    WHERE s.UsuarioId = {uid};
                DELETE seguranca.Sessoes WHERE UsuarioId IN ({uid}, {outro});
                DELETE usuarios.Credenciais WHERE UsuarioId IN ({uid}, {outro});
                DELETE usuarios.Usuarios WHERE UsuarioId IN ({uid}, {outro});
                """);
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
        var email = $"encerramento-conta-{Guid.NewGuid():N}@parallelme.local";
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
