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
using ParallelMe.Application.DTOs.Vidas;
using System.Text.Json;

using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Security;

namespace ParallelMe.Tests.Integration.Privacidade;

public sealed class ExportacoesDadosPessoaisSqlIntegrationTests
{
    private const string Issuer = "ParallelMe.Tests";
    private static readonly byte[] Chave = Enumerable.Range(0, 64).Select(i => (byte)i).ToArray();

    [Fact]
    public async Task ExportacaoExigeSenhaESessaoDeOrigemEEntregaSomenteDadosDoTitular()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        var opcoes = new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(conexao).Options;
        await using var db = new ParallelMeDbContext(opcoes);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());

        var titular = NovoUsuario();
        var convidado = NovoUsuario();
        var dono = titular.UsuarioId;
        var outro = convidado.UsuarioId;
        var vida = Guid.NewGuid();
        var pagamento = Guid.NewGuid();
        var conversa = Guid.NewGuid();
        var chamado = Guid.NewGuid();
        var arquivo = Guid.NewGuid();
        var avatar = Guid.NewGuid();
        var avatarAlheio = Guid.NewGuid();
        const string exportacoes = "/api/privacidade/exportacoes";
        const string senha = "AcessoAdministrativoTeste123!";

        using var fabrica = new FabricaApi(conexao, opcoes);
        using var cliente = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var outroDispositivo = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var terceiro = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        try
        {
            db.AddRange(titular, convidado);
            await db.SaveChangesAsync();
            var sessao = Sessao.Criar(dono, null, null, null, DateTime.UtcNow.AddMinutes(30));
            var outraSessao = Sessao.Criar(dono, null, null, null, DateTime.UtcNow.AddMinutes(30));
            var sessaoTerceiro = Sessao.Criar(outro, null, null, null, DateTime.UtcNow.AddMinutes(30));
            db.AddRange(sessao, outraSessao, sessaoTerceiro);
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT vidas.Vidas (VidaId, Nome) VALUES ({vida}, N'Vida de teste');
                INSERT vidas.Participantes (VidaId, UsuarioId, Papel) VALUES ({vida}, {dono}, 1), ({vida}, {outro}, 2);
                INSERT ia.AvataresPrivados (OperacaoId, UsuarioId, VidaId, Estilo, Estado, ExpiraEm)
                VALUES ({avatar}, {dono}, {vida}, 'AQUARELA', 'DESCARTADO', DATEADD(day, 1, SYSUTCDATETIME())),
                    ({avatarAlheio}, {outro}, {vida}, 'AQUARELA', 'DESCARTADO', DATEADD(day, 1, SYSUTCDATETIME()));
                INSERT ia.Conversas (ConversaId, VidaId, IniciadaPorUsuarioId)
                VALUES ({conversa}, {vida}, {dono});
                INSERT ia.Mensagens (ConversaId, UsuarioAutorId, NumeroSequencial, Papel, Conteudo)
                VALUES ({conversa}, {dono}, 1, 2, N'Pergunta própria'), ({conversa}, NULL, 2, 1, N'Prompt interno');

                INSERT suporte.Chamados (ChamadoId, UsuarioSolicitanteId, CategoriaSuporteId, StatusChamadoId, Assunto, DescricaoInicial)
                SELECT {chamado}, {dono}, (SELECT MIN(CategoriaSuporteId) FROM suporte.Categorias),
                    StatusChamadoId, N'Atendimento', N'Meu chamado'
                FROM suporte.StatusChamado WHERE Codigo = 'ABERTO';
                INSERT suporte.MensagensChamado (ChamadoId, AutorUsuarioId, TipoAutor, Mensagem, NotaInterna)
                VALUES ({chamado}, {outro}, 'SUPORTE', N'Nota reservada', 1),
                    ({chamado}, {outro}, 'SUPORTE', N'Resposta ao titular', 0);

                INSERT armazenamento.Arquivos (ArquivoId, UsuarioProprietarioId, NomeOriginal, NomeArmazenado,
                    ContentType, TamanhoBytes, ProvedorArmazenamento, ChaveObjeto, StatusArquivo, CriadoPorUsuarioId)
                VALUES ({arquivo}, {dono}, N'documento.txt', N'objeto-interno', 'text/plain', 9, 'SQL_SERVER',
                    N'chave-interna', 'ATIVO', {dono});
                INSERT pagamentos.Transacoes (TransacaoId, UsuarioId, TipoOrigem, ChaveIdempotencia, Valor, ReferenciaClienteExterna)
                VALUES ({pagamento}, {dono}, 'CREDITOS', {pagamento.ToString("D")}, 1.50, 'referencia-privada-provedor');
                """);

            await Conferir(cliente.GetAsync(exportacoes), HttpStatusCode.Unauthorized);
            Autenticar(cliente, sessao);
            Autenticar(outroDispositivo, outraSessao);
            Autenticar(terceiro, sessaoTerceiro);
            var historias = $"/api/vidas/{vida}/historias";
            var memorias = $"/api/vidas/{vida}/memorias";
            await Conferir(cliente.PostAsJsonAsync(historias, new HistoriaRequest
            {
                Titulo = "História própria", Conteudo = "Sou o autor", Classificacao = 1, Privada = true
            }), HttpStatusCode.Created);
            await Conferir(terceiro.PostAsJsonAsync(historias, new HistoriaRequest
            {
                Titulo = "História de outra pessoa", Conteudo = "Compartilhada na vida", Classificacao = 1
            }), HttpStatusCode.Created);
            await Conferir(cliente.PostAsJsonAsync(memorias, new MemoriaRequest
            {
                Titulo = "Memória própria", Conteudo = "Memória que escrevi", Classificacao = 1
            }), HttpStatusCode.Created);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT usuarios.ProgressoOnboarding (UsuarioId, EtapaOnboardingId, Status, DataInicio)
                SELECT TOP (1) {dono}, EtapaOnboardingId, 'EM_ANDAMENTO', SYSUTCDATETIME()
                FROM usuarios.EtapasOnboarding WHERE Ativa = 1 ORDER BY EtapaOnboardingId;
                INSERT usuarios.IdentidadesExternas (UsuarioId, Provedor, IdentificadorExterno)
                VALUES ({dono}, 1, {dono.ToString("D")});
                """);
            var colecao = Guid.NewGuid();
            var bifurcacao = Guid.NewGuid();
            var alternativa = Guid.NewGuid();
            var missao = Guid.NewGuid();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT vidas.ColecoesPrivadas (ColecaoId, VidaId, UsuarioId, Nome)
                VALUES ({colecao}, {vida}, {dono}, N'Coleção do titular'), (NEWID(), {vida}, {outro}, N'Coleção alheia');
                INSERT vidas.ItensColecaoPrivada (ColecaoId, Tipo, ConteudoId, Ordem)
                SELECT {colecao}, 'memoria', MemoriaId, 0 FROM memorias.Memorias
                WHERE VidaId = {vida} AND CriadoPorUsuarioId = {dono};
                INSERT vidas.Bifurcacoes (BifurcacaoId, VidaId, UsuarioId, Titulo, Decisao)
                VALUES ({bifurcacao}, {vida}, {dono}, N'Simulação', N'Explorar outra ideia');
                INSERT vidas.AlternativasBifurcacao (AlternativaId, BifurcacaoId, UsuarioId, Titulo, Consequencia, Classificacao)
                VALUES ({alternativa}, {bifurcacao}, {dono}, N'Alternativa própria', N'Testar', 3);
                INSERT vidas.MarcosPessoais (MarcoId, VidaId, UsuarioId, Titulo, DataMarco)
                VALUES (NEWID(), {vida}, {dono}, N'Marco próprio', CONVERT(date, SYSUTCDATETIME())),
                    (NEWID(), {vida}, {outro}, N'Marco alheio', CONVERT(date, SYSUTCDATETIME()));
                INSERT vidas.HistoriasHistorico (HistoriaId, Versao, Titulo, Conteudo, Visibilidade, Classificacao, AlteradoPorUsuarioId)
                SELECT HistoriaId, 1, N'História anterior', N'Conteúdo', 2, 1, CriadoPorUsuarioId FROM vidas.Historias WHERE VidaId = {vida};
                INSERT memorias.MemoriaHistorico (MemoriaId, Versao, Titulo, Conteudo, Visibilidade, Importancia, Origem,
                    Classificacao, AlteradoPorUsuarioId)
                SELECT MemoriaId, 1, N'Memória anterior', N'Conteúdo', 2, 2, 1, 1, CriadoPorUsuarioId
                FROM memorias.Memorias WHERE VidaId = {vida};
                INSERT vidas.RevisoesBifurcacao (BifurcacaoId, Titulo, Decisao)
                VALUES ({bifurcacao}, N'Bifurcação anterior', N'Experiência');
                INSERT vidas.RevisoesAlternativa (AlternativaId, Titulo, Consequencia, Classificacao)
                VALUES ({alternativa}, N'Alternativa anterior', N'Possibilidade', 3);
                INSERT usuarios.MissoesReais (MissaoId, UsuarioId, AlternativaOrigemId, Titulo, AcaoPlanejada)
                VALUES ({missao}, {dono}, {alternativa}, N'Missão própria', N'Executar');
                INSERT usuarios.EtapasMissao (EtapaId, MissaoId, Titulo, Ordem)
                VALUES (NEWID(), {missao}, N'Primeira etapa', 0);
                """);
            var chat = Guid.NewGuid();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT vidas.ChatsVida (ChatId, VidaId, CriadoPor, Chave, HashPedido, Tipo)
                VALUES ({chat}, {vida}, {dono}, {chat}, HASHBYTES('SHA2_256', 'teste'), 'DIRETO');
                INSERT vidas.MensagensChatVida (ChatId, AutorId, Chave, Texto)
                VALUES ({chat}, {dono}, NEWID(), N'Meu texto no chat'),
                    ({chat}, {outro}, NEWID(), N'Texto do outro participante');

                INSERT vidas.ComentariosConteudo (ComentarioId, HistoriaId, AutorId, Chave, Texto)
                SELECT NEWID(), HistoriaId, {dono}, NEWID(), N'Meu comentário'
                FROM vidas.Historias WHERE VidaId = {vida} AND CriadoPorUsuarioId = {dono};
                INSERT vidas.ComentariosConteudo (ComentarioId, HistoriaId, AutorId, Chave, Texto)
                SELECT NEWID(), HistoriaId, {outro}, NEWID(), N'Comentário do outro'
                FROM vidas.Historias WHERE VidaId = {vida} AND CriadoPorUsuarioId = {dono};

                INSERT notificacoes.Notificacoes (UsuarioId, TipoNotificacaoId, Titulo, Mensagem, Prioridade)
                SELECT {dono}, TipoNotificacaoId, N'Meu alerta', N'Aviso da conta', 'NORMAL'
                FROM notificacoes.Tipos WHERE Codigo = 'ARMAZENAMENTO_70';
                INSERT notificacoes.PreferenciasUsuario (UsuarioId, TipoNotificacaoId, CanalNotificacaoId, Habilitada)
                SELECT {dono}, t.TipoNotificacaoId, c.CanalNotificacaoId, 0
                FROM notificacoes.Tipos t CROSS JOIN notificacoes.Canais c WHERE t.Codigo = 'ARMAZENAMENTO_70' AND c.Codigo = 'APP';
                """);
            await Conferir(cliente.PostAsJsonAsync("/api/privacidade/solicitacoes",
                new SolicitarDireitoRequest { Tipo = "PORTABILIDADE", Descricao = "Meu pedido" }), HttpStatusCode.Created);

            await Conferir(cliente.PostAsJsonAsync(exportacoes, new CriarExportacaoDados("SenhaIncorreta123!")), HttpStatusCode.Forbidden);
            var janela = new CriarExportacaoDados(senha);
            var criada = await Salvar<ExportacaoDadosPessoais>(cliente.PostAsJsonAsync(exportacoes, janela), HttpStatusCode.Created);
            var rota = $"{exportacoes}/{criada.ExportacaoId}";
            Assert.True(criada.NestaSessao);
            Assert.Equal(criada.ExportacaoId,
                Assert.Single((await cliente.GetFromJsonAsync<ExportacaoDadosPessoais[]>(exportacoes))!).ExportacaoId);
            Assert.False((await outroDispositivo.GetFromJsonAsync<ExportacaoDadosPessoais>(rota))!.NestaSessao);
            await Conferir(outroDispositivo.GetAsync($"{rota}/perfil"), HttpStatusCode.NotFound);
            await Conferir(terceiro.GetAsync(rota), HttpStatusCode.NotFound);
            await Conferir(terceiro.DeleteAsync(rota), HttpStatusCode.NotFound);

            var perfil = await BaixarAsync(cliente, $"{rota}/perfil");
            Assert.Equal(titular.Email, perfil.GetProperty("email").GetString());
            Assert.False(perfil.TryGetProperty("passwordHash", out _));
            var legais = await BaixarAsync(cliente, $"{rota}/aceites-e-consentimentos");
            Assert.Equal(JsonValueKind.Array, legais.GetProperty("aceites").ValueKind);
            Assert.Equal(JsonValueKind.Array, legais.GetProperty("consentimentos").ValueKind);
            Assert.Equal("História própria", Assert.Single((await BaixarAsync(cliente, $"{rota}/historias")).EnumerateArray())
                .GetProperty("titulo").GetString());
            Assert.Empty((await BaixarAsync(cliente, $"{rota}/historias?pagina=2")).EnumerateArray());
            Assert.Equal("Memória própria", Assert.Single((await BaixarAsync(cliente, $"{rota}/memorias")).EnumerateArray())
                .GetProperty("titulo").GetString());
            var itemPagamento = Assert.Single((await BaixarAsync(cliente, $"{rota}/pagamentos")).EnumerateArray());
            Assert.Equal(pagamento, itemPagamento.GetProperty("transacaoId").GetGuid());
            Assert.False(itemPagamento.TryGetProperty("referenciaClienteExterna", out _));
            Assert.Equal("PORTABILIDADE", Assert.Single((await BaixarAsync(cliente, $"{rota}/solicitacoes")).EnumerateArray())
                .GetProperty("tipoSolicitacao").GetString());

            var mensagens = (await BaixarAsync(cliente, $"{rota}/conversas")).EnumerateArray();
            Assert.Equal("Pergunta própria", Assert.Single(mensagens).GetProperty("conteudo").GetString());
            var suporte = (await BaixarAsync(cliente, $"{rota}/suporte")).EnumerateArray().ToArray();
            Assert.Equal(2, suporte.Length);
            Assert.Contains(suporte, e => e.GetProperty("conteudo").GetString() == "Resposta ao titular");
            Assert.DoesNotContain(suporte, e => e.GetProperty("conteudo").GetString() == "Nota reservada");
            var exportado = Assert.Single((await BaixarAsync(cliente, $"{rota}/arquivos")).EnumerateArray());
            Assert.Equal(arquivo, exportado.GetProperty("arquivoId").GetGuid());
            Assert.False(exportado.TryGetProperty("chaveObjeto", out _));
            await Conferir(outroDispositivo.GetAsync($"{rota}/conversas"), HttpStatusCode.NotFound);

            Assert.Equal("Meu texto no chat", Assert.Single((await BaixarAsync(cliente, $"{rota}/chats")).EnumerateArray())
                .GetProperty("texto").GetString());
            Assert.Equal("Meu comentário", Assert.Single((await BaixarAsync(cliente, $"{rota}/comentarios")).EnumerateArray())
                .GetProperty("texto").GetString());
            Assert.Equal("Meu alerta", Assert.Single((await BaixarAsync(cliente, $"{rota}/notificacoes")).EnumerateArray())
                .GetProperty("titulo").GetString());
            var preferencia = Assert.Single((await BaixarAsync(cliente, $"{rota}/preferencias-notificacoes")).EnumerateArray());
            Assert.Equal("APP", preferencia.GetProperty("canal").GetString());
            Assert.False(preferencia.GetProperty("habilitada").GetBoolean());
            Assert.Equal("pt-BR", (await BaixarAsync(cliente, $"{rota}/preferencias-conta")).GetProperty("idioma").GetString());
            var progresso = Assert.Single((await BaixarAsync(cliente, $"{rota}/onboarding")).EnumerateArray());
            Assert.Equal("EM_ANDAMENTO", progresso.GetProperty("status").GetString());
            var minhasSessoes = (await BaixarAsync(cliente, $"{rota}/sessoes")).EnumerateArray().ToArray();
            Assert.Equal(2, minhasSessoes.Length);
            Assert.DoesNotContain(minhasSessoes, item => item.GetProperty("sessaoId").GetGuid() == sessaoTerceiro.SessaoId);
            var vinculo = Assert.Single((await BaixarAsync(cliente, $"{rota}/identidades-externas")).EnumerateArray());
            Assert.Equal("google", vinculo.GetProperty("provedor").GetString());
            Assert.False(vinculo.TryGetProperty("identificadorExterno", out _));
            Assert.Equal(JsonValueKind.Null, (await BaixarAsync(cliente, $"{rota}/assinatura")).GetProperty("assinatura").ValueKind);
            Assert.Equal(JsonValueKind.Array, (await BaixarAsync(cliente, $"{rota}/creditos")).GetProperty("consumo").ValueKind);
            Assert.Equal(JsonValueKind.Null, (await BaixarAsync(cliente, $"{rota}/armazenamento")).GetProperty("cota").ValueKind);
            var consentimentoAvatar = Assert.Single((await BaixarAsync(cliente, $"{rota}/avatares")).EnumerateArray());
            Assert.Equal(avatar, consentimentoAvatar.GetProperty("operacaoId").GetGuid());
            Assert.Equal("DESCARTADO", consentimentoAvatar.GetProperty("estado").GetString());
            Assert.True(consentimentoAvatar.TryGetProperty("consentidoEm", out _));
            await Conferir(terceiro.GetAsync($"{rota}/avatares"), HttpStatusCode.NotFound);
            foreach (var (secao, campo, esperado) in new[]
            {
                ("missoes", "titulo", "Missão própria"),
                ("etapas-missoes", "titulo", "Primeira etapa"),
                ("bifurcacoes", "titulo", "Simulação"),
                ("alternativas", "titulo", "Alternativa própria"),
                ("colecoes", "nome", "Coleção do titular"),
                ("marcos", "titulo", "Marco próprio"),
                ("historico-historias", "titulo", "História anterior"),
                ("historico-memorias", "titulo", "Memória anterior"),
                ("historico-bifurcacoes", "titulo", "Bifurcação anterior"),
                ("historico-alternativas", "titulo", "Alternativa anterior"),
                ("itens-colecoes", "tipo", "memoria")
            })
            {
                var item = Assert.Single((await BaixarAsync(cliente, $"{rota}/{secao}")).EnumerateArray());
                Assert.Equal(esperado, item.GetProperty(campo).GetString());
                await Conferir(outroDispositivo.GetAsync($"{rota}/{secao}"), HttpStatusCode.NotFound);
            }
            await Conferir(outroDispositivo.GetAsync($"{rota}/chats"), HttpStatusCode.NotFound);
            await Conferir(terceiro.GetAsync($"{rota}/comentarios"), HttpStatusCode.NotFound);

            await Conferir(outroDispositivo.DeleteAsync(rota), HttpStatusCode.NoContent);
            await Conferir(cliente.GetAsync($"{rota}/historias"), HttpStatusCode.NotFound);
            Assert.Equal("REVOGADA", (await cliente.GetFromJsonAsync<ExportacaoDadosPessoais>(rota))!.Status);

            var expirada = await Salvar<ExportacaoDadosPessoais>(cliente.PostAsJsonAsync(exportacoes, janela), HttpStatusCode.Created);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE privacidade.ExportacoesDadosPessoais SET CriadaEm = DATEADD(minute, -16, SYSUTCDATETIME()),
                    ExpiraEm = DATEADD(minute, -1, SYSUTCDATETIME())
                WHERE ExportacaoId = {expirada.ExportacaoId}
                """);
            await Conferir(cliente.GetAsync($"{exportacoes}/{expirada.ExportacaoId}/perfil"), HttpStatusCode.NotFound);
            await Conferir(cliente.PostAsJsonAsync(exportacoes, janela), HttpStatusCode.Created);
            await Conferir(cliente.PostAsJsonAsync(exportacoes, janela), HttpStatusCode.Created);
            await Conferir(outroDispositivo.PostAsJsonAsync(exportacoes, janela), HttpStatusCode.TooManyRequests);
            await Conferir(terceiro.PostAsJsonAsync(exportacoes, janela), HttpStatusCode.Created);
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE privacidade.ExportacoesDadosPessoais WHERE UsuarioId IN ({dono}, {outro});
                DELETE ia.AvataresPrivados WHERE UsuarioId IN ({dono}, {outro});
                DELETE h FROM privacidade.HistoricoSolicitacoesPrivacidade h
                    JOIN privacidade.SolicitacoesPrivacidade s ON h.SolicitacaoPrivacidadeId = s.SolicitacaoPrivacidadeId
                    WHERE s.UsuarioId = {dono};
                DELETE privacidade.SolicitacoesPrivacidade WHERE UsuarioId = {dono};
                DELETE usuarios.ProgressoOnboarding WHERE UsuarioId = {dono};
                DELETE usuarios.IdentidadesExternas WHERE UsuarioId = {dono};
                DELETE notificacoes.PreferenciasUsuario WHERE UsuarioId = {dono};
                DELETE notificacoes.Notificacoes WHERE UsuarioId = {dono};
                DELETE vidas.ChatsVida WHERE VidaId = {vida};
                DELETE armazenamento.Arquivos WHERE ArquivoId = {arquivo};
                DELETE suporte.MensagensChamado WHERE ChamadoId = {chamado};
                DELETE suporte.Chamados WHERE ChamadoId = {chamado};
                DELETE ia.Mensagens WHERE ConversaId = {conversa};
                DELETE ia.Conversas WHERE ConversaId = {conversa};
                DELETE pagamentos.Transacoes WHERE TransacaoId = {pagamento};
                DELETE memorias.MemoriaHistorico WHERE MemoriaId IN (SELECT MemoriaId FROM memorias.Memorias WHERE VidaId = {vida});
                DELETE memorias.Memorias WHERE VidaId = {vida};
                DELETE vidas.ColecoesPrivadas WHERE VidaId = {vida};
                DELETE vidas.MarcosPessoais WHERE VidaId = {vida};
                DELETE usuarios.MissoesReais WHERE UsuarioId IN ({dono}, {outro});
                DELETE a FROM vidas.AlternativasBifurcacao a JOIN vidas.Bifurcacoes b ON b.BifurcacaoId = a.BifurcacaoId
                WHERE b.VidaId = {vida};
                DELETE vidas.Bifurcacoes WHERE VidaId = {vida};
                DELETE vidas.HistoriasHistorico WHERE HistoriaId IN (SELECT HistoriaId FROM vidas.Historias WHERE VidaId = {vida});
                DELETE vidas.Historias WHERE VidaId = {vida};
                DELETE vidas.Participantes WHERE VidaId = {vida};
                DELETE vidas.Vidas WHERE VidaId = {vida};
                DELETE seguranca.Sessoes WHERE UsuarioId IN ({dono}, {outro});
                DELETE usuarios.Credenciais WHERE UsuarioId IN ({dono}, {outro});
                DELETE usuarios.Usuarios WHERE UsuarioId IN ({dono}, {outro});
                """);
        }
    }

    private static async Task<JsonElement> BaixarAsync(HttpClient cliente, string rota)
    {
        using var resposta = await cliente.GetAsync(rota);
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        Assert.Equal("attachment", resposta.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Contains("no-store", resposta.Headers.CacheControl?.ToString());
        using var json = JsonDocument.Parse(await resposta.Content.ReadAsByteArrayAsync());
        return json.RootElement.GetProperty("dados").Clone();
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
        var email = $"exportacao-pessoal-{Guid.NewGuid():N}@parallelme.local";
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
