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
using ParallelMe.Application.DTOs.Privacidade;
using ParallelMe.Application.DTOs.Usuarios;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Security;

namespace ParallelMe.Tests.Integration.Privacidade;

public sealed class AtendimentoPrivacidadeFotoSqlIntegrationTests
{
    private const string Issuer = "ParallelMe.Tests";
    private static readonly byte[] Chave = Enumerable.Range(0, 64).Select(i => (byte)i).ToArray();

    [Fact]
    public async Task AtendimentoRestringeDecisoesEPerfilProtegeFotoPeloVinculoDaVida()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        var opcoes = new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(conexao).Options;
        await using var db = new ParallelMeDbContext(opcoes);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());

        var operador = NovoUsuario();
        var titular = NovoUsuario();
        var uid = operador.UsuarioId;
        var dono = titular.UsuarioId;
        var perfil = Guid.NewGuid();
        var admin = Guid.NewGuid();
        var vida = Guid.NewGuid();
        const string pedidos = "/api/privacidade/solicitacoes";
        const string fila = "/api/admin/privacidade/solicitacoes";
        const string minhaFoto = "/api/usuarios/me/foto";
        var urlFoto = $"/api/usuarios/{dono:D}/foto";
        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+a9ioAAAAASUVORK5CYII=");

        using var fabrica = new FabricaApi(conexao, opcoes);
        using var cliente = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var equipe = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        try
        {
            db.AddRange(operador, titular);
            await db.SaveChangesAsync();
            var sessaoEquipe = Sessao.Criar(uid, null, null, null, DateTime.UtcNow.AddMinutes(30));
            var sessaoTitular = Sessao.Criar(dono, null, null, null, DateTime.UtcNow.AddMinutes(30));
            db.AddRange(sessaoEquipe, sessaoTitular);
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT admin.Administradores (AdministradorId, UsuarioId) VALUES ({admin}, {uid});
                INSERT admin.PerfisAcesso (PerfilAcessoId, Codigo, Nome) VALUES ({perfil}, {perfil.ToString("N")}, N'Privacidade de teste');
                INSERT admin.AdministradorPerfis (AdministradorId, PerfilAcessoId) VALUES ({admin}, {perfil});
                INSERT admin.PerfilPermissoes (PerfilAcessoId, PermissaoId)
                SELECT {perfil}, PermissaoId FROM admin.Permissoes WHERE Codigo = 'PRIVACIDADE.ATENDER_SOLICITACOES';
                """);

            await Conferir(cliente.GetAsync(fila), HttpStatusCode.Unauthorized);
            Autenticar(cliente, sessaoTitular);
            Autenticar(equipe, sessaoEquipe);
            await Conferir(cliente.GetAsync(fila), HttpStatusCode.Forbidden);
            var abertura = await Salvar<PedidoAberto>(cliente.PostAsJsonAsync(pedidos,
                new SolicitarDireitoRequest { Tipo = "CORRECAO", Descricao = "Pedido de teste" }), HttpStatusCode.Created);
            var id = abertura.SolicitacaoPrivacidadeId;
            var rota = $"{fila}/{id}";
            var rotaTitular = $"{pedidos}/{id}";
            Assert.Contains((await equipe.GetFromJsonAsync<SolicitacaoEmAtendimento[]>($"{fila}?status=RECEBIDA"))!,
                s => s.SolicitacaoPrivacidadeId == id);
            var inicial = (await equipe.GetFromJsonAsync<SolicitacaoEmAtendimento>(rota))!;
            await Conferir(equipe.PutAsJsonAsync($"{rota}/responsavel", new AssumirSolicitacao(inicial.VersaoAtendimento)),
                HttpStatusCode.NoContent);
            var assumido = (await equipe.GetFromJsonAsync<SolicitacaoEmAtendimento>(rota))!;
            Assert.Equal(uid, assumido.ResponsavelUsuarioId);
            await Conferir(equipe.PostAsJsonAsync($"{rota}/complemento", new PedirComplemento("Qual campo?", inicial.VersaoAtendimento)),
                HttpStatusCode.Conflict);
            await Conferir(equipe.PostAsJsonAsync($"{rota}/complemento", new PedirComplemento("Qual campo?", assumido.VersaoAtendimento)),
                HttpStatusCode.NoContent);

            var pendente = (await cliente.GetFromJsonAsync<SolicitacaoTitular>(rotaTitular))!;
            Assert.Equal("Qual campo?", pendente.PerguntaComplemento);
            Assert.NotNull(pendente.EventoComplementoId);
            var complemento = new ResponderComplemento(pendente.EventoComplementoId.Value, "Somente o nome.");
            await Conferir(equipe.PostAsJsonAsync($"{rotaTitular}/complemento", complemento), HttpStatusCode.NotFound);
            await Conferir(cliente.PostAsJsonAsync($"{rotaTitular}/complemento", complemento with { EventoId = complemento.EventoId + 1 }),
                HttpStatusCode.Conflict);
            await Conferir(cliente.PostAsJsonAsync($"{rotaTitular}/complemento", complemento), HttpStatusCode.NoContent);
            await Conferir(cliente.PostAsJsonAsync($"{rotaTitular}/complemento", complemento), HttpStatusCode.Conflict);

            var paraDecidir = (await equipe.GetFromJsonAsync<SolicitacaoEmAtendimento>(rota))!;
            var decisao = new DecidirSolicitacao("DEFERIDA", "Correção deferida mediante verificação externa.",
                paraDecidir.VersaoAtendimento);
            await Conferir(equipe.PutAsJsonAsync($"{rota}/decisao", decisao), HttpStatusCode.BadRequest);
            await Conferir(equipe.PutAsJsonAsync($"{rota}/decisao", decisao with { IdentidadeVerificada = true }), HttpStatusCode.NoContent);
            var concluido = (await cliente.GetFromJsonAsync<SolicitacaoTitular>(rotaTitular))!;
            Assert.Equal("DEFERIDA", concluido.StatusSolicitacao);
            Assert.True(concluido.IdentidadeVerificada);
            Assert.Equal(decisao.Fundamentacao, concluido.RespostaTitular);
            Assert.Null(concluido.PerguntaComplemento);
            Assert.Equal(new[] { "ABERTURA_TITULAR", "ASSUMIR_ATENDIMENTO", "SOLICITAR_COMPLEMENTO", "RESPONDER_COMPLEMENTO", "REGISTRAR_DECISAO" },
                (await equipe.GetFromJsonAsync<EventoSolicitacao[]>($"{rota}/historico"))!.Select(e => e.Acao));

            await EnviarFoto(cliente, minhaFoto, [1, 2, 3], HttpStatusCode.BadRequest);
            await EnviarFoto(cliente, minhaFoto, png, HttpStatusCode.NoContent);
            Assert.Equal(urlFoto, (await cliente.GetFromJsonAsync<PerfilUsuarioResponse>("/api/usuarios/me"))!.FotoPerfilUrl);
            Assert.Equal(png, await cliente.GetByteArrayAsync(urlFoto));
            await Conferir(equipe.GetAsync(urlFoto), HttpStatusCode.NotFound);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT vidas.Vidas (VidaId, Nome) VALUES ({vida}, N'Vida de teste');
                INSERT vidas.Participantes (VidaId, UsuarioId, Papel) VALUES ({vida}, {dono}, 1), ({vida}, {uid}, 3);
                """);
            using var imagem = await equipe.GetAsync(urlFoto);
            imagem.EnsureSuccessStatusCode();
            Assert.Equal("image/png", imagem.Content.Headers.ContentType?.MediaType);
            Assert.Equal(png, await imagem.Content.ReadAsByteArrayAsync());
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE vidas.Participantes SET StatusParticipacao = 2, DataSaida = SYSUTCDATETIME()
                WHERE VidaId = {vida} AND UsuarioId = {uid};
                """);
            await Conferir(equipe.GetAsync(urlFoto), HttpStatusCode.NotFound);
            await Conferir(cliente.DeleteAsync(minhaFoto), HttpStatusCode.NoContent);
            await Conferir(cliente.GetAsync(urlFoto), HttpStatusCode.NotFound);
            Assert.Null((await cliente.GetFromJsonAsync<PerfilUsuarioResponse>("/api/usuarios/me"))!.FotoPerfilUrl);
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE h FROM privacidade.HistoricoSolicitacoesPrivacidade h
                JOIN privacidade.SolicitacoesPrivacidade s ON s.SolicitacaoPrivacidadeId = h.SolicitacaoPrivacidadeId
                WHERE s.UsuarioId = {dono};
                DELETE privacidade.SolicitacoesPrivacidade WHERE UsuarioId = {dono};
                DELETE vidas.Participantes WHERE VidaId = {vida};
                DELETE vidas.Vidas WHERE VidaId = {vida};
                DELETE usuarios.FotosPerfil WHERE UsuarioId = {dono};
                DELETE admin.AdministradorPerfis WHERE AdministradorId = {admin};
                DELETE admin.PerfilPermissoes WHERE PerfilAcessoId = {perfil};
                DELETE admin.PerfisAcesso WHERE PerfilAcessoId = {perfil};
                DELETE admin.Administradores WHERE AdministradorId = {admin};
                DELETE seguranca.Sessoes WHERE UsuarioId IN ({uid}, {dono});
                DELETE usuarios.Credenciais WHERE UsuarioId IN ({uid}, {dono});
                DELETE usuarios.Usuarios WHERE UsuarioId IN ({uid}, {dono});
                """);
        }
    }

    private sealed record PedidoAberto(Guid SolicitacaoPrivacidadeId);

    private static async Task EnviarFoto(HttpClient cliente, string rota, byte[] dados, HttpStatusCode esperado)
    {
        using var formulario = new MultipartFormDataContent();
        formulario.Add(new ByteArrayContent(dados), "arquivo", "perfil.png");
        await Conferir(cliente.PutAsync(rota, formulario), esperado);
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
        var email = $"privacidade-foto-{Guid.NewGuid():N}@parallelme.local";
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
