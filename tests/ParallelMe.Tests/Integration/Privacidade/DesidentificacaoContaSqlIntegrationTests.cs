using ParallelMe.Infrastructure.Repositories.Armazenamento;
using ParallelMe.Infrastructure.Repositories.Privacidade;
using ParallelMe.Infrastructure.Repositories.Usuarios;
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


using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Security;

namespace ParallelMe.Tests.Integration.Privacidade;

[Collection("Armazenamento SQL exclusivo")]
public sealed class DesidentificacaoContaSqlIntegrationTests
{
    private const string Issuer = "ParallelMe.Tests";
    private static readonly byte[] Chave = Enumerable.Range(0, 64).Select(i => (byte)i).ToArray();

    [Fact]
    public async Task DesidentificacaoExigeRevisaoIndependenteEPreservaRegistrosFinanceiros()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        var opcoes = new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(conexao).Options;
        await using var db = new ParallelMeDbContext(opcoes);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());

        var titular = NovoUsuario();
        var solicitante = NovoUsuario();
        var revisor = NovoUsuario();
        var semPermissao = NovoUsuario();
        var alvo = titular.UsuarioId;
        var prepara = solicitante.UsuarioId;
        var revisa = revisor.UsuarioId;
        var terceiro = semPermissao.UsuarioId;
        var adminPrepara = Guid.NewGuid();
        var adminRevisa = Guid.NewGuid();
        var perfilPrepara = Guid.NewGuid();
        var perfilRevisa = Guid.NewGuid();
        var pagamento = Guid.NewGuid();
        var emailOutbox = Guid.NewGuid();
        const string senha = "AcessoAdministrativoTeste123!";
        const string rota = "/api/admin/privacidade/desidentificacoes";
        var criar = $"{rota}/contas/{alvo}/pedidos";
        var prontidao = $"{rota}/contas/{alvo}/prontidao";
        var motivo = new MotivoDesidentificacao("Revisão de teste");

        using var fabrica = new FabricaApi(conexao, opcoes);
        using var equipe = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var revisao = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var visitante = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        try
        {
            db.AddRange(titular, solicitante, revisor, semPermissao);
            await db.SaveChangesAsync();
            var sessaoPrepara = Sessao.Criar(prepara, null, null, null, DateTime.UtcNow.AddMinutes(30));
            var sessaoRevisa = Sessao.Criar(revisa, null, null, null, DateTime.UtcNow.AddMinutes(30));
            var sessaoTerceiro = Sessao.Criar(terceiro, null, null, null, DateTime.UtcNow.AddMinutes(30));
            db.AddRange(sessaoPrepara, sessaoRevisa, sessaoTerceiro);
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT admin.Administradores (AdministradorId, UsuarioId) VALUES ({adminPrepara}, {prepara}), ({adminRevisa}, {revisa});
                INSERT admin.PerfisAcesso (PerfilAcessoId, Codigo, Nome) VALUES
                    ({perfilPrepara}, {perfilPrepara.ToString("N")}, N'Preparação de teste'),
                    ({perfilRevisa}, {perfilRevisa.ToString("N")}, N'Revisão de teste');
                INSERT admin.AdministradorPerfis (AdministradorId, PerfilAcessoId) VALUES
                    ({adminPrepara}, {perfilPrepara}), ({adminRevisa}, {perfilRevisa});
                INSERT admin.PerfilPermissoes (PerfilAcessoId, PermissaoId)
                SELECT {perfilPrepara}, PermissaoId FROM admin.Permissoes WHERE Codigo IN
                    ('PRIVACIDADE.PREPARAR_DESIDENTIFICACAO','PRIVACIDADE.REVISAR_DESIDENTIFICACAO');
                INSERT admin.PerfilPermissoes (PerfilAcessoId, PermissaoId)
                SELECT {perfilRevisa}, PermissaoId FROM admin.Permissoes WHERE Codigo = 'PRIVACIDADE.REVISAR_DESIDENTIFICACAO';
                INSERT pagamentos.Transacoes (TransacaoId, UsuarioId, TipoOrigem, ChaveIdempotencia, Valor, StatusTransacao)
                VALUES ({pagamento}, {alvo}, 'CREDITOS', {pagamento.ToString("D")}, 10, 'PAGA');
                INSERT usuarios.FotosPerfil (UsuarioId, TipoMime, Conteudo) VALUES ({alvo}, 'image/png', 0x0A);
                INSERT notificacoes.EmailOutbox (EmailOutboxId, UsuarioId, TipoMensagem, ChaveIdempotencia,
                    DestinoCifrado, AssuntoCifrado, CorpoCifrado, VersaoChaveCifragem, StatusProcessamento)
                VALUES ({emailOutbox}, {alvo}, 'ALERTA_COTA_ARMAZENAMENTO', {emailOutbox.ToString("D")},
                    0x0A, 0x0A, 0x0A, 'teste', 'ENVIADO');
                """);

            var objetos = new ObjetosTeste();
            var migracao = new MigracaoObjetosPrivados(db, objetos);
            await migracao.ProcessarAsync(default);
            var chaveFoto = await db.Database.SqlQuery<Guid>($"""
                SELECT ChaveNuvem AS [Value] FROM usuarios.FotosPerfil WHERE UsuarioId = {alvo} AND Conteudo IS NULL
                """).SingleAsync();
            Assert.Equal(new byte[] { 10 }, objetos.Dados[chaveFoto]);
            var fotos = new FotosPerfil(db, objetos);
            Assert.Equal(new byte[] { 10 }, (await fotos.ObterAsync(alvo, alvo, default))!.Conteudo);
            Assert.Null(await fotos.ObterAsync(terceiro, alvo, default));

            await Conferir(equipe.GetAsync($"{rota}/contas"), HttpStatusCode.Unauthorized);
            Autenticar(equipe, sessaoPrepara);
            Autenticar(revisao, sessaoRevisa);
            Autenticar(visitante, sessaoTerceiro);
            await Conferir(visitante.GetAsync($"{rota}/contas"), HttpStatusCode.Forbidden);
            await Conferir(equipe.PostAsJsonAsync(criar, motivo), HttpStatusCode.NotFound);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE usuarios.Usuarios SET StatusConta = 5, DataAlteracao = SYSUTCDATETIME() WHERE UsuarioId = {alvo};
                """);

            Assert.Contains((await equipe.GetFromJsonAsync<ContaEncerradaParaRevisao[]>($"{rota}/contas"))!, c => c.UsuarioId == alvo);
            Assert.True((await equipe.GetFromJsonAsync<ProntidaoDesidentificacao>(prontidao))!.PodePreparar);
            await Conferir(revisao.PostAsJsonAsync(criar, motivo), HttpStatusCode.Forbidden);
            var cancelado = await Salvar<PedidoDesidentificacao>(equipe.PostAsJsonAsync(criar, motivo), HttpStatusCode.Created);
            await Conferir(equipe.PostAsJsonAsync($"{rota}/{cancelado.PedidoId}/cancelamento", motivo), HttpStatusCode.OK);
            var rejeitado = await Salvar<PedidoDesidentificacao>(equipe.PostAsJsonAsync(criar, motivo), HttpStatusCode.Created);
            await Conferir(revisao.PostAsJsonAsync($"{rota}/{rejeitado.PedidoId}/rejeicao", motivo), HttpStatusCode.OK);
            var pedido = await Salvar<PedidoDesidentificacao>(equipe.PostAsJsonAsync(criar, motivo), HttpStatusCode.Created);
            var detalhe = $"{rota}/{pedido.PedidoId}";
            Assert.Equal(pedido, await equipe.GetFromJsonAsync<PedidoDesidentificacao>(detalhe));
            Assert.Contains((await revisao.GetFromJsonAsync<PedidoDesidentificacao[]>($"{rota}?status=PENDENTE"))!,
                p => p.PedidoId == pedido.PedidoId);
            Assert.False((await equipe.GetFromJsonAsync<ProntidaoDesidentificacao>(prontidao))!.PodePreparar);
            var aprovar = new AprovarDesidentificacao(true, motivo.Motivo);
            await Conferir(equipe.PostAsJsonAsync($"{detalhe}/aprovacao", aprovar), HttpStatusCode.Forbidden);
            await Conferir(revisao.PostAsJsonAsync($"{detalhe}/aprovacao", aprovar with { RetencaoRevisada = false }), HttpStatusCode.BadRequest);
            await Conferir(revisao.PostAsJsonAsync($"{detalhe}/aprovacao", aprovar), HttpStatusCode.OK);
            var aplicar = new AplicarDesidentificacao(senha, true, motivo.Motivo);
            await Conferir(equipe.PostAsJsonAsync($"{detalhe}/aplicacao", aplicar), HttpStatusCode.Forbidden);
            await Conferir(revisao.PostAsJsonAsync($"{detalhe}/aplicacao", aplicar with { SenhaAtual = "SenhaIncorreta123!" }),
                HttpStatusCode.Forbidden);
            var concluido = await Salvar<PedidoDesidentificacao>(revisao.PostAsJsonAsync($"{detalhe}/aplicacao", aplicar),
                HttpStatusCode.OK);
            Assert.Equal("APLICADO", concluido.Status);
            Assert.Equal(revisa, concluido.AprovadoPor);
            await migracao.ProcessarAsync(default);
            Assert.DoesNotContain(chaveFoto, objetos.Dados.Keys);

            var retencao = detalhe + "/retencao";
            var backups = retencao + "/BACKUPS";
            await Conferir(visitante.GetAsync(retencao), HttpStatusCode.Forbidden);
            Assert.All((await equipe.GetFromJsonAsync<RevisoesRetencaoConta.Situacao[]>(retencao))!,
                item => Assert.Equal("PENDENTE", item.Estado));
            var guardar = new RevisoesRetencaoConta.Alteracao(0, "RETIDO", DateOnly.FromDateTime(DateTime.UtcNow.AddDays(7)), "TESTE-123");
            await Conferir(equipe.PutAsJsonAsync(backups, guardar), HttpStatusCode.Forbidden);
            var revisaoBackup = await Salvar<RevisoesRetencaoConta.Revisao>(revisao.PutAsJsonAsync(backups, guardar), HttpStatusCode.OK);
            Assert.Equal(guardar.RevisarEm, revisaoBackup.RevisarEm);
            await Conferir(revisao.PutAsJsonAsync(backups, guardar), HttpStatusCode.Conflict);
            Assert.Single((await equipe.GetFromJsonAsync<RevisoesRetencaoConta.Revisao[]>(retencao + "/historico"))!);

            await Conferir(revisao.PostAsJsonAsync($"{detalhe}/aplicacao", aplicar), HttpStatusCode.Conflict);
            Assert.Equal(new[] { "PENDENTE", "APROVADO", "APLICADO" },
                (await equipe.GetFromJsonAsync<EventoDesidentificacao[]>($"{detalhe}/historico"))!.Select(e => e.Acao));

            var conta = await db.Usuarios.AsNoTracking().SingleAsync(u => u.UsuarioId == alvo);
            Assert.EndsWith("@conta-encerrada.invalid", conta.Email);
            Assert.NotEqual(titular.Email, conta.Email);
            Assert.Equal(StatusContaEnum.Encerrada, conta.StatusConta);
            Assert.False(await db.Credenciais.AnyAsync(c => c.UsuarioId == alvo));
            Assert.False(await db.Database.SqlQuery<int>($"""
                SELECT 1 AS [Value] FROM usuarios.FotosPerfil WHERE UsuarioId = {alvo}
                """).AnyAsync());
            Assert.Equal(0, await db.Database.SqlQuery<int>($"""
                SELECT CONVERT(int, DATALENGTH(CorpoCifrado)) AS [Value]
                FROM notificacoes.EmailOutbox WHERE EmailOutboxId = {emailOutbox}
                """).SingleAsync());
            Assert.Equal(alvo, await db.Database.SqlQuery<Guid>($"""
                SELECT UsuarioId AS [Value] FROM pagamentos.Transacoes WHERE TransacaoId = {pagamento}
                """).SingleAsync());
            await Conferir(equipe.PostAsJsonAsync(criar, motivo), HttpStatusCode.Conflict);
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE r FROM privacidade.RevisoesRetencaoConta r JOIN privacidade.DesidentificacoesConta p
                    ON p.PedidoId = r.PedidoId WHERE p.UsuarioId = {alvo};
                DELETE e FROM privacidade.EventosDesidentificacaoConta e JOIN privacidade.DesidentificacoesConta p
                    ON p.PedidoId = e.PedidoId WHERE p.UsuarioId = {alvo};
                DELETE privacidade.DesidentificacoesConta WHERE UsuarioId = {alvo};
                DELETE pagamentos.Transacoes WHERE TransacaoId = {pagamento};
                DELETE notificacoes.EmailOutbox WHERE EmailOutboxId = {emailOutbox};
                DELETE usuarios.FotosPerfil WHERE UsuarioId = {alvo};
                DELETE admin.AdministradorPerfis WHERE AdministradorId IN ({adminPrepara}, {adminRevisa});
                DELETE admin.PerfilPermissoes WHERE PerfilAcessoId IN ({perfilPrepara}, {perfilRevisa});
                DELETE admin.PerfisAcesso WHERE PerfilAcessoId IN ({perfilPrepara}, {perfilRevisa});
                DELETE admin.Administradores WHERE AdministradorId IN ({adminPrepara}, {adminRevisa});
                DELETE seguranca.Sessoes WHERE UsuarioId IN ({prepara}, {revisa}, {terceiro});
                DELETE usuarios.Credenciais WHERE UsuarioId IN ({alvo}, {prepara}, {revisa}, {terceiro});
                DELETE usuarios.Usuarios WHERE UsuarioId IN ({alvo}, {prepara}, {revisa}, {terceiro});
                """);
        }
    }

    private sealed class ObjetosTeste : IObjetosPrivados
    {
        public Dictionary<Guid, byte[]> Dados { get; } = [];
        public Task GravarAsync(Guid chave, byte[] bytes, CancellationToken ct)
        {
            Dados[chave] = bytes;
            return Task.CompletedTask;
        }
        public Task<byte[]> LerAsync(Guid chave, CancellationToken ct) => Task.FromResult(Dados[chave]);
        public Task ExcluirAsync(Guid chave, CancellationToken ct)
        {
            Dados.Remove(chave);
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
        var email = $"desidentificacao-{Guid.NewGuid():N}@parallelme.local";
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
