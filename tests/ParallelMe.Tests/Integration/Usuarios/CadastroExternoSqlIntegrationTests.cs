using System.Net;
using System.Net.Http.Json;
using apiParallelMe.Controllers;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ParallelMe.Application.DTOs.Usuarios;
using ParallelMe.Domain.Entities.Privacidade;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Seguranca;
using static ParallelMe.Tests.Integration.Vidas.MidiaExtratoArmazenamentoSqlIntegrationTests;

namespace ParallelMe.Tests.Integration.Usuarios;

[Collection("Políticas vigentes SQL exclusivo")]
public sealed class CadastroExternoSqlIntegrationTests
{
    [Fact]
    public async Task CriaContaPendenteComVinculoERejeitaReusoSemVincularEmailExistente()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        var opcoes = new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(conexao).Options;
        await using var db = new ParallelMeDbContext(opcoes);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());

        using var fabricaBase = new FabricaApi(conexao, opcoes);
        using var fabrica = fabricaBase.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Replace(ServiceDescriptor.Singleton<IValidadorIdentidadeExterna, ProvaDeTeste>())));
        using var cliente = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        const string raiz = "/api/autenticacao/identidades";
        var termos = Guid.NewGuid();
        var privacidade = Guid.NewGuid();
        var chave = Guid.NewGuid().ToString("N");
        var email = $"novo-{chave}@parallelme.local";
        var emailRepetido = $"segundo-{chave}@parallelme.local";
        var desafios = new List<Guid>();
        try
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT privacidade.PoliticasPrivacidade (PoliticaPrivacidadeId, TipoPolitica, Codigo, Versao,
                    Titulo, Conteudo, Obrigatoria, DataPublicacao, Ativa)
                VALUES ({termos}, {TiposPolitica.TermosUso}, {chave}, N'1', N'Termos de teste', N'Termos', 1, SYSUTCDATETIME(), 1),
                    ({privacidade}, {TiposPolitica.PoliticaPrivacidade}, {chave + "_P"}, N'1', N'Privacidade de teste', N'Privacidade', 1, SYSUTCDATETIME(), 1);
                """);
            var dados = new CadastrarUsuarioRequest("Nome", "Teste", email, new DateOnly(1990, 1, 1),
                "ExemploPrivado#38107m", [termos, privacidade], "WEB", null);

            async Task<DesafioExterno> DesafioAsync(string provedor)
            {
                using var resposta = await cliente.PostAsync($"{raiz}/login/{provedor}/desafio", null);
                resposta.EnsureSuccessStatusCode();
                var desafio = (await resposta.Content.ReadFromJsonAsync<DesafioExterno>())!;
                desafios.Add(desafio.Id);
                return desafio;
            }

            var primeiro = await DesafioAsync("google");
            var cadastro = new IdentidadesExternasController.CadastroExterno(primeiro.Id, $"{chave}:{primeiro.Nonce}", dados);
            using var criado = await cliente.PostAsJsonAsync($"{raiz}/cadastro/google", cadastro);
            Assert.Equal(HttpStatusCode.Accepted, criado.StatusCode);

            var usuario = await db.Usuarios.AsNoTracking().SingleAsync(u => u.Email == email);
            Assert.False(usuario.EmailConfirmado);
            Assert.Equal(2, await db.AceitesPoliticas.CountAsync(a => a.UsuarioId == usuario.UsuarioId));

            using var repetido = await cliente.PostAsJsonAsync($"{raiz}/cadastro/google", cadastro with
            {
                Cadastro = dados with { Email = emailRepetido }
            });
            Assert.Equal(HttpStatusCode.Unauthorized, repetido.StatusCode);

            var segundo = await DesafioAsync("apple");
            using var duplicado = await cliente.PostAsJsonAsync($"{raiz}/cadastro/apple",
                new IdentidadesExternasController.CadastroExterno(segundo.Id, $"{chave}-apple:{segundo.Nonce}", dados));
            Assert.Equal(HttpStatusCode.Accepted, duplicado.StatusCode);
            Assert.Equal(await criado.Content.ReadAsStringAsync(), await duplicado.Content.ReadAsStringAsync());
            Assert.Equal(new byte[] { (byte)ProvedorExterno.Google },
                await db.Database.SqlQuery<byte>($"""
                    SELECT Provedor AS [Value] FROM usuarios.IdentidadesExternas WHERE UsuarioId = {usuario.UsuarioId}
                    """).ToArrayAsync());
            Assert.False(await db.Usuarios.AnyAsync(u => u.Email == emailRepetido));
            var login = await DesafioAsync("google");
            using var pendente = await cliente.PostAsJsonAsync($"{raiz}/login/google",
                new IdentidadesExternasController.LoginExterno(login.Id, $"{chave}:{login.Nonce}", null));
            Assert.Equal(HttpStatusCode.Unauthorized, pendente.StatusCode);

            db.Attach(usuario);
            usuario.ConfirmarEmail();
            await db.SaveChangesAsync();
            var loginAtivo = await DesafioAsync("google");
            using var autenticado = await cliente.PostAsJsonAsync($"{raiz}/login/google",
                new IdentidadesExternasController.LoginExterno(loginAtivo.Id, $"{chave}:{loginAtivo.Nonce}", null));
            Assert.Equal(HttpStatusCode.OK, autenticado.StatusCode);

            var apple = await DesafioAsync("apple");
            using var cadastroApple = await cliente.PostAsJsonAsync($"{raiz}/cadastro/apple",
                new IdentidadesExternasController.CadastroExterno(apple.Id, $"{chave}-apple:{apple.Nonce}",
                    dados with { Email = emailRepetido }));
            Assert.Equal(HttpStatusCode.Accepted, cadastroApple.StatusCode);
            var usuarioApple = await db.Usuarios.AsNoTracking().SingleAsync(u => u.Email == emailRepetido);
            Assert.False(usuarioApple.EmailConfirmado);
            Assert.Equal((byte)ProvedorExterno.Apple, await db.Database.SqlQuery<byte>($"""
                SELECT Provedor AS [Value] FROM usuarios.IdentidadesExternas WHERE UsuarioId = {usuarioApple.UsuarioId}
                """).SingleAsync());
        }
        finally
        {
            foreach (var id in desafios)
                await db.Database.ExecuteSqlInterpolatedAsync($"DELETE seguranca.DesafiosIdentidadeExterna WHERE DesafioId = {id}");
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DECLARE @usuarios TABLE (Id uniqueidentifier);
                INSERT @usuarios SELECT UsuarioId FROM usuarios.Usuarios WHERE Email IN ({email}, {emailRepetido});
                DELETE seguranca.EventosSeguranca WHERE UsuarioId IN (SELECT Id FROM @usuarios);
                DELETE t FROM seguranca.TokensAtualizacao t JOIN seguranca.Sessoes s ON t.SessaoId = s.SessaoId
                WHERE s.UsuarioId IN (SELECT Id FROM @usuarios);
                DELETE seguranca.Sessoes WHERE UsuarioId IN (SELECT Id FROM @usuarios);
                DELETE usuarios.IdentidadesExternas WHERE UsuarioId IN (SELECT Id FROM @usuarios);
                DELETE privacidade.AceitesPoliticas WHERE UsuarioId IN (SELECT Id FROM @usuarios);
                DELETE usuarios.Credenciais WHERE UsuarioId IN (SELECT Id FROM @usuarios);
                DELETE usuarios.Usuarios WHERE UsuarioId IN (SELECT Id FROM @usuarios);
                DELETE privacidade.PoliticasPrivacidade WHERE PoliticaPrivacidadeId IN ({termos}, {privacidade});
                """);
        }
    }

    private sealed class ProvaDeTeste : IValidadorIdentidadeExterna
    {
        public bool Disponivel(ProvedorExterno provedor) => true;

        public Task<ProvaExterna?> ValidarAsync(ProvedorExterno provedor, string idToken, CancellationToken ct)
        {
            var partes = idToken.Split(':', 2);
            return Task.FromResult<ProvaExterna?>(partes.Length == 2 ? new(partes[0], partes[1]) : null);
        }
    }
}
