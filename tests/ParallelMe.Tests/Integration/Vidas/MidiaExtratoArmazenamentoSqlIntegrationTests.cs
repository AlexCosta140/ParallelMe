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
using ParallelMe.Application.Abstractions.Vidas;
using ParallelMe.Application.Abstractions.Comercial;
using ParallelMe.Application.DTOs.Vidas;
using ParallelMe.Infrastructure.Repositories.Comercial;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Security;

namespace ParallelMe.Tests.Integration.Vidas;

public sealed class MidiaExtratoArmazenamentoSqlIntegrationTests
{
    private const string Issuer = "ParallelMe.Tests";
    private static readonly byte[] Chave = Enumerable.Range(0, 64).Select(i => (byte)i).ToArray();

    [Fact]
    public async Task MidiasHerdamVisibilidadeEExtratoPreservaIsolamentoDaConta()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        var opcoes = new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(conexao).Options;
        await using var db = new ParallelMeDbContext(opcoes);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());

        var autor = NovoUsuario();
        var leitor = NovoUsuario();
        var dono = autor.UsuarioId;
        var visitante = leitor.UsuarioId;
        var vida = Guid.NewGuid();
        var foto = Guid.NewGuid();
        var documento = Guid.NewGuid();
        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+a9ioAAAAASUVORK5CYII=");
        var pdf = Encoding.ASCII.GetBytes("%PDF-1.4 documento de teste");
        var quota = (png.Length + pdf.Length) * 10 / 8;
        const string extrato = "/api/comercial/armazenamento";

        using var fabrica = new FabricaApi(conexao, opcoes);
        using var cliente = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var outro = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        try
        {
            db.AddRange(autor, leitor);
            await db.SaveChangesAsync();
            var sessaoAutor = Sessao.Criar(dono, null, null, null, DateTime.UtcNow.AddMinutes(30));
            var sessaoLeitor = Sessao.Criar(visitante, null, null, null, DateTime.UtcNow.AddMinutes(30));
            db.AddRange(sessaoAutor, sessaoLeitor);
            await db.SaveChangesAsync();
            var agora = DateTime.UtcNow;
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT vidas.Vidas (VidaId, Nome) VALUES ({vida}, N'Vida para anexos de teste');
                INSERT vidas.Participantes (VidaId, UsuarioId, Papel) VALUES ({vida}, {dono}, 1), ({vida}, {visitante}, 3);
                INSERT armazenamento.CiclosArmazenamento (UsuarioId, IdentificadorCiclo, InicioCiclo, FimCiclo, CotaPlanoBytes)
                VALUES ({dono}, 'midias-teste', {agora.AddDays(-1)}, {agora.AddDays(1)}, {quota});
                """);

            await Conferir(cliente.GetAsync($"{extrato}/ciclos"), HttpStatusCode.Unauthorized);
            Autenticar(cliente, sessaoAutor);
            Autenticar(outro, sessaoLeitor);
            using var formatos = await cliente.GetFromJsonAsync<JsonDocument>($"{extrato}/formatos-anexos");
            Assert.Equal(10 * 1024 * 1024, formatos!.RootElement.GetProperty("limiteBytes").GetInt32());

            var criada = await Salvar<HistoriaCriada>(cliente.PostAsJsonAsync($"/api/vidas/{vida}/historias",
                new HistoriaRequest { Titulo = "Privada", Conteudo = "História de teste", Classificacao = 1, Privada = true }),
                HttpStatusCode.Created);
            var anexos = $"/api/vidas/{vida}/historias/{criada.HistoriaId}/anexos";
            await Enviar(cliente, $"{anexos}/{foto}", png, "imagem.txt");
            await Enviar(cliente, $"{anexos}/{documento}", pdf, "documento.pdf");

            var central = $"/api/vidas/{vida}/arquivos";
            Assert.Equal(2, (await cliente.GetFromJsonAsync<ArquivoVida[]>($"{central}?historiaId={criada.HistoriaId}"))!.Length);
            Assert.Empty((await outro.GetFromJsonAsync<ArquivoVida[]>(central))!);
            await Conferir(outro.GetAsync($"{central}?historiaId={criada.HistoriaId}"), HttpStatusCode.NotFound);
            await Conferir(outro.GetAsync($"{central}/{foto}"), HttpStatusCode.NotFound);
            Assert.Equal(pdf, await cliente.GetByteArrayAsync($"{central}/{documento}"));

            var vidaRota = $"/api/vidas/{vida}";
            var capaRota = $"{vidaRota}/capa";
            var vidaAtual = (await cliente.GetFromJsonAsync<VidaResponse>(vidaRota))!;
            var definir = new { criada.HistoriaId, arquivoId = foto, vidaAtual.VersaoRegistro };
            await Conferir(cliente.PutAsJsonAsync(capaRota, definir), HttpStatusCode.NotFound);
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE vidas.Historias SET Visibilidade = 1 WHERE HistoriaId = {criada.HistoriaId}");
            await Conferir(outro.PutAsJsonAsync(capaRota, definir), HttpStatusCode.Forbidden);
            await Conferir(cliente.PutAsJsonAsync(capaRota, definir), HttpStatusCode.NoContent);
            Assert.Equal(png, await outro.GetByteArrayAsync(capaRota));
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE vidas.Historias SET Visibilidade = 2 WHERE HistoriaId = {criada.HistoriaId}");
            await Conferir(outro.GetAsync(capaRota), HttpStatusCode.NotFound);
            var atualizada = (await cliente.GetFromJsonAsync<VidaResponse>(vidaRota))!;
            Assert.Equal(capaRota, atualizada.ImagemCapaUrl);
            using var removerCapa = new HttpRequestMessage(HttpMethod.Delete, capaRota);
            var etiqueta = string.Concat('"', Convert.ToBase64String(atualizada.VersaoRegistro), '"');
            removerCapa.Headers.IfMatch.Add(new EntityTagHeaderValue(etiqueta));
            await Conferir(cliente.SendAsync(removerCapa), HttpStatusCode.NoContent);
            Assert.Null((await cliente.GetFromJsonAsync<VidaResponse>(vidaRota))!.ImagemCapaUrl);

            Assert.Equal("image/png", await db.Database.SqlQuery<string>($"""
                SELECT ContentType AS [Value] FROM armazenamento.Arquivos WHERE ArquivoId = {foto}
                """).SingleAsync());
            // Anexo legado sem MIME classificado deve produzir os mesmos dados de leitura.
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE armazenamento.Arquivos SET ContentType = 'application/octet-stream' WHERE ArquivoId = {foto}
                """);

            var imagens = (await cliente.GetFromJsonAsync<MidiaHistoria[]>($"{anexos}/midias?categoria=imagem"))!;
            Assert.Equal(foto, Assert.Single(imagens).ArquivoId);
            var meta = (await cliente.GetFromJsonAsync<MidiaHistoria>($"{anexos}/{foto}/metadados"))!;
            Assert.Equal("image/png", meta.TipoMime);
            Assert.True(meta.Visualizavel);
            using var parte = new HttpRequestMessage(HttpMethod.Get, $"{anexos}/{foto}/visualizacao");
            parte.Headers.Range = new RangeHeaderValue(0, 7);
            using var previa = await cliente.SendAsync(parte);
            Assert.Equal(HttpStatusCode.PartialContent, previa.StatusCode);
            Assert.Equal("image/png", previa.Content.Headers.ContentType?.MediaType);
            Assert.Equal(png[..8], await previa.Content.ReadAsByteArrayAsync());
            await Conferir(cliente.GetAsync($"{anexos}/{documento}/visualizacao"), HttpStatusCode.UnsupportedMediaType);
            Assert.Equal(pdf, await cliente.GetByteArrayAsync($"{anexos}/{documento}"));
            await Conferir(outro.GetAsync($"{anexos}/midias"), HttpStatusCode.NotFound);
            await Conferir(outro.GetAsync($"{anexos}/{foto}/metadados"), HttpStatusCode.NotFound);
            await Conferir(outro.GetAsync($"{anexos}/{foto}/visualizacao"), HttpStatusCode.NotFound);

            var ciclo = Assert.Single((await cliente.GetFromJsonAsync<CicloArmazenamento[]>($"{extrato}/ciclos"))!);
            Assert.Equal(png.Length + pdf.Length, ciclo.UtilizadosBytes);
            Assert.Equal(ciclo, await cliente.GetFromJsonAsync<CicloArmazenamento>($"{extrato}/ciclos/{ciclo.CicloId}"));
            await Conferir(outro.GetAsync($"{extrato}/ciclos/{ciclo.CicloId}"), HttpStatusCode.NotFound);

            var movimentos = (await cliente.GetFromJsonAsync<MovimentoArmazenamento[]>($"{extrato}/movimentos"))!;
            Assert.Equal(2, movimentos.Length);
            Assert.Equal(movimentos[0], await cliente.GetFromJsonAsync<MovimentoArmazenamento>($"{extrato}/movimentos/{movimentos[0].MovimentoId}"));
            await Conferir(outro.GetAsync($"{extrato}/movimentos/{movimentos[0].MovimentoId}"), HttpStatusCode.NotFound);
            await Conferir(cliente.GetAsync($"{extrato}/movimentos?de=2024-02-01&ate=2024-01-01"), HttpStatusCode.BadRequest);
            Assert.Empty((await cliente.GetFromJsonAsync<MovimentoArmazenamento[]>($"{extrato}/movimentos?ate=2000-01-01"))!);

            await Conferir(cliente.DeleteAsync($"{anexos}/{documento}"), HttpStatusCode.NoContent);
            var consumo = (await cliente.GetFromJsonAsync<ConsumoPorMidia[]>($"{extrato}/consumo/midias"))!;
            Assert.Equal(png.Length, Assert.Single(consumo, c => c.Categoria == "imagem").BytesAtivos);
            Assert.Equal(pdf.Length, Assert.Single(consumo, c => c.Categoria == "documento").BytesNaLixeira);
            Assert.Empty((await outro.GetFromJsonAsync<ConsumoPorMidia[]>($"{extrato}/consumo/midias"))!);

            await new AlertasArmazenamento(db).ProcessarAsync(default);
            Assert.Equal(70, Assert.Single((await cliente.GetFromJsonAsync<AlertaCotaArmazenamento[]>($"{extrato}/alertas"))!).Percentual);
            Assert.Empty((await outro.GetFromJsonAsync<AlertaCotaArmazenamento[]>($"{extrato}/alertas"))!);
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE notificacoes.Notificacoes WHERE UsuarioId = {dono};
                DELETE armazenamento.MovimentacoesEspaco WHERE UsuarioId = {dono};
                DELETE armazenamento.VinculosArquivos WHERE VidaId = {vida};
                DELETE armazenamento.Lixeira WHERE UsuarioId = {dono};
                DELETE armazenamento.Arquivos WHERE UsuarioProprietarioId = {dono};
                DELETE armazenamento.CiclosArmazenamento WHERE UsuarioId = {dono};
                DELETE vidas.HistoriasHistorico WHERE HistoriaId IN (SELECT HistoriaId FROM vidas.Historias WHERE VidaId = {vida});
                DELETE vidas.Historias WHERE VidaId = {vida};
                DELETE vidas.Participantes WHERE VidaId = {vida};
                DELETE vidas.Vidas WHERE VidaId = {vida};
                DELETE seguranca.Sessoes WHERE UsuarioId IN ({dono}, {visitante});
                DELETE usuarios.Credenciais WHERE UsuarioId IN ({dono}, {visitante});
                DELETE usuarios.Usuarios WHERE UsuarioId IN ({dono}, {visitante});
                """);
        }
    }

    private sealed record HistoriaCriada(Guid HistoriaId);

    private static async Task Enviar(HttpClient cliente, string rota, byte[] dados, string nome)
    {
        using var formulario = new MultipartFormDataContent();
        formulario.Add(new ByteArrayContent(dados), "arquivo", nome);
        await Conferir(cliente.PutAsync(rota, formulario), HttpStatusCode.NoContent);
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

    internal static Usuario NovoUsuario()
    {
        var email = $"midia-armazenamento-{Guid.NewGuid():N}@parallelme.local";
        var hash = new PasswordHasher().GerarHash("AcessoAdministrativoTeste123!");
        var agora = DateTime.UtcNow;
        var usuario = Usuario.Criar("Administração", "Teste", email, email.ToUpperInvariant(),
            new DateOnly(1990, 1, 1), "1.0", agora, "1.0", agora,
            hash.PasswordHash, hash.AlgoritmoHash, hash.ParametrosHash);
        usuario.ConfirmarEmail();
        return usuario;
    }

    internal static void Autenticar(HttpClient cliente, Sessao sessao)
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

    internal sealed class FabricaApi(string conexao, DbContextOptions<ParallelMeDbContext> opcoes) : WebApplicationFactory<Program>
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
