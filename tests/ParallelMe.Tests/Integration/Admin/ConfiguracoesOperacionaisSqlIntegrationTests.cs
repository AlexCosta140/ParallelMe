using DesafioExterno = ParallelMe.Infrastructure.Repositories.Seguranca.DesafioExterno;
using IdentidadeExterna = ParallelMe.Infrastructure.Repositories.Seguranca.IdentidadeExterna;
using EventoIdentidadeExterna = ParallelMe.Infrastructure.Repositories.Seguranca.EventoIdentidadeExterna;
using EstadoTotp = ParallelMe.Infrastructure.Repositories.Seguranca.EstadoTotp;
using CadastroTotp = ParallelMe.Infrastructure.Repositories.Seguranca.CadastroTotp;
using ChaveCadastroTotp = ParallelMe.Infrastructure.Repositories.Seguranca.ChaveCadastroTotp;
using CodigosTotp = ParallelMe.Infrastructure.Repositories.Seguranca.CodigosTotp;
using EventoTotp = ParallelMe.Infrastructure.Repositories.Seguranca.EventoTotp;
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
    public async Task SondasDeHomologacaoDistinguemProcessoAtivoDeBancoCompativel()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        using var fabrica = new FabricaApi(conexao, new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(conexao).Options);
        using var cliente = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        await Conferir(cliente.GetAsync("/health/live"), HttpStatusCode.OK);
        await Conferir(cliente.GetAsync("/health/ready"), HttpStatusCode.OK);

        var semEsquema = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(conexao) { InitialCatalog = "tempdb" }.ConnectionString;
        using var fabricaSemEsquema = new FabricaApi(semEsquema,
            new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(semEsquema).Options);
        using var clienteSemEsquema = fabricaSemEsquema.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        await Conferir(clienteSemEsquema.GetAsync("/health/live"), HttpStatusCode.OK);
        using var resposta = await clienteSemEsquema.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, resposta.StatusCode);
        Assert.Equal("Unhealthy", await resposta.Content.ReadAsStringAsync());
    }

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

    [Fact]
    public async Task TotpProtegeLoginRecuperacaoESessoesExistentes()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        var opcoes = new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(conexao).Options;
        await using var db = new ParallelMeDbContext(opcoes);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());

        var operador = NovoUsuario();
        var uid = operador.UsuarioId;
        var relogio = new RelogioTotp();
        const string senha = "AcessoAdministrativoTeste123!";
        const string login = "/api/autenticacao/login";
        const string rota = "/api/autenticacao/dois-fatores";
        using var fabrica = new FabricaApi(conexao, opcoes, relogio);
        using var titular = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var publico = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        try
        {
            db.Add(operador);
            await db.SaveChangesAsync();
            var sessao = Sessao.Criar(uid, null, null, null, DateTime.UtcNow.AddMinutes(30));
            var outraSessao = Sessao.Criar(uid, null, null, null, DateTime.UtcNow.AddMinutes(30));
            db.AddRange(sessao, outraSessao);
            await db.SaveChangesAsync();
            await Conferir(publico.GetAsync(rota), HttpStatusCode.Unauthorized);
            Autenticar(titular, sessao);

            Assert.False((await titular.GetFromJsonAsync<EstadoTotp>(rota))!.Ativo);
            var primeiro = await Salvar<ChaveCadastroTotp>(titular.PostAsJsonAsync(rota + "/cadastro", new { senha }), HttpStatusCode.OK);
            Assert.Equal(primeiro.Id, (await titular.GetFromJsonAsync<CadastroTotp>(rota + "/cadastro"))!.Id);
            await Conferir(titular.PostAsJsonAsync($"{rota}/cadastro/{primeiro.Id}/cancelamento", new { senha }), HttpStatusCode.NoContent);
            await Conferir(titular.GetAsync(rota + "/cadastro"), HttpStatusCode.NotFound);
            var cadastro = await Salvar<ChaveCadastroTotp>(titular.PostAsJsonAsync(rota + "/cadastro", new { senha }), HttpStatusCode.OK);
            var codigo = GerarCodigoTotp(cadastro.Segredo, relogio.GetUtcNow());
            var ativado = await Salvar<CodigosTotp>(titular.PostAsJsonAsync($"{rota}/cadastro/{cadastro.Id}/confirmacao",
                new { senha, codigo }), HttpStatusCode.OK);
            Assert.Equal(10, ativado.Codigos.Distinct().Count());
            Assert.True((await titular.GetFromJsonAsync<EstadoTotp>(rota))!.Ativo);
            Assert.Equal("ENCERRADA", await db.Database.SqlQuery<string>($"""
                SELECT StatusSessao AS [Value] FROM seguranca.Sessoes WHERE SessaoId = {outraSessao.SessaoId}
                """).SingleAsync());

            var email = operador.Email;
            var exigido = await Salvar<AutenticarUsuarioResponse>(publico.PostAsJsonAsync(login, new { email, senha }), HttpStatusCode.Unauthorized);
            Assert.Equal("SEGUNDO_FATOR_OBRIGATORIO", exigido.Codigo);
            Assert.Null(exigido.AccessToken);
            Assert.Null(exigido.RefreshToken);
            await Conferir(publico.PostAsJsonAsync(login + "/segundo-fator", new { email, senha, codigo }), HttpStatusCode.Unauthorized);
            relogio.Avancar();
            codigo = GerarCodigoTotp(cadastro.Segredo, relogio.GetUtcNow());
            var autenticado = await Salvar<AutenticarUsuarioResponse>(publico.PostAsJsonAsync(login + "/segundo-fator",
                new { email, senha, codigo }), HttpStatusCode.OK);
            Assert.NotNull(autenticado.AccessToken);
            await Conferir(publico.PostAsJsonAsync(login + "/segundo-fator", new { email, senha, codigo }), HttpStatusCode.Unauthorized);

            // Exercita a validação de um código de recuperação que começa com seis dígitos.
            const string codigoRecuperacao = "123456ABCDEF123456ABCDEF12345678";
            var hashOriginal = System.Security.Cryptography.SHA256.HashData(Convert.FromHexString(ativado.Codigos[0]));
            var hashComPrefixoNumerico = System.Security.Cryptography.SHA256.HashData(Convert.FromHexString(codigoRecuperacao));
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE seguranca.CodigosRecuperacao SET HashCodigo = {hashComPrefixoNumerico}
                WHERE UsuarioId = {uid} AND HashCodigo = {hashOriginal}
                """);
            using var um = publico.PostAsJsonAsync(login + "/segundo-fator", new { email, senha, codigo = codigoRecuperacao });
            using var dois = publico.PostAsJsonAsync(login + "/segundo-fator", new { email, senha, codigo = codigoRecuperacao });
            var concorrentes = await Task.WhenAll(um, dois);
            Assert.True(concorrentes.Count(r => r.IsSuccessStatusCode) == 1,
                $"Respostas do login concorrente: {string.Join(", ", concorrentes.Select(r => r.StatusCode))}");
            Assert.Equal(1, concorrentes.Count(r => r.StatusCode == HttpStatusCode.Unauthorized));
            foreach (var resposta in concorrentes) resposta.Dispose();
            using var contagem = await titular.GetFromJsonAsync<JsonDocument>(rota + "/codigos-recuperacao");
            Assert.Equal(9, contagem!.RootElement.GetProperty("disponiveis").GetInt32());

            relogio.Avancar();
            codigo = GerarCodigoTotp(cadastro.Segredo, relogio.GetUtcNow());
            var novos = await Salvar<CodigosTotp>(titular.PostAsJsonAsync(rota + "/codigos-recuperacao",
                new { senha, codigo }), HttpStatusCode.OK);
            Assert.Equal(10, novos.Codigos.Distinct().Count());
            await Conferir(publico.PostAsJsonAsync(login + "/segundo-fator",
                new { email, senha, codigo = ativado.Codigos[1] }), HttpStatusCode.Unauthorized);

            using var segundaFabrica = new FabricaApi(conexao, opcoes, relogio);
            using var segundaConexao = segundaFabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
            Autenticar(segundaConexao, sessao);
            await Conferir(segundaConexao.PostAsJsonAsync(rota + "/desativacao",
                new { senha, codigo = novos.Codigos[0] }), HttpStatusCode.NoContent);
            Assert.False((await titular.GetFromJsonAsync<EstadoTotp>(rota))!.Ativo);
            Assert.Equal(3, (await titular.GetFromJsonAsync<EventoTotp[]>(rota + "/historico"))!.Length);
            await Conferir(publico.PostAsJsonAsync(login, new { email, senha }), HttpStatusCode.OK);
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE seguranca.EventosSeguranca WHERE UsuarioId = {uid};
                DELETE seguranca.MetodosAutenticacao WHERE UsuarioId = {uid};
                DELETE seguranca.CodigosRecuperacao WHERE UsuarioId = {uid};
                DELETE notificacoes.Notificacoes WHERE UsuarioId = {uid};
                DELETE t FROM seguranca.TokensAtualizacao t JOIN seguranca.Sessoes s ON s.SessaoId = t.SessaoId WHERE s.UsuarioId = {uid};
                DELETE seguranca.Sessoes WHERE UsuarioId = {uid};
                DELETE usuarios.Credenciais WHERE UsuarioId = {uid};
                DELETE usuarios.Usuarios WHERE UsuarioId = {uid};
                """);
        }
    }

    private static string GerarCodigoTotp(string base32, DateTimeOffset instante)
    {
        const string alfabeto = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var segredo = new byte[20];
        for (var i = 0; i < segredo.Length * 8; i++)
        {
            var valor = alfabeto.IndexOf(base32[i / 5]);
            segredo[i / 8] |= (byte)(((valor >> (4 - i % 5)) & 1) << (7 - i % 8));
        }
        Span<byte> contador = stackalloc byte[8];
        System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(contador, instante.ToUnixTimeSeconds() / 30);
        var hash = System.Security.Cryptography.HMACSHA1.HashData(segredo, contador);
        var valorDinamico = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(hash.AsSpan(hash[^1] % 16)) & 0x7FFFFFFF;
        return (valorDinamico % 1_000_000).ToString("D6");
    }

    private sealed class RelogioTotp : TimeProvider
    {
        private DateTimeOffset agora = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => agora;
        public void Avancar() => agora = agora.AddSeconds(30);
    }

    [Fact]
    public async Task LoginExternoExigeVinculoAssinaturaNonceESegundoFator()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        var opcoes = new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(conexao).Options;
        await using var db = new ParallelMeDbContext(opcoes);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());
        var usuario = NovoUsuario();
        var uid = usuario.UsuarioId;
        using var jwks = new ChavesExternasTeste();
        using var fabrica = new FabricaApi(conexao, opcoes, chavesExternas: jwks);
        using var titular = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var publico = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        const string rota = "/api/autenticacao/identidades";
        const string senha = "AcessoAdministrativoTeste123!";
        const string subject = "conta-de-teste-para-duas-identidades";
        try
        {
            db.Add(usuario);
            await db.SaveChangesAsync();
            var sessao = Sessao.Criar(uid, null, null, null, DateTime.UtcNow.AddMinutes(30));
            db.Add(sessao);
            await db.SaveChangesAsync();
            Autenticar(titular, sessao);

            using var provedores = await publico.GetFromJsonAsync<JsonDocument>(rota + "/provedores");
            Assert.True(provedores!.RootElement.GetProperty("google").GetBoolean());
            Assert.True(provedores.RootElement.GetProperty("apple").GetBoolean());
            await Conferir(publico.GetAsync(rota), HttpStatusCode.Unauthorized);

            var googleLogin = await Salvar<DesafioExterno>(publico.PostAsync(rota + "/login/google/desafio", null), HttpStatusCode.OK);
            var idToken = jwks.Assinar("google", subject, googleLogin.Nonce);
            var validador = fabrica.Services.GetRequiredService<ParallelMe.Infrastructure.Repositories.Seguranca.IValidadorIdentidadeExterna>();
            var provedorGoogle = ParallelMe.Infrastructure.Repositories.Seguranca.ProvedorExterno.Google;
            Assert.Null(await validador.ValidarAsync(provedorGoogle,
                jwks.Assinar("google", subject, googleLogin.Nonce, "audiencia-errada"), default));
            Assert.Null(await validador.ValidarAsync(provedorGoogle,
                jwks.Assinar("google", subject, googleLogin.Nonce, expira: DateTime.UtcNow.AddMinutes(-2)), default));
            Assert.Null(await validador.ValidarAsync(provedorGoogle,
                jwks.Assinar("apple", subject, googleLogin.Nonce), default));
            var googleProva = new { desafioId = googleLogin.Id, idToken };
            await Conferir(publico.PostAsJsonAsync(rota + "/login/google", googleProva), HttpStatusCode.Unauthorized);

            var googleVinculo = await Salvar<DesafioExterno>(titular.PostAsync(rota + "/vinculos/google/desafio", null), HttpStatusCode.OK);
            await Conferir(titular.PostAsJsonAsync(rota + "/vinculos/google",
                new { desafioId = googleVinculo.Id, idToken, senha }), HttpStatusCode.Unauthorized);
            await Conferir(titular.PostAsJsonAsync(rota + "/vinculos/google",
                new { desafioId = googleVinculo.Id, idToken = jwks.Assinar("google", subject, googleVinculo.Nonce), senha }), HttpStatusCode.NoContent);
            var google = Assert.Single((await titular.GetFromJsonAsync<IdentidadeExterna[]>(rota))!);
            Assert.Equal("google", (await titular.GetFromJsonAsync<IdentidadeExterna>($"{rota}/{google.Id}"))!.Provedor);

            var resposta = await Salvar<AutenticarUsuarioResponse>(
                publico.PostAsJsonAsync(rota + "/login/google", googleProva), HttpStatusCode.OK);
            Assert.NotNull(resposta.AccessToken);
            await Conferir(publico.PostAsJsonAsync(rota + "/login/google", googleProva), HttpStatusCode.Unauthorized);
            var expirada = await Salvar<DesafioExterno>(titular.PostAsync(rota + "/vinculos/apple/desafio", null), HttpStatusCode.OK);
            await Conferir(titular.DeleteAsync($"{rota}/desafios/{expirada.Id}"), HttpStatusCode.NoContent);
            await Conferir(titular.PostAsJsonAsync(rota + "/vinculos/apple",
                new { desafioId = expirada.Id, idToken = jwks.Assinar("apple", subject, expirada.Nonce), senha }), HttpStatusCode.Unauthorized);
            var apple = await Salvar<DesafioExterno>(titular.PostAsync(rota + "/vinculos/apple/desafio", null), HttpStatusCode.OK);
            await Conferir(titular.PostAsJsonAsync(rota + "/vinculos/apple",
                new { desafioId = apple.Id, idToken = jwks.Assinar("apple", subject, apple.Nonce), senha }), HttpStatusCode.NoContent);
            await Conferir(titular.PostAsJsonAsync($"{rota}/{google.Id}/desvinculacao", new { senha }), HttpStatusCode.NoContent);
            await Conferir(titular.GetAsync($"{rota}/{google.Id}"), HttpStatusCode.NotFound);

            var recuperacao = System.Security.Cryptography.RandomNumberGenerator.GetBytes(16);
            var hash = System.Security.Cryptography.SHA256.HashData(recuperacao);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT seguranca.MetodosAutenticacao (UsuarioId, TipoMetodo, Ativo, Confirmado, DataConfirmacao)
                VALUES ({uid}, 'TOTP', 1, 1, SYSUTCDATETIME());
                INSERT seguranca.CodigosRecuperacao (UsuarioId, HashCodigo) VALUES ({uid}, {hash});
                """);
            var appleLogin = await Salvar<DesafioExterno>(publico.PostAsync(rota + "/login/apple/desafio", null), HttpStatusCode.OK);
            var semFator = new { desafioId = appleLogin.Id, idToken = jwks.Assinar("apple", subject, appleLogin.Nonce) };
            var exigido = await Salvar<AutenticarUsuarioResponse>(
                publico.PostAsJsonAsync(rota + "/login/apple", semFator), HttpStatusCode.Unauthorized);
            Assert.Equal("SEGUNDO_FATOR_OBRIGATORIO", exigido.Codigo);
            Assert.Null(exigido.RefreshToken);
            await Conferir(publico.PostAsJsonAsync(rota + "/login/apple",
                new { semFator.desafioId, semFator.idToken, segundoFator = Convert.ToHexString(recuperacao) }), HttpStatusCode.OK);

            var historico = (await titular.GetFromJsonAsync<EventoIdentidadeExterna[]>(rota + "/historico"))!;
            Assert.Contains(historico, h => h.Evento == "IDENTIDADE_DESVINCULADA" && h.Provedor == "google");
            Assert.Contains(historico, h => h.Evento == "LOGIN_EXTERNO" && h.Provedor == "apple");
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE seguranca.EventosSeguranca WHERE UsuarioId = {uid};
                DELETE seguranca.DesafiosIdentidadeExterna WHERE UsuarioId = {uid};
                DELETE seguranca.CodigosRecuperacao WHERE UsuarioId = {uid};
                DELETE seguranca.MetodosAutenticacao WHERE UsuarioId = {uid};
                DELETE usuarios.IdentidadesExternas WHERE UsuarioId = {uid};
                DELETE t FROM seguranca.TokensAtualizacao t JOIN seguranca.Sessoes s ON s.SessaoId = t.SessaoId WHERE s.UsuarioId = {uid};
                DELETE seguranca.Sessoes WHERE UsuarioId = {uid};
                DELETE usuarios.Credenciais WHERE UsuarioId = {uid};
                DELETE usuarios.Usuarios WHERE UsuarioId = {uid};
                """);
        }
    }

    private sealed class ChavesExternasTeste : HttpMessageHandler
    {
        private readonly System.Security.Cryptography.RSA google = System.Security.Cryptography.RSA.Create(2048);
        private readonly System.Security.Cryptography.RSA apple = System.Security.Cryptography.RSA.Create(2048);

        public string Assinar(string provedor, string subject, string nonce, string? audiencia = null, DateTime? expira = null)
        {
            var chave = new RsaSecurityKey(provedor == "google" ? google : apple) { KeyId = provedor };
            var issuer = provedor == "google" ? "https://accounts.google.com" : "https://appleid.apple.com";
            var jwt = new JwtSecurityToken(issuer, audiencia ?? $"{provedor}-parallelme-teste",
                [new Claim("sub", subject), new Claim("nonce", nonce)], expires: expira ?? DateTime.UtcNow.AddMinutes(3),
                signingCredentials: new SigningCredentials(chave, SecurityAlgorithms.RsaSha256));
            return new JwtSecurityTokenHandler().WriteToken(jwt);
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage pedido, CancellationToken cancellationToken)
        {
            var provedor = pedido.RequestUri!.Host == "www.googleapis.com" ? "google" : "apple";
            Assert.Equal(provedor == "google" ? "https://www.googleapis.com/oauth2/v3/certs" :
                "https://appleid.apple.com/auth/keys", pedido.RequestUri.AbsoluteUri);
            var parametro = (provedor == "google" ? google : apple).ExportParameters(false);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { keys = new[] {
                    new { kty = "RSA", kid = provedor, use = "sig", alg = "RS256",
                        n = Base64UrlEncoder.Encode(parametro.Modulus), e = Base64UrlEncoder.Encode(parametro.Exponent) }
                } })
            });
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                google.Dispose();
                apple.Dispose();
            }
            base.Dispose(disposing);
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

    private sealed class FabricaApi(string conexao, DbContextOptions<ParallelMeDbContext> opcoes, TimeProvider? relogio = null, ChavesExternasTeste? chavesExternas = null) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:ParallelMe"] = conexao,
                ["OpenAI:ApiKey"] = "",
                ["IdentidadesExternas:Google:ClientId"] = chavesExternas is null ? "" : "google-parallelme-teste",
                ["IdentidadesExternas:Apple:ClientId"] = chavesExternas is null ? "" : "apple-parallelme-teste",
                ["Seguranca:Totp:Chave"] = Convert.ToBase64String(Chave[..32]),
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
                if (chavesExternas is not null)
                    services.AddHttpClient(nameof(apiParallelMe.Services.ValidadorIdentidadeExterna))
                        .ConfigurePrimaryHttpMessageHandler(() => chavesExternas);
                if (relogio is not null)
                {
                    services.RemoveAll<TimeProvider>();
                    services.AddSingleton(relogio);
                }
                services.RemoveAll<ParallelMeDbContext>();
                services.AddScoped(_ => new ParallelMeDbContext(opcoes));
            });
        }
    }
}
