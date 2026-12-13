using ParallelMe.Application.DTOs.Admin;
using ParallelMe.Infrastructure.Repositories.Admin;
using ParallelMe.Application.DTOs.IA;
using ParallelMe.Infrastructure.Repositories.IA;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.Suporte;
using ParallelMe.Domain.Entities.Usuarios;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Suporte;
using ParallelMe.Infrastructure.Security;

namespace ParallelMe.Tests.Integration.Suporte;

public sealed class EditorialSuporteSqlIntegrationTests
{
    [Fact]
    public async Task SomenteEditorPublicaEAsRevisoesPreservamVersoesAnteriores()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        await using var db = new ParallelMeDbContext(new DbContextOptionsBuilder<ParallelMeDbContext>()
            .UseSqlServer(conexao).Options);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());

        var email = $"editorial-{Guid.NewGuid():N}@parallelme.local";
        var senha = new PasswordHasher().GerarHash("EditorialTeste123!abc");
        var agora = DateTime.UtcNow;
        var usuario = Usuario.Criar("Maria", "Teste", email, email.ToUpperInvariant(),
            new DateOnly(1990, 1, 1), "1.0", agora, "1.0", agora,
            senha.PasswordHash, senha.AlgoritmoHash, senha.ParametrosHash);
        usuario.ConfirmarEmail();
        var uid = usuario.UsuarioId;
        var perfil = Guid.NewGuid();
        var perfilInativo = Guid.NewGuid();
        var admin = Guid.NewGuid();
        var slug = $"ajuda-{Guid.NewGuid():N}";
        var artigo = Guid.Empty;
        const string chave = "ARMAZENAMENTO.LIXEIRA.PRAZO_RECUPERACAO_DIAS";
        var parametroAnterior = await db.ParametrosSistema.AsNoTracking().SingleAsync(p => p.Chave == chave);

        try
        {
            db.Usuarios.Add(usuario);
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();

            var editorial = new EditorialSuporte(db);
            var acesso = new ConsultaAcessoAdministrativo(db);
            Assert.Null(await acesso.ListarPermissoesAsync(uid, default));
            var ia = new ConsultaAdministrativaIa(db);
            Assert.Null(await ia.ListarAsync(uid, null, default));
            var publico = new SuporteUsuario(db);
            var dados = new CriarArtigoAjudaRequest
            {
                Slug = slug, TipoConteudo = "FAQ", Titulo = "Pergunta frequente", Conteudo = "Resposta original",
                OrdemExibicao = 5
            };
            Assert.Equal(ResultadoEditorial.Proibido, (await editorial.CriarAsync(uid, dados, default)).Resultado);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT admin.Administradores (AdministradorId, UsuarioId) VALUES ({admin}, {uid});
                INSERT admin.PerfisAcesso (PerfilAcessoId, Codigo, Nome) VALUES ({perfil}, {perfil.ToString("N")}, N'Teste editorial');
                INSERT admin.AdministradorPerfis (AdministradorId, PerfilAcessoId) VALUES ({admin}, {perfil});
                INSERT admin.PerfilPermissoes (PerfilAcessoId, PermissaoId)
                SELECT {perfil}, PermissaoId FROM admin.Permissoes WHERE Codigo = 'SUPORTE.ATENDER';
                """);
            Assert.Equal("SUPORTE.ATENDER", Assert.Single((await acesso.ListarPermissoesAsync(uid, default))!).Codigo);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE admin.PerfisAcesso SET Ativo = 0 WHERE PerfilAcessoId = {perfil};
                """);
            Assert.Empty((await acesso.ListarPermissoesAsync(uid, default))!);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE admin.PerfisAcesso SET Ativo = 1 WHERE PerfilAcessoId = {perfil};
                """);
            Assert.Equal(ResultadoEditorial.Proibido, (await editorial.CriarAsync(uid, dados, default)).Resultado);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT admin.PerfilPermissoes (PerfilAcessoId, PermissaoId)
                SELECT {perfil}, PermissaoId FROM admin.Permissoes WHERE Codigo = 'SUPORTE.GERIR_CONTEUDO';
                """);

            Assert.Null(await ia.ListarAsync(uid, null, default));
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT admin.PerfilPermissoes (PerfilAcessoId, PermissaoId)
                SELECT {perfil}, PermissaoId FROM admin.Permissoes WHERE Codigo = 'IA.CONSULTAR_CONFIGURACOES';
                """);
            var configuracoes = (await ia.ListarAsync(uid, "C", default))!;
            Assert.All(configuracoes, c => Assert.Equal("C", c.Plano));
            var conversa = Assert.Single(configuracoes, c => c.Funcao == "CONVERSA");
            Assert.Equal("gpt-4.1-mini", conversa.Modelo);
            Assert.Equal("gpt-4.1", conversa.ModeloComplexo);
            Assert.Contains(configuracoes, c => c.Funcao == "RESUMO" && c.VersaoConfiguracao is null);

            var parametrosIa = new EditarConfiguracaoIa
            {
                VersaoAtual = 0, Provedor = "OPENAI", Modelo = "gpt-4.1-mini",
                CreditosPorResposta = 2, MaxTokensSaida = 512
            };
            Assert.Equal(ResultadoEdicaoIa.Proibido, (await ia.EditarAsync(uid, "B", "RESUMO", parametrosIa, default)).Resultado);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT admin.PerfilPermissoes (PerfilAcessoId, PermissaoId)
                SELECT {perfil}, PermissaoId FROM admin.Permissoes WHERE Codigo = 'IA.GERIR_CONFIGURACOES';
                """);
            Assert.Equal((ResultadoEdicaoIa.Sucesso, 1), await ia.EditarAsync(uid, "B", "RESUMO", parametrosIa, default));
            Assert.Equal((ResultadoEdicaoIa.Conflito, 1), await ia.EditarAsync(uid, "B", "RESUMO", parametrosIa, default));
            Assert.Equal((ResultadoEdicaoIa.Sucesso, 2), await ia.EditarAsync(uid, "B", "RESUMO", new()
            {
                VersaoAtual = 1, Provedor = "OPENAI", Modelo = "gpt-4.1-nano",
                CreditosPorResposta = 1, MaxTokensSaida = 256
            }, default));
            Assert.Equal(new[] { 2, 1 }, (await ia.HistoricoAsync(uid, "B", "RESUMO", 1, default))!
                .Select(h => h.VersaoConfiguracao));

            Assert.Null(await acesso.ListarPerfisAsync(uid, false, 1, default));
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT admin.PerfilPermissoes (PerfilAcessoId, PermissaoId)
                SELECT {perfil}, PermissaoId FROM admin.Permissoes WHERE Codigo = 'SISTEMA.CONSULTAR_PERFIS';
                """);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT admin.PerfisAcesso (PerfilAcessoId, Codigo, Nome, Ativo)
                VALUES ({perfilInativo}, {perfilInativo.ToString("N")}, N'Perfil inativo de teste', 0);
                """);
            var perfis = (await acesso.ListarPerfisAsync(uid, false, 1, default))!;
            Assert.Contains(Assert.Single(perfis, p => p.PerfilId == perfil).Permissoes,
                p => p.Codigo == "SUPORTE.ATENDER" && p.Ativa);
            Assert.All(perfis, p => Assert.True(p.Ativo));
            var inativo = Assert.Single((await acesso.ListarPerfisAsync(uid, true, 1, default))!,
                p => p.PerfilId == perfilInativo);
            Assert.False(inativo.Ativo);
            Assert.Empty(inativo.Permissoes);
            Assert.Empty((await acesso.ListarPerfisAsync(uid, false, 10000, default))!);

            Assert.Null(await acesso.ListarCatalogoAsync(uid, null, false, 1, default));
            Assert.Null(await acesso.ListarAdministradoresAsync(uid, false, 1, default));
            Assert.Null(await acesso.ListarAuditoriaAsync(uid, null, null, null, null, 1, default));
            Assert.False((await acesso.PermissoesDoAdministradorAsync(uid, admin, default)).Autorizado);
            Assert.Null(await acesso.ResumirAuditoriaAsync(uid, false, null, null, null, 1, default));
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT admin.PerfilPermissoes (PerfilAcessoId, PermissaoId)
                SELECT {perfil}, PermissaoId FROM admin.Permissoes WHERE Codigo IN
                    ('SISTEMA.CONSULTAR_PERMISSOES','SISTEMA.CONSULTAR_ADMINISTRADORES','SISTEMA.CONSULTAR_AUDITORIA');
                """);
            var catalogo = (await acesso.ListarCatalogoAsync(uid, "SISTEMA", false, 1, default))!;
            Assert.Contains(catalogo, p => p.Codigo == "SISTEMA.CONSULTAR_AUDITORIA");
            Assert.All(catalogo, p => Assert.Equal("SISTEMA", p.Modulo));
            var administradores = (await acesso.ListarAdministradoresAsync(uid, false, 1, default))!;
            var meuAdministrador = Assert.Single(administradores, a => a.AdministradorId == admin);
            Assert.Equal(uid, meuAdministrador.UsuarioId);
            Assert.Equal(perfil, Assert.Single(meuAdministrador.Perfis).PerfilId);
            var permissaoAuditoria = Assert.Single(catalogo, p => p.Codigo == "SISTEMA.CONSULTAR_AUDITORIA");
            Assert.Equal(permissaoAuditoria, Assert.Single((await acesso.ListarCatalogoAsync(
                uid, null, true, 1, default, permissaoAuditoria.PermissaoId))!));
            Assert.Equal(perfil, Assert.Single((await acesso.ListarPerfisAsync(uid, true, 1, default, perfilId: perfil))!).PerfilId);
            Assert.Contains((await acesso.ListarPerfisAsync(uid, false, 1, default,
                permissaoId: permissaoAuditoria.PermissaoId))!, p => p.PerfilId == perfil);
            Assert.Equal(admin, Assert.Single((await acesso.ListarAdministradoresAsync(uid, true, 1, default, admin))!).AdministradorId);
            Assert.Contains((await acesso.ListarAdministradoresAsync(uid, false, 1, default, perfilId: perfil))!,
                a => a.AdministradorId == admin);
            var efetivas = await acesso.PermissoesDoAdministradorAsync(uid, admin, default);
            Assert.True(efetivas.Autorizado);
            Assert.Contains(efetivas.Permissoes!, p => p.Codigo == permissaoAuditoria.Codigo);
            var ausente = await acesso.PermissoesDoAdministradorAsync(uid, Guid.NewGuid(), default);
            Assert.True(ausente.Autorizado);
            Assert.Null(ausente.Permissoes);
            Assert.Contains((await acesso.ResumirCatalogoPorModuloAsync(uid, default))!,
                c => c.Chave == "SISTEMA" && c.Total >= catalogo.Count);


            var parametros = new ParametrosAdministrativos(db);
            Assert.Null(await parametros.ListarAsync(uid, default));
            Assert.Equal(ResultadoParametroAdministrativo.Proibido,
                (await parametros.HistoricoAsync(uid, chave, 1, default)).Resultado);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT admin.PerfilPermissoes (PerfilAcessoId, PermissaoId)
                SELECT {perfil}, PermissaoId FROM admin.Permissoes WHERE Codigo = 'SISTEMA.CONSULTAR_PARAMETROS';
                """);
            Assert.Equal(ResultadoParametroAdministrativo.NaoEncontrado,
                (await parametros.HistoricoAsync(uid, "PARAMETRO.NAO.EXPOSTO", 1, default)).Resultado);
            var parametro = Assert.Single((await parametros.ListarAsync(uid, default))!, p => p.Chave == chave);
            var mudanca = new AtualizarParametroAdministrativo
            {
                Valor = parametro.Valor == 31 ? 30 : 31,
                VersaoRegistro = parametro.VersaoRegistro,
                Motivo = "Ajuste administrativo de teste"
            };
            Assert.Equal(ResultadoParametroAdministrativo.Proibido, await parametros.AtualizarAsync(uid, chave, mudanca, default));
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT admin.PerfilPermissoes (PerfilAcessoId, PermissaoId)
                SELECT {perfil}, PermissaoId FROM admin.Permissoes WHERE Codigo = 'SISTEMA.GERIR_PARAMETROS';
                """);
            Assert.Equal(ResultadoParametroAdministrativo.Invalido, await parametros.AtualizarAsync(uid, chave, new()
            {
                Valor = 0, VersaoRegistro = parametro.VersaoRegistro, Motivo = "Prazo inválido"
            }, default));
            Assert.Equal(ResultadoParametroAdministrativo.Sucesso, await parametros.AtualizarAsync(uid, chave, mudanca, default));
            Assert.Equal(ResultadoParametroAdministrativo.Conflito, await parametros.AtualizarAsync(uid, chave, mudanca, default));
            Assert.Equal(mudanca.Valor, Assert.Single((await parametros.ListarAsync(uid, default))!, p => p.Chave == chave).Valor);
            Assert.Equal(1, await db.Database.SqlQuery<int>($"""
                SELECT COUNT(*) AS [Value] FROM admin.AuditoriaAdministrativa
                WHERE AdministradorUsuarioId = {uid} AND Acao = 'ALTERAR_PARAMETRO' AND EntidadeId = {chave}
                """).SingleAsync());

            var (resultadoHistorico, revisoesParametro) = await parametros.HistoricoAsync(uid, chave, 1, default);
            Assert.Equal(ResultadoParametroAdministrativo.Sucesso, resultadoHistorico);
            var revisao = Assert.Single(revisoesParametro, r => r.OperadorUsuarioId == uid);
            Assert.Equal(parametro.Valor, revisao.ValorAnterior);
            Assert.Equal(mudanca.Valor, revisao.ValorNovo);
            Assert.Equal(mudanca.Motivo, revisao.Motivo);
            var parametroAtual = Assert.Single((await parametros.ListarAsync(uid, default))!, p => p.Chave == chave);
            var restauracao = new RestaurarParametroAdministrativo
            {
                VersaoRegistro = parametroAtual.VersaoRegistro, Motivo = "Retomar o prazo anterior"
            };
            var outroParametro = Assert.Single((await parametros.ListarAsync(uid, default))!,
                p => p.Chave == "VIDAS.EXCLUSAO.PRAZO_RECUPERACAO_DIAS");
            Assert.Equal(ResultadoParametroAdministrativo.NaoEncontrado,
                await parametros.RestaurarAsync(uid, outroParametro.Chave, revisao.AuditoriaId, new()
                {
                    VersaoRegistro = outroParametro.VersaoRegistro, Motivo = "Origem incorreta"
                }, default));
            Assert.Equal(ResultadoParametroAdministrativo.Sucesso,
                await parametros.RestaurarAsync(uid, chave, revisao.AuditoriaId, restauracao, default));
            Assert.Equal(ResultadoParametroAdministrativo.Conflito,
                await parametros.RestaurarAsync(uid, chave, revisao.AuditoriaId, restauracao, default));
            Assert.Equal(parametro.Valor,
                Assert.Single((await parametros.ListarAsync(uid, default))!, p => p.Chave == chave).Valor);
            var historicoRestaurado = (await parametros.HistoricoAsync(uid, chave, 1, default)).Revisoes;
            var auditoria = (await acesso.ListarAuditoriaAsync(uid, "SISTEMA", uid, null, null, 1, default))!;
            Assert.Equal(2, auditoria.Count(e => e.Acao == "ALTERAR_PARAMETRO" && e.EntidadeId == chave));
            Assert.Equal(auditoria[0], Assert.Single((await acesso.ListarAuditoriaAsync(
                uid, null, null, null, null, 1, default, auditoria[0].EventoId))!));
            Assert.Contains((await acesso.ResumirAuditoriaAsync(uid, false, null, null, null, 1, default))!,
                c => c.Chave == "SISTEMA" && c.Total >= 2);
            Assert.Contains((await acesso.ResumirAuditoriaAsync(uid, true, "SISTEMA", null, null, 1, default))!,
                c => c.Chave == "ALTERAR_PARAMETRO" && c.Total >= 2);
            Assert.Empty((await acesso.ListarAuditoriaAsync(uid, "SUPORTE", uid, null, null, 1, default))!);

            var registroRestauracao = Assert.Single(historicoRestaurado, r => r.AuditoriaOrigemId == revisao.AuditoriaId);
            Assert.Equal(mudanca.Valor, registroRestauracao.ValorAnterior);
            Assert.Equal(parametro.Valor, registroRestauracao.ValorNovo);
            Assert.Equal(restauracao.Motivo, registroRestauracao.Motivo);


            var criada = await editorial.CriarAsync(uid, dados, default);
            Assert.Equal(ResultadoEditorial.Sucesso, criada.Resultado);
            artigo = criada.Id;
            Assert.Null(await publico.ObterArtigoAsync(slug, default));
            Assert.Contains((await editorial.ListarAsync(uid, "RASCUNHO", 1, default))!, a => a.ArtigoId == artigo);
            Assert.Equal(ResultadoEditorial.Conflito, (await editorial.CriarAsync(uid, dados, default)).Resultado);

            Assert.Equal(ResultadoEditorial.Sucesso, await editorial.EditarAsync(uid, artigo, new()
            {
                VersaoAtual = 1, Titulo = dados.Titulo, TipoConteudo = "FAQ", Conteudo = "Resposta revisada",
                OrdemExibicao = 7
            }, default));
            Assert.Equal(ResultadoEditorial.Conflito, await editorial.AlterarPublicacaoAsync(uid, artigo,
                new() { VersaoAtual = 1, StatusPublicacao = "PUBLICADO" }, default));
            Assert.Equal(ResultadoEditorial.Sucesso, await editorial.AlterarPublicacaoAsync(uid, artigo,
                new() { VersaoAtual = 2, StatusPublicacao = "PUBLICADO" }, default));
            Assert.Equal("Resposta revisada", (await publico.ObterArtigoAsync(slug, default))?.Conteudo);
            Assert.Equal(ResultadoEditorial.Sucesso, await editorial.AlterarPublicacaoAsync(uid, artigo,
                new() { VersaoAtual = 3, StatusPublicacao = "ARQUIVADO" }, default));
            Assert.Null(await publico.ObterArtigoAsync(slug, default));

            var historico = await editorial.HistoricoAsync(uid, artigo, 1, default);
            Assert.Equal(new[] { 3, 2, 1 }, historico.Revisoes.Select(v => v.NumeroVersao));
            Assert.Equal("Resposta original", historico.Revisoes[^1].Conteudo);
            Assert.Equal((short)5, historico.Revisoes[^1].OrdemExibicao);
            Assert.Equal("PUBLICADO", historico.Revisoes[0].StatusPublicacao);
            Assert.Equal(4, await db.Database.SqlQuery<int>($"""
                SELECT COUNT(*) AS [Value] FROM admin.AuditoriaAdministrativa
                WHERE AdministradorUsuarioId = {uid} AND EntidadeId = {artigo.ToString("D")}
                """).SingleAsync());
        }
        finally
        {
            db.ChangeTracker.Clear();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE suporte.HistoricoArtigos WHERE ArtigoId = {artigo};
                DELETE suporte.Artigos WHERE ArtigoId = {artigo};
                UPDATE admin.ParametrosSistema SET Valor = {parametroAnterior.Valor},
                    DataAlteracao = {parametroAnterior.DataAlteracao}, AlteradoPorUsuarioId = {parametroAnterior.AlteradoPorUsuarioId}
                WHERE Chave = {chave} AND AlteradoPorUsuarioId = {uid};
                DELETE admin.AuditoriaAdministrativa WHERE AdministradorUsuarioId = {uid};
                DELETE admin.AdministradorPerfis WHERE AdministradorId = {admin};
                DELETE ia.HistoricoConfiguracoes WHERE AlteradoPorUsuarioId = {uid};
                DELETE ia.ConfiguracoesPlano WHERE AlteradaPorUsuarioId = {uid};
                DELETE admin.PerfilPermissoes WHERE PerfilAcessoId = {perfil};
                DELETE admin.Administradores WHERE AdministradorId = {admin};
                DELETE admin.PerfisAcesso WHERE PerfilAcessoId IN ({perfil}, {perfilInativo});
                DELETE usuarios.Credenciais WHERE UsuarioId = {uid};
                DELETE usuarios.Usuarios WHERE UsuarioId = {uid};
                """);
        }
    }
}
