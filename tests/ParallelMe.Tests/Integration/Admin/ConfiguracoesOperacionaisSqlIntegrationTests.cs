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
using ParallelMe.Application.Abstractions.Admin;
using ParallelMe.Application.DTOs.Seguranca;
using ParallelMe.Application.Services.Seguranca;
using System.Text.Json;
using static ParallelMe.Application.Services.Admin.GruposParametrosOperacionais;

using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Security;

namespace ParallelMe.Tests.Integration.Admin;

[Collection("Parametros SQL exclusivos")]
public sealed class ConfiguracoesOperacionaisSqlIntegrationTests
{
    private const string Issuer = "ParallelMe.Tests";
    private static readonly byte[] Chave = Enumerable.Range(0, 64).Select(i => (byte)i).ToArray();

    [Fact]
    public async Task GruposValidamVersoesRestringemSegurancaEPermitemRestauracaoAtomica()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        var opcoes = new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(conexao).Options;
        await using var db = new ParallelMeDbContext(opcoes);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());

        var operador = NovoUsuario();
        var uid = operador.UsuarioId;
        var perfil = Guid.NewGuid();
        var admin = Guid.NewGuid();
        const string api = "/api/admin/sistema/configuracoes-operacionais";
        const string motivo = "Teste de ajustes operacionais";
        string[] grupos = [ConfirmacaoEmail, RecuperacaoSenha, ConvitesVida, RegrasVida];
        var chaves = grupos.SelectMany(Obter).Select(r => r.Chave).ToArray();
        var originais = await db.ParametrosSistema.AsNoTracking().Where(p => chaves.Contains(p.Chave)).ToListAsync();
        Assert.Equal(14, originais.Count);

        using var fabrica = new FabricaApi(conexao, opcoes);
        using var cliente = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        try
        {
            db.Add(operador);
            await db.SaveChangesAsync();
            var sessao = Sessao.Criar(uid, null, null, null, DateTime.UtcNow.AddMinutes(30));
            db.Add(sessao);
            await db.SaveChangesAsync();
            await Conferir(cliente.GetAsync($"{api}/{ConfirmacaoEmail}"), HttpStatusCode.Unauthorized);
            Autenticar(cliente, sessao);
            await Conferir(cliente.GetAsync($"{api}/{ConfirmacaoEmail}"), HttpStatusCode.Forbidden);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT admin.Administradores (AdministradorId, UsuarioId) VALUES ({admin}, {uid});
                INSERT admin.PerfisAcesso (PerfilAcessoId, Codigo, Nome) VALUES ({perfil}, {perfil.ToString("N")}, N'Configurações de teste');
                INSERT admin.AdministradorPerfis (AdministradorId, PerfilAcessoId) VALUES ({admin}, {perfil});
                INSERT admin.PerfilPermissoes (PerfilAcessoId, PermissaoId)
                SELECT {perfil}, PermissaoId FROM admin.Permissoes
                WHERE Codigo IN ('SISTEMA.CONSULTAR_PARAMETROS', 'SISTEMA.GERIR_PARAMETROS');
                """);

            var confirmacao = (await cliente.GetFromJsonAsync<ConfiguracaoOperacional>($"{api}/{ConfirmacaoEmail}"))!;
            await Conferir(cliente.PutAsJsonAsync($"{api}/{ConfirmacaoEmail}", Alterar(confirmacao, motivo)),
                HttpStatusCode.Forbidden);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT admin.PerfilPermissoes (PerfilAcessoId, PermissaoId)
                SELECT {perfil}, PermissaoId FROM admin.Permissoes WHERE Codigo = 'SEGURANCA.GERIR_PARAMETROS_OPERACIONAIS';
                """);

            foreach (var grupo in grupos)
            {
                var rota = $"{api}/{grupo}";
                var atual = (await cliente.GetFromJsonAsync<ConfiguracaoOperacional>(rota))!;
                Assert.Equal(Obter(grupo).Count, atual.Parametros.Count);
                var candidato = Alterar(atual, motivo);
                var invalidos = candidato.Parametros.ToArray();
                invalidos[^1] = invalidos[^1] with { Valor = 0 };
                await Conferir(cliente.PutAsJsonAsync(rota, candidato with { Parametros = invalidos }), HttpStatusCode.BadRequest);
                var segueAtual = (await cliente.GetFromJsonAsync<ConfiguracaoOperacional>(rota))!;
                Assert.Equal(atual.Parametros.Select(p => p.Valor), segueAtual.Parametros.Select(p => p.Valor));
                var novo = await Salvar<ConfiguracaoOperacional>(cliente.PutAsJsonAsync(rota, candidato), HttpStatusCode.OK);
                Assert.Equal(candidato.Parametros.Select(p => p.Valor), novo.Parametros.Select(p => p.Valor));
                await Conferir(cliente.PutAsJsonAsync(rota, candidato), HttpStatusCode.Conflict);

                if (grupo == RecuperacaoSenha)
                {
                    using var scope = fabrica.Services.CreateScope();
                    var efetivo = await scope.ServiceProvider.GetRequiredService<ConfiguracoesSeguranca>().ObterRecuperacaoAsync();
                    Assert.Equal(novo.Parametros.Single(p => p.Chave == RecuperacaoValidade.Chave).Valor, efetivo.ValidadeMinutos);
                }

                var revisao = Assert.Single((await cliente.GetFromJsonAsync<RevisaoConfiguracaoOperacional[]>($"{rota}/historico"))!,
                    r => r.OperadorUsuarioId == uid);
                var versoes = novo.Parametros.Select(p => new VersaoParametroOperacional(p.Chave, p.VersaoRegistro)).ToArray();
                var restauracao = new RestaurarConfiguracaoOperacional(versoes, "Restaurar valores de teste");
                var outroGrupo = grupo == ConvitesVida ? RegrasVida : ConvitesVida;
                var outro = (await cliente.GetFromJsonAsync<ConfiguracaoOperacional>($"{api}/{outroGrupo}"))!;
                var versoesOutro = outro.Parametros.Select(p => new VersaoParametroOperacional(p.Chave, p.VersaoRegistro)).ToArray();
                await Conferir(cliente.PostAsJsonAsync($"{api}/{outroGrupo}/historico/{revisao.AuditoriaId}/restaurar",
                    restauracao with { Parametros = versoesOutro }), HttpStatusCode.NotFound);
                var refeito = await Salvar<ConfiguracaoOperacional>(
                    cliente.PostAsJsonAsync($"{rota}/historico/{revisao.AuditoriaId}/restaurar", restauracao), HttpStatusCode.OK);
                Assert.Equal(atual.Parametros.Select(p => p.Valor), refeito.Parametros.Select(p => p.Valor));
                var historico = (await cliente.GetFromJsonAsync<RevisaoConfiguracaoOperacional[]>($"{rota}/historico"))!;
                var eventoRestauracao = historico.First(h => h.OperadorUsuarioId == uid);
                using var json = JsonDocument.Parse(eventoRestauracao.DadosNovos!);
                Assert.Equal(revisao.AuditoriaId, json.RootElement.GetProperty("auditoriaOrigemId").GetInt64());
            }
        }
        finally
        {
            foreach (var p in originais)
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE admin.ParametrosSistema SET Valor = {p.Valor}, DataAlteracao = {p.DataAlteracao},
                        AlteradoPorUsuarioId = {p.AlteradoPorUsuarioId}
                    WHERE Chave = {p.Chave} AND AlteradoPorUsuarioId = {uid}
                    """);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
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
    public async Task PoliticaDeAutenticacaoAplicaLimitesAoLoginESessoesNovas()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        var opcoes = new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(conexao).Options;
        await using var db = new ParallelMeDbContext(opcoes);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());

        var operador = NovoUsuario();
        var usuario = NovoUsuario();
        var uid = operador.UsuarioId;
        var testado = usuario.UsuarioId;
        var perfil = Guid.NewGuid();
        var admin = Guid.NewGuid();
        string[] grupos = [ComprimentoSenha, ParallelMe.Application.Services.Admin.GruposParametrosOperacionais.HistoricoSenha,
            VerificacaoSenha, BloqueioLogin, DuracaoSessao];
        var chaves = grupos.SelectMany(Obter).Select(r => r.Chave).ToArray();
        var originais = await db.ParametrosSistema.AsNoTracking().Where(p => chaves.Contains(p.Chave) || p.Chave == "SEGURANCA.SENHAS.MODO_VERIFICACAO").ToListAsync();
        Assert.Equal(8, originais.Count);
        const string api = "/api/admin/sistema/configuracoes-operacionais";
        const string motivo = "Validação de política de autenticação";

        using var fabrica = new FabricaApi(conexao, opcoes);
        using var cliente = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var semSessao = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        try
        {
            db.AddRange(operador, usuario);
            await db.SaveChangesAsync();
            var sessao = Sessao.Criar(uid, null, null, null, DateTime.UtcNow.AddMinutes(30));
            db.Add(sessao);
            await db.SaveChangesAsync();
            Autenticar(cliente, sessao);

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT admin.Administradores (AdministradorId, UsuarioId) VALUES ({admin}, {uid});
                INSERT admin.PerfisAcesso (PerfilAcessoId, Codigo, Nome) VALUES ({perfil}, {perfil.ToString("N")}, N'Autenticação de teste');
                INSERT admin.AdministradorPerfis (AdministradorId, PerfilAcessoId) VALUES ({admin}, {perfil});
                INSERT admin.PerfilPermissoes (PerfilAcessoId, PermissaoId)
                SELECT {perfil}, PermissaoId FROM admin.Permissoes WHERE Codigo IN
                    ('SISTEMA.CONSULTAR_PARAMETROS', 'SISTEMA.GERIR_PARAMETROS', 'SEGURANCA.GERIR_PARAMETROS_OPERACIONAIS');
                """);
            var inicial = (await cliente.GetFromJsonAsync<ConfiguracaoOperacional>($"{api}/{BloqueioLogin}"))!;
            await Conferir(cliente.PutAsJsonAsync($"{api}/{BloqueioLogin}", Alterar(inicial, motivo)), HttpStatusCode.Forbidden);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT admin.PerfilPermissoes (PerfilAcessoId, PermissaoId)
                SELECT {perfil}, PermissaoId FROM admin.Permissoes WHERE Codigo = 'SEGURANCA.GERIR_POLITICA_AUTENTICACAO';
                """);

            Dictionary<string, int> definidos = new(StringComparer.Ordinal)
            {
                [SenhaMinimo.Chave] = 12, [SenhaMaximo.Chave] = 100, [SenhaHistorico.Chave] = 8,
                [SenhaTimeout.Chave] = 5, [LoginFalhas.Chave] = 3, [LoginTempoBloqueio.Chave] = 20, [SessaoDias.Chave] = 1
            };
            foreach (var grupo in grupos)
            {
                var rota = $"{api}/{grupo}";
                var atual = (await cliente.GetFromJsonAsync<ConfiguracaoOperacional>(rota))!;
                if (grupo == ComprimentoSenha)
                {
                    var incompativeis = atual.Parametros.Select(p => new ValorOperacional(p.Chave,
                        p.Chave == SenhaMinimo.Chave ? 100 : 20, p.VersaoRegistro)).ToArray();
                    await Conferir(cliente.PutAsJsonAsync(rota, new AtualizarConfiguracaoOperacional(incompativeis, motivo)),
                        HttpStatusCode.BadRequest);
                }
                var valores = atual.Parametros.Select(p => new ValorOperacional(p.Chave, definidos[p.Chave], p.VersaoRegistro)).ToArray();
                var atualizada = await Salvar<ConfiguracaoOperacional>(
                    cliente.PutAsJsonAsync(rota, new AtualizarConfiguracaoOperacional(valores, motivo)), HttpStatusCode.OK);
                Assert.Equal(valores.Select(p => p.Valor), atualizada.Parametros.Select(p => p.Valor));
            }

            using (var escopo = fabrica.Services.CreateScope())
            {
                var configuracoes = escopo.ServiceProvider.GetRequiredService<ConfiguracoesSeguranca>();
                var senha = await configuracoes.ObterSenhaAsync();
                Assert.Equal((12, 100, 5), (senha.Minimo, senha.Maximo, senha.TimeoutSegundos));
                Assert.Equal(8, await configuracoes.ObterHistoricoAsync());
            }

            const string login = "/api/autenticacao/login";
            var agora = DateTime.UtcNow;
            await Conferir(semSessao.PostAsJsonAsync(login, new AutenticarUsuarioRequest(usuario.Email, "AcessoAdministrativoTeste123!")),
                HttpStatusCode.OK);
            var expira = await db.Sessoes.AsNoTracking().Where(s => s.UsuarioId == testado).Select(s => s.DataExpiracao).SingleAsync();
            Assert.InRange(expira, agora.AddDays(1).AddSeconds(-1), DateTime.UtcNow.AddDays(1));
            for (var tentativa = 0; tentativa < 3; tentativa++)
                await Conferir(semSessao.PostAsJsonAsync(login, new AutenticarUsuarioRequest(usuario.Email, "SenhaIncorreta123!")),
                    HttpStatusCode.Unauthorized);

            var bloqueadoAte = await db.Usuarios.AsNoTracking().Where(u => u.UsuarioId == testado)
                .Select(u => u.BloqueadoAte).SingleAsync();
            Assert.NotNull(bloqueadoAte);
            Assert.InRange(bloqueadoAte.Value, agora.AddMinutes(20).AddSeconds(-1), DateTime.UtcNow.AddMinutes(20));
            await Conferir(semSessao.PostAsJsonAsync(login, new AutenticarUsuarioRequest(usuario.Email, "AcessoAdministrativoTeste123!")),
                HttpStatusCode.Unauthorized);
            var complexidade = api + "/complexidade-senha";
            var regrasSenha = (await cliente.GetFromJsonAsync<ComplexidadeSenha.Parametro[]>(complexidade))!;
            Assert.Equal(7, regrasSenha.Length);
            var modoAtual = regrasSenha.Single(p => p.Chave.EndsWith("MODO_VERIFICACAO")).Valor;
            var modoNovo = modoAtual == "RIGOROSO" ? "TOLERANTE" : "RIGOROSO";
            var dadosSenha = new
            {
                modo = modoNovo,
                versoes = regrasSenha.ToDictionary(p => p.Chave, p => p.VersaoRegistro),
                motivo
            };
            await Conferir(cliente.PutAsJsonAsync(complexidade, dadosSenha), HttpStatusCode.OK);
            await Conferir(cliente.PutAsJsonAsync(complexidade, dadosSenha), HttpStatusCode.Conflict);
            Assert.Contains((await cliente.GetFromJsonAsync<ComplexidadeSenha.Revisao[]>(complexidade + "/historico"))!,
                r => r.OperadorId == uid && r.DadosNovos!.Contains(modoNovo));
        }
        finally
        {
            foreach (var p in originais)
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE admin.ParametrosSistema SET Valor = {p.Valor}, DataAlteracao = {p.DataAlteracao},
                        AlteradoPorUsuarioId = {p.AlteradoPorUsuarioId}
                    WHERE Chave = {p.Chave} AND AlteradoPorUsuarioId = {uid}
                    """);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE admin.AuditoriaAdministrativa WHERE AdministradorUsuarioId = {uid};
                DELETE admin.AdministradorPerfis WHERE AdministradorId = {admin};
                DELETE admin.PerfilPermissoes WHERE PerfilAcessoId = {perfil};
                DELETE admin.PerfisAcesso WHERE PerfilAcessoId = {perfil};
                DELETE admin.Administradores WHERE AdministradorId = {admin};
                DELETE t FROM seguranca.TokensAtualizacao t JOIN seguranca.Sessoes s ON s.SessaoId = t.SessaoId
                WHERE s.UsuarioId IN ({uid}, {testado});
                DELETE seguranca.Sessoes WHERE UsuarioId IN ({uid}, {testado});
                DELETE usuarios.Credenciais WHERE UsuarioId IN ({uid}, {testado});
                DELETE usuarios.Usuarios WHERE UsuarioId IN ({uid}, {testado});
                """);
        }
    }

    private static AtualizarConfiguracaoOperacional Alterar(ConfiguracaoOperacional grupo, string motivo)
        => new(grupo.Parametros.Select(p => new ValorOperacional(p.Chave, p.Valor == p.Minimo ? p.Minimo + 1 : p.Minimo,
            p.VersaoRegistro)).ToArray(), motivo);

    [Fact]
    public async Task ContinuidadeRegistraExecucoesECalculaMetasComPermissaoEControleDeVersao()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        var opcoes = new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(conexao).Options;
        await using var db = new ParallelMeDbContext(opcoes);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());

        var operador = NovoUsuario();
        var uid = operador.UsuarioId;
        var perfil = Guid.NewGuid();
        var admin = Guid.NewGuid();
        var evidencia = Guid.NewGuid();
        var ensaioId = Guid.NewGuid();
        var incidente = DateTimeOffset.UtcNow.AddHours(-6);
        const string rota = "/api/admin/sistema/continuidade";
        var dados = new
        {
            escopo = "BANCO",
            resultado = "CONCLUIDO",
            inicioEm = incidente.AddMinutes(-16),
            fimEm = incidente.AddMinutes(-10),
            pontoRecuperacaoEm = incidente.AddMinutes(-15),
            evidenciaId = evidencia
        };

        using var fabrica = new FabricaApi(conexao, opcoes);
        using var cliente = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        try
        {
            db.Add(operador);
            await db.SaveChangesAsync();
            var sessao = Sessao.Criar(uid, null, null, null, DateTime.UtcNow.AddMinutes(30));
            db.Add(sessao);
            await db.SaveChangesAsync();
            await Conferir(cliente.GetAsync(rota + "/resumo"), HttpStatusCode.Unauthorized);
            Autenticar(cliente, sessao);
            await Conferir(cliente.GetAsync(rota + "/resumo"), HttpStatusCode.Forbidden);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT admin.Administradores (AdministradorId, UsuarioId) VALUES ({admin}, {uid});
                INSERT admin.PerfisAcesso (PerfilAcessoId, Codigo, Nome) VALUES ({perfil}, {perfil.ToString("N")}, N'Continuidade');
                INSERT admin.AdministradorPerfis (AdministradorId, PerfilAcessoId) VALUES ({admin}, {perfil});
                INSERT admin.PerfilPermissoes (PerfilAcessoId, PermissaoId)
                SELECT {perfil}, PermissaoId FROM admin.Permissoes WHERE Codigo = 'SISTEMA.CONSULTAR_CONTINUIDADE';
                """);
            await Conferir(cliente.PostAsJsonAsync(rota + "/backups", dados), HttpStatusCode.Forbidden);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT admin.PerfilPermissoes (PerfilAcessoId, PermissaoId)
                SELECT {perfil}, PermissaoId FROM admin.Permissoes WHERE Codigo = 'SISTEMA.REGISTRAR_CONTINUIDADE';
                """);

            var backups = rota + "/backups";
            await Conferir(cliente.PostAsJsonAsync(backups, dados with { resultado = "FALHOU" }), HttpStatusCode.BadRequest);
            var backup = await Salvar<RegistroBackup>(cliente.PostAsJsonAsync(backups, dados), HttpStatusCode.Created);
            var repetido = await Salvar<RegistroBackup>(cliente.PostAsJsonAsync(backups, dados), HttpStatusCode.Created);
            Assert.Equal(backup.BackupId, repetido.BackupId);
            await Conferir(cliente.PostAsJsonAsync(backups, dados with { inicioEm = dados.inicioEm.AddMinutes(-1) }), HttpStatusCode.Conflict);
            var detalhe = $"{backups}/{backup.BackupId}";
            Assert.Equal(backup, await cliente.GetFromJsonAsync<RegistroBackup>(detalhe));
            Assert.Contains((await cliente.GetFromJsonAsync<RegistroBackup[]>(backups + "?escopo=BANCO&resultado=CONCLUIDO"))!,
                b => b.BackupId == backup.BackupId);

            var ensaios = detalhe + "/ensaios";
            var inicio = new { ensaioId, incidenteSimuladoEm = incidente, inicioEm = incidente.AddMinutes(30) };
            var ensaio = await Salvar<RegistroEnsaio>(cliente.PostAsJsonAsync(ensaios, inicio), HttpStatusCode.Created);
            Assert.Null(ensaio.MetasAtendidas);
            Assert.Contains((await cliente.GetFromJsonAsync<RegistroEnsaio[]>(ensaios))!, e => e.EnsaioId == ensaioId);
            Assert.Contains((await cliente.GetFromJsonAsync<RegistroEnsaio[]>(rota + "/ensaios/pendentes?escopo=BANCO"))!,
                e => e.EnsaioId == ensaioId);

            var resultado = new
            {
                resultado = "VERIFICADO",
                fimEm = incidente.AddHours(4),
                evidenciaId = Guid.NewGuid(),
                versaoRegistro = ensaio.VersaoRegistro
            };
            var detalheEnsaio = $"{ensaios}/{ensaioId}";
            await Conferir(cliente.PutAsJsonAsync(detalheEnsaio + "/resultado", resultado with { versaoRegistro = new byte[8] }),
                HttpStatusCode.Conflict);
            await Conferir(cliente.PutAsJsonAsync(detalheEnsaio + "/resultado", resultado), HttpStatusCode.OK);
            await Conferir(cliente.PutAsJsonAsync(detalheEnsaio + "/resultado", resultado), HttpStatusCode.OK);
            await Conferir(cliente.PutAsJsonAsync(detalheEnsaio + "/resultado", resultado with { resultado = "FALHOU" }),
                HttpStatusCode.Conflict);
            var fechado = (await cliente.GetFromJsonAsync<RegistroEnsaio>(detalheEnsaio))!;
            Assert.Equal(900000L, fechado.PerdaSimuladaMs);
            Assert.Equal(14400000L, fechado.TempoRestauracaoMs);
            Assert.True(fechado.MetasAtendidas);
            Assert.Equal(uid, fechado.ConcluidoPor);
            Assert.DoesNotContain((await cliente.GetFromJsonAsync<RegistroEnsaio[]>(rota + "/ensaios/pendentes"))!,
                e => e.EnsaioId == ensaioId);
            var pontos = (await cliente.GetFromJsonAsync<PontoBackup[]>(rota + "/pontos-de-recuperacao"))!;
            Assert.Equal(backup.BackupId, Assert.Single(pontos, p => p.Escopo == "BANCO").BackupId);
            var resumo = (await cliente.GetFromJsonAsync<ResumoContinuidade[]>(rota + "/resumo"))!;
            var banco = Assert.Single(resumo, r => r.Escopo == "BANCO");
            Assert.True(banco.BackupDiarioEmDia);
            Assert.Equal(ensaioId, banco.UltimoEnsaioConcluido!.EnsaioId);
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE admin.EnsaiosRestauracao WHERE IniciadoPor = {uid};
                DELETE admin.ExecucoesBackup WHERE RegistradoPor = {uid};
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
        var email = $"configuracoes-operacionais-{Guid.NewGuid():N}@parallelme.local";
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
