using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.Vidas;
using ParallelMe.Domain.Entities.Usuarios;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Vidas;
using ParallelMe.Infrastructure.Security;

namespace ParallelMe.Tests.Integration.Vidas;

public sealed class HistoriasSqlIntegrationTests
{
    [Fact]
    public async Task ExpurgoVencidoApagaConteudoEPreservaArquivoCompartilhadoComOutraVida()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        await using var db = new ParallelMeDbContext(new DbContextOptionsBuilder<ParallelMeDbContext>()
            .UseSqlServer(conexao).Options);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());

        var autor = CriarUsuario();
        var leitor = CriarUsuario();
        var uid = autor.UsuarioId;
        var outro = leitor.UsuarioId;
        var vida = Guid.NewGuid();
        var vizinha = Guid.NewGuid();
        var arquivo = Guid.NewGuid();
        var compartilhado = Guid.NewGuid();
        var objeto = Guid.NewGuid();
        var agora = DateTime.UtcNow;
        var expurgo = new ExpurgoVidas(db);
        try
        {
            db.AddRange(autor, leitor,
                new Vida { VidaId = vida, Nome = "Vida que vencerá", Descricao = "Texto privado", StatusVida = StatusVidaEnum.Ativa, DataCriacao = agora },
                new Vida { VidaId = vizinha, Nome = "Vida preservada", StatusVida = StatusVidaEnum.Ativa, DataCriacao = agora });
            await db.SaveChangesAsync();
            db.AddRange(Participacao(vida, uid, PapelParticipanteVidaEnum.Proprietario),
                Participacao(vida, outro, PapelParticipanteVidaEnum.Leitor),
                Participacao(vizinha, uid, PapelParticipanteVidaEnum.Proprietario));
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT armazenamento.CiclosArmazenamento
                    (UsuarioId, IdentificadorCiclo, InicioCiclo, FimCiclo, CotaPlanoBytes)
                VALUES ({uid}, 'expurgo-vidas', {agora.AddDays(-1)}, {agora.AddDays(1)}, 10000)
                """);

            var historias = new HistoriaRepository(db);
            var dados = new HistoriaRequest { Titulo = "Relato", Conteudo = "Conteúdo confidencial", Classificacao = 1 };
            var historia = (await historias.GravarAsync(uid, vida, null, dados, default)).Id;
            var historiaVizinha = (await historias.GravarAsync(uid, vizinha, null, dados, default)).Id;
            Assert.NotEqual(Guid.Empty, historia);
            Assert.NotEqual(Guid.Empty, historiaVizinha);
            Assert.Equal(ResultadoAnexoHistoria.Sucesso,
                await historias.EnviarAnexoAsync(uid, vida, historia, arquivo, "exclusivo.bin", [9, 8, 7], default));
            Assert.Equal(ResultadoAnexoHistoria.Sucesso,
                await historias.EnviarAnexoAsync(uid, vida, historia, compartilhado, "compartilhado.bin", [1, 2], default));
            var memoria = await new MemoriaRepository(db).GravarAsync(uid, vida, null,
                new() { Titulo = "Memória", Conteudo = "Conteúdo privado", Classificacao = 1 }, default);
            Assert.Equal(ResultadoGravacaoMemoria.Sucesso, memoria.Resultado);
            var conversas = new ConversasVida(db);
            var conversa = (await conversas.CriarAsync(uid, vida, "Conversa privada", default)).Id;
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT ia.Mensagens (ConversaId, NumeroSequencial, Papel, Conteudo)
                VALUES ({conversa}, 1, 2, N'Mensagem de teste');
                UPDATE armazenamento.ConteudosArquivos SET ChaveNuvem = {objeto} WHERE ArquivoId = {arquivo};
                INSERT armazenamento.VinculosArquivos (ArquivoId, VidaId, TipoRegistro, RegistroId, Finalidade, VinculadoPorUsuarioId)
                VALUES ({compartilhado}, {vizinha}, 'HISTORIA', {historiaVizinha}, 'ANEXO', {uid});
                """);
            Assert.Equal(ParallelMe.Application.DTOs.IA.OperacaoConversa.Sucesso, (await conversas.CompartilharAsync(uid, vida, conversa,
                new() { Modo = 2, Destinatarios = [outro] }, default)).Resultado);

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE vidas.Vidas SET StatusVida = 3, SolicitacaoExclusaoEm = {agora},
                    ExclusaoDefinitivaPrevistaEm = {agora.AddDays(1)}, ExclusaoSolicitadaPorUsuarioId = {uid}
                WHERE VidaId = {vida};
                """);
            Assert.Null(await expurgo.PendenteAsync(vida, outro, default));
            Assert.Equal("EM_RECUPERACAO", (await expurgo.PendenteAsync(vida, uid, default))!.Estado);
            Assert.Equal("PROIBIDO", await expurgo.ProcessarAsync(vida, outro, default));
            Assert.Equal("EM_RECUPERACAO", await expurgo.ProcessarAsync(vida, null, default));
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE vidas.Vidas SET SolicitacaoExclusaoEm = {agora.AddDays(-2)}, ExclusaoDefinitivaPrevistaEm = {agora.AddDays(-1)}
                WHERE VidaId = {vida};
                UPDATE ia.Mensagens SET StatusMensagem = 2 WHERE ConversaId = {conversa};
                """);
            Assert.Equal("GERACAO_EM_PROCESSAMENTO", await expurgo.ProcessarAsync(vida, null, default));
            Assert.Contains(await expurgo.ImpedimentosAsync(1, default), v => v.VidaId == vida);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE ia.Mensagens SET StatusMensagem = 1 WHERE ConversaId = {conversa};
                """);
            Assert.Contains(await expurgo.FilaAsync("APTO", 1, default), v => v.VidaId == vida);
            Assert.Equal("CONCLUIDO", await expurgo.ProcessarAsync(vida, null, default));
            Assert.Equal("CONCLUIDO", await expurgo.ProcessarAsync(vida, null, default));

            var recibo = Assert.Single(await expurgo.ComprovantesAsync(uid, 1, default));
            Assert.Equal(recibo, await expurgo.ComprovanteAsync(uid, vida, default));
            Assert.Equal((1, 1, 1, 1, 1), (recibo.Historias, recibo.Memorias, recibo.Conversas, recibo.Arquivos, recibo.ObjetosPendentes));
            Assert.Null(await expurgo.ComprovanteAsync(outro, vida, default));
            Assert.Contains(await expurgo.RegistrosAsync(1, default), r => r.VidaId == vida);
            Assert.Equal(uid, (await expurgo.RegistroAsync(vida, default))!.SolicitanteId);
            Assert.True((await expurgo.ResumoAsync(default)).ComObjetosPendentes > 0);

            Assert.False(await db.Database.SqlQuery<int>($"""
                SELECT 1 AS [Value] FROM vidas.Historias WHERE VidaId = {vida}
                UNION ALL SELECT 1 FROM memorias.Memorias WHERE VidaId = {vida}
                UNION ALL SELECT 1 FROM ia.Mensagens WHERE ConversaId = {conversa}
                UNION ALL SELECT 1 FROM ia.ConversaCompartilhamentos WHERE ConversaId = {conversa}
                UNION ALL SELECT 1 FROM armazenamento.ConteudosArquivos WHERE ArquivoId = {arquivo}
                """).AnyAsync());
            Assert.Equal("Vida excluída", await db.Database.SqlQuery<string>($"""
                SELECT Nome AS [Value] FROM vidas.Vidas WHERE VidaId = {vida} AND StatusVida = 4
                """).SingleAsync());
            Assert.Equal(new byte[] { 1, 2 }, (await historias.BaixarAnexoAsync(uid, vizinha, historiaVizinha, compartilhado, default))!.Conteudo);
            Assert.Equal(2, await db.Database.SqlQuery<long>($"""
                SELECT EspacoUtilizadoBytes AS [Value] FROM armazenamento.CiclosArmazenamento WHERE UsuarioId = {uid}
                """).SingleAsync());
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE vidas.ExpurgosVidaObjetos WHERE VidaId = {vida};
                DELETE vidas.ExpurgosVida WHERE VidaId = {vida};
                DELETE t FROM ia.ConversaCompartilhamentoDestinatarios t JOIN ia.ConversaCompartilhamentos s ON t.CompartilhamentoId=s.CompartilhamentoId JOIN ia.Conversas c ON c.ConversaId=s.ConversaId WHERE c.VidaId={vida};
                DELETE t FROM ia.ConversaCompartilhamentoMensagens t JOIN ia.ConversaCompartilhamentos s ON t.CompartilhamentoId=s.CompartilhamentoId JOIN ia.Conversas c ON c.ConversaId=s.ConversaId WHERE c.VidaId={vida};
                DELETE ia.ConversaCompartilhamentos WHERE ConversaId IN (SELECT ConversaId FROM ia.Conversas WHERE VidaId={vida});
                DELETE ia.Mensagens WHERE ConversaId IN (SELECT ConversaId FROM ia.Conversas WHERE VidaId={vida});
                DELETE ia.Conversas WHERE VidaId={vida};
                DELETE memorias.MemoriaHistorico WHERE MemoriaId IN (SELECT MemoriaId FROM memorias.Memorias WHERE VidaId={vida});
                DELETE memorias.Memorias WHERE VidaId={vida};
                DELETE armazenamento.VinculosArquivos WHERE VidaId IN ({vida},{vizinha});
                DELETE armazenamento.ConteudosArquivos WHERE ArquivoId IN ({arquivo},{compartilhado});
                DELETE armazenamento.ExclusoesNuvem WHERE ChaveNuvem={objeto};
                DELETE armazenamento.MovimentacoesEspaco WHERE UsuarioId={uid};
                DELETE armazenamento.Arquivos WHERE ArquivoId IN ({arquivo},{compartilhado});
                DELETE armazenamento.CiclosArmazenamento WHERE UsuarioId={uid};
                DELETE vidas.HistoriasHistorico WHERE HistoriaId IN (SELECT HistoriaId FROM vidas.Historias WHERE VidaId IN ({vida},{vizinha}));
                DELETE vidas.Historias WHERE VidaId IN ({vida},{vizinha});
                DELETE vidas.ParticipantesHistorico WHERE VidaId IN ({vida},{vizinha});
                DELETE vidas.Participantes WHERE VidaId IN ({vida},{vizinha});
                DELETE vidas.Vidas WHERE VidaId IN ({vida},{vizinha});
                DELETE usuarios.Credenciais WHERE UsuarioId IN ({uid},{outro});
                DELETE usuarios.Usuarios WHERE UsuarioId IN ({uid},{outro});
                """);
        }
    }

    [Fact]
    public async Task ProtegeHistoriasPrivadasEVersoesAnterioresERejeitaEdicaoObsoleta()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        await using var db = new ParallelMeDbContext(new DbContextOptionsBuilder<ParallelMeDbContext>()
            .UseSqlServer(conexao).Options);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());

        var autor = CriarUsuario();
        var leitor = CriarUsuario();
        var vida = Guid.NewGuid();
        try
        {
            db.AddRange(autor, leitor, new Vida
            {
                VidaId = vida,
                Nome = "Teste de histórias",
                StatusVida = StatusVidaEnum.Ativa,
                DataCriacao = DateTime.UtcNow
            });
            await db.SaveChangesAsync();

            db.AddRange(Participacao(vida, autor.UsuarioId, PapelParticipanteVidaEnum.Proprietario),
                Participacao(vida, leitor.UsuarioId, PapelParticipanteVidaEnum.Leitor));
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();

            var categorias = new CategoriasConteudo(db);
            var tipo = TipoCategoriaConteudo.Historia;
            var catalogo = (await categorias.ListarAsync(leitor.UsuarioId, vida, tipo, false, 1, default))!;
            var padrao = Assert.Single(catalogo, c => c.Nome == "Estudos");
            Assert.True(padrao.CategoriaSistema);
            Assert.Equal(ResultadoCategoriaConteudo.NaoEncontrada,
                (await categorias.GravarAsync(autor.UsuarioId, vida, tipo, padrao.CategoriaId, null, default)).Resultado);
            var dadosCategoria = new CategoriaConteudoRequest { Nome = "Diário" };
            Assert.Equal(ResultadoCategoriaConteudo.Proibida,
                (await categorias.GravarAsync(leitor.UsuarioId, vida, tipo, null, dadosCategoria, default)).Resultado);
            var (categoriaResultado, categoriaId) = await categorias.GravarAsync(
                autor.UsuarioId, vida, tipo, null, dadosCategoria, default);
            Assert.Equal(ResultadoCategoriaConteudo.Sucesso, categoriaResultado);
            Assert.Equal(ResultadoCategoriaConteudo.NomeEmUso,
                (await categorias.GravarAsync(autor.UsuarioId, vida, tipo, null, dadosCategoria, default)).Resultado);
            var memoria = await categorias.GravarAsync(autor.UsuarioId, vida, TipoCategoriaConteudo.Memoria,
                null, dadosCategoria, default);
            Assert.Equal(ResultadoCategoriaConteudo.Sucesso, memoria.Resultado);
            Assert.Contains((await categorias.ListarAsync(leitor.UsuarioId, vida, TipoCategoriaConteudo.Memoria, false, 1, default))!,
                c => c.CategoriaId == memoria.Id);
            Assert.DoesNotContain((await categorias.ListarAsync(leitor.UsuarioId, vida, tipo, false, 1, default))!,
                c => c.CategoriaId == memoria.Id);

            var repo = new HistoriaRepository(db);
            var (resultado, historia) = await repo.GravarAsync(autor.UsuarioId, vida, null,
                new() { Titulo = "Relato privado", Conteudo = "Texto privado", Classificacao = 1, Privada = true, CategoriaHistoriaId = categoriaId },
                default);
            Assert.Equal(ResultadoGravacaoHistoria.Sucesso, resultado);
            Assert.Null(await repo.ObterAsync(leitor.UsuarioId, vida, historia, default));
            Assert.Null(await repo.HistoricoAsync(leitor.UsuarioId, vida, historia, 1, default));
            var encontradas = await repo.ListarAsync(leitor.UsuarioId, vida,
                new("privado", null, null, null), 1, default);
            Assert.NotNull(encontradas);
            Assert.Empty(encontradas);
            Assert.Null(await repo.ObterAsync(autor.UsuarioId, Guid.NewGuid(), historia, default));

            var arquivo = Guid.NewGuid();
            var conteudo = new byte[9200];
            conteudo[^1] = 42;
            Assert.Equal(ResultadoAnexoHistoria.CotaInsuficiente,
                await repo.EnviarAnexoAsync(autor.UsuarioId, vida, historia, arquivo, "documento.bin", conteudo, default));
            var agora = DateTime.UtcNow;
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT armazenamento.CiclosArmazenamento
                    (UsuarioId, IdentificadorCiclo, InicioCiclo, FimCiclo, CotaPlanoBytes, EspacoReservadoBytes)
                VALUES ({autor.UsuarioId}, 'historia-anexo', {agora.AddDays(-1)}, {agora.AddDays(1)}, 10000, 800);
                """);
            Assert.Equal(ResultadoAnexoHistoria.Sucesso,
                await repo.EnviarAnexoAsync(autor.UsuarioId, vida, historia, arquivo, "../documento.bin", conteudo, default));
            Assert.Equal(ResultadoAnexoHistoria.Sucesso,
                await repo.EnviarAnexoAsync(autor.UsuarioId, vida, historia, arquivo, "documento.bin", conteudo, default));
            Assert.Equal(ResultadoAnexoHistoria.Conflito,
                await repo.EnviarAnexoAsync(autor.UsuarioId, vida, historia, arquivo, "documento.bin", [1, 2], default));
            Assert.Null(await repo.ListarAnexosAsync(leitor.UsuarioId, vida, historia, 1, default));
            Assert.Null(await repo.BaixarAnexoAsync(leitor.UsuarioId, vida, historia, arquivo, default));
            Assert.Null(await repo.BaixarAnexoAsync(autor.UsuarioId, Guid.NewGuid(), historia, arquivo, default));
            Assert.Equal(9200, await db.Database.SqlQuery<long>($"""
                SELECT EspacoUtilizadoBytes AS [Value] FROM armazenamento.CiclosArmazenamento
                WHERE UsuarioId = {autor.UsuarioId} AND IdentificadorCiclo = 'historia-anexo'
                """).SingleAsync());

            var inicial = await repo.ObterAsync(autor.UsuarioId, vida, historia, default);
            Assert.NotNull(inicial);
            Assert.Equal(ResultadoCategoriaConteudo.Sucesso,
                (await categorias.GravarAsync(autor.UsuarioId, vida, tipo, categoriaId, null, default)).Resultado);
            Assert.DoesNotContain((await categorias.ListarAsync(leitor.UsuarioId, vida, tipo, true, 1, default))!,
                c => c.CategoriaId == categoriaId);
            Assert.False(Assert.Single((await categorias.ListarAsync(autor.UsuarioId, vida, tipo, true, 1, default))!,
                c => c.CategoriaId == categoriaId).Ativa);
            Assert.Equal(ResultadoGravacaoHistoria.CategoriaInvalida, (await repo.GravarAsync(autor.UsuarioId, vida, null,
                new() { Titulo = "Nova", Conteudo = "Texto", Classificacao = 1, CategoriaHistoriaId = categoriaId },
                default)).Resultado);
            var publicada = new HistoriaRequest
            {
                Titulo = "Consequência compartilhada",
                Conteudo = "Texto compartilhado",
                Classificacao = 3,
                CategoriaHistoriaId = categoriaId,
                VersaoRegistro = inicial.VersaoRegistro
            };

            Assert.Equal(ResultadoGravacaoHistoria.Sucesso,
                (await repo.GravarAsync(autor.UsuarioId, vida, historia, publicada, default)).Resultado);
            Assert.Equal(ResultadoGravacaoHistoria.Conflito,
                (await repo.GravarAsync(autor.UsuarioId, vida, historia, publicada, default)).Resultado);
            Assert.Equal(ResultadoGravacaoHistoria.Proibida,
                (await repo.GravarAsync(leitor.UsuarioId, vida, historia, publicada, default)).Resultado);

            Assert.Equal(ResultadoAnexoHistoria.Proibido,
                await repo.EnviarAnexoAsync(leitor.UsuarioId, vida, historia, Guid.NewGuid(), "documento.bin", [1], default));
            Assert.Equal(ResultadoAnexoHistoria.CotaInsuficiente,
                await repo.EnviarAnexoAsync(autor.UsuarioId, vida, historia, Guid.NewGuid(), "documento.bin", [1], default));
            var listado = Assert.Single((await repo.ListarAnexosAsync(leitor.UsuarioId, vida, historia, 1, default))!);
            Assert.Equal(arquivo, listado.ArquivoId);
            Assert.Equal("documento.bin", listado.NomeOriginal);
            Assert.Equal(ResultadoAnexoHistoria.ArquivoInvalido,
                await repo.DefinirCapaAsync(autor.UsuarioId, vida, historia, arquivo, default));
            var download = await repo.BaixarAnexoAsync(leitor.UsuarioId, vida, historia, arquivo, default);
            Assert.Equal(conteudo, download!.Conteudo);

            Assert.Equal(ResultadoAnexoHistoria.Sucesso,
                await repo.AlterarLixeiraAnexoAsync(autor.UsuarioId, vida, historia, arquivo, 30, default));
            Assert.Equal(ResultadoAnexoHistoria.Sucesso,
                await repo.AlterarLixeiraAnexoAsync(autor.UsuarioId, vida, historia, arquivo, 30, default));
            Assert.Empty((await repo.ListarAnexosAsync(leitor.UsuarioId, vida, historia, 1, default))!);
            Assert.Null(await repo.BaixarAnexoAsync(leitor.UsuarioId, vida, historia, arquivo, default));
            Assert.Null(await repo.ListarAnexosLixeiraAsync(leitor.UsuarioId, vida, historia, 1, default));
            Assert.Equal(ResultadoAnexoHistoria.Proibido,
                await repo.AlterarLixeiraAnexoAsync(leitor.UsuarioId, vida, historia, arquivo, null, default));
            Assert.Equal(arquivo, Assert.Single(
                (await repo.ListarAnexosLixeiraAsync(autor.UsuarioId, vida, historia, 1, default))!).ArquivoId);
            Assert.Equal(9200, await db.Database.SqlQuery<long>($"""
                SELECT EspacoUtilizadoBytes AS [Value] FROM armazenamento.CiclosArmazenamento
                WHERE UsuarioId = {autor.UsuarioId}
                """).SingleAsync());
            Assert.Equal(ResultadoAnexoHistoria.Sucesso,
                await repo.AlterarLixeiraAnexoAsync(autor.UsuarioId, vida, historia, arquivo, null, default));
            Assert.Equal(conteudo, (await repo.BaixarAnexoAsync(leitor.UsuarioId, vida, historia, arquivo, default))!.Conteudo);
            Assert.Equal(ResultadoAnexoHistoria.Sucesso,
                await repo.AlterarLixeiraAnexoAsync(autor.UsuarioId, vida, historia, arquivo, 30, default));

            var expurgo = new ExpurgoAnexosHistoria(db);
            Assert.DoesNotContain(await expurgo.ListarVencidosAsync(default), item => item.ArquivoId == arquivo);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE armazenamento.Lixeira SET DataExclusao = {agora.AddDays(-31)}, DataLimiteRestauracao = {agora.AddDays(-1)}
                WHERE ArquivoId = {arquivo} AND StatusItem = 'NA_LIXEIRA'
                """);
            Assert.Equal(ResultadoAnexoHistoria.PrazoExpirado,
                await repo.AlterarLixeiraAnexoAsync(autor.UsuarioId, vida, historia, arquivo, null, default));
            var vencido = Assert.Single(await expurgo.ListarVencidosAsync(default), item => item.ArquivoId == arquivo);
            await expurgo.ExpurgarAsync(vencido, default);
            await expurgo.ExpurgarAsync(vencido, default);
            Assert.False(await db.Database.SqlQuery<int>($"""
                SELECT 1 AS [Value] FROM armazenamento.ConteudosArquivos WHERE ArquivoId = {arquivo}
                """).AnyAsync());
            Assert.Equal(0, await db.Database.SqlQuery<long>($"""
                SELECT EspacoUtilizadoBytes AS [Value] FROM armazenamento.CiclosArmazenamento
                WHERE UsuarioId = {autor.UsuarioId}
                """).SingleAsync());
            Assert.Equal(1, await db.Database.SqlQuery<int>($"""
                SELECT COUNT(*) AS [Value] FROM armazenamento.MovimentacoesEspaco
                WHERE ArquivoId = {arquivo} AND TipoMovimentacao = 'EXPURGO'
                """).SingleAsync());

            var atual = await repo.ObterAsync(leitor.UsuarioId, vida, historia, default);
            Assert.NotNull(atual);
            Assert.Equal((byte)3, atual.Classificacao);
            var versoesDoLeitor = await repo.HistoricoAsync(leitor.UsuarioId, vida, historia, 1, default);
            Assert.NotNull(versoesDoLeitor);
            Assert.Empty(versoesDoLeitor);
            var versoesDoAutor = await repo.HistoricoAsync(autor.UsuarioId, vida, historia, 1, default);
            Assert.NotNull(versoesDoAutor);
            Assert.Equal("Texto privado", Assert.Single(versoesDoAutor).Conteudo);

            var imagem = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+X2ioAAAAASUVORK5CYII=");
            var primeiraCapa = Guid.NewGuid();
            var segundaCapa = Guid.NewGuid();
            foreach (var id in new[] { primeiraCapa, segundaCapa })
                Assert.Equal(ResultadoAnexoHistoria.Sucesso,
                    await repo.EnviarAnexoAsync(autor.UsuarioId, vida, historia, id, "capa.png", imagem, default));

            Assert.Equal(ResultadoAnexoHistoria.Proibido,
                await repo.DefinirCapaAsync(leitor.UsuarioId, vida, historia, primeiraCapa, default));
            Assert.Equal(ResultadoAnexoHistoria.NaoEncontrado,
                await repo.DefinirCapaAsync(autor.UsuarioId, vida, historia, Guid.NewGuid(), default));
            Assert.Equal(ResultadoAnexoHistoria.Sucesso,
                await repo.DefinirCapaAsync(autor.UsuarioId, vida, historia, primeiraCapa, default));
            Assert.Equal(ResultadoAnexoHistoria.Sucesso,
                await repo.DefinirCapaAsync(autor.UsuarioId, vida, historia, segundaCapa, default));
            var listaComCapa = (await repo.ListarAnexosAsync(leitor.UsuarioId, vida, historia, 1, default))!;
            Assert.Equal(2, listaComCapa.Count);
            Assert.Equal(segundaCapa, Assert.Single(listaComCapa, a => a.Capa).ArquivoId);
            var capa = await repo.ObterCapaAsync(leitor.UsuarioId, vida, historia, default);
            Assert.Equal("image/png", capa!.ContentType);
            Assert.Equal(imagem, capa.Conteudo);
            Assert.Equal(ResultadoAnexoHistoria.Sucesso,
                await repo.AlterarLixeiraAnexoAsync(autor.UsuarioId, vida, historia, segundaCapa, 30, default));
            Assert.Null(await repo.ObterCapaAsync(leitor.UsuarioId, vida, historia, default));
            Assert.Equal(ResultadoAnexoHistoria.Sucesso,
                await repo.AlterarLixeiraAnexoAsync(autor.UsuarioId, vida, historia, segundaCapa, null, default));
            Assert.DoesNotContain((await repo.ListarAnexosAsync(leitor.UsuarioId, vida, historia, 1, default))!, a => a.Capa);
            Assert.Equal(ResultadoAnexoHistoria.Sucesso,
                await repo.DefinirCapaAsync(autor.UsuarioId, vida, historia, primeiraCapa, default));
            Assert.Equal(ResultadoGravacaoHistoria.Sucesso,
                (await repo.GravarAsync(autor.UsuarioId, vida, historia, new()
                {
                    Titulo = "Privada novamente", Conteudo = "Texto privado", Classificacao = 1,
                    Privada = true, VersaoRegistro = atual.VersaoRegistro
                }, default)).Resultado);
            Assert.Null(await repo.ObterCapaAsync(leitor.UsuarioId, vida, historia, default));
            Assert.NotNull(await repo.ObterCapaAsync(autor.UsuarioId, vida, historia, default));
            Assert.Equal(ResultadoAnexoHistoria.Sucesso,
                await repo.DefinirCapaAsync(autor.UsuarioId, vida, historia, null, default));
            Assert.Null(await repo.ObterCapaAsync(autor.UsuarioId, vida, historia, default));
            Assert.NotNull(await repo.BaixarAnexoAsync(autor.UsuarioId, vida, historia, primeiraCapa, default));
        }
        finally
        {
            db.ChangeTracker.Clear();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM armazenamento.MovimentacoesEspaco WHERE UsuarioId = {autor.UsuarioId};
                DELETE FROM armazenamento.VinculosArquivos WHERE VidaId = {vida};
                DELETE FROM armazenamento.Lixeira WHERE UsuarioId = {autor.UsuarioId};
                DELETE FROM armazenamento.Arquivos WHERE UsuarioProprietarioId = {autor.UsuarioId};
                DELETE FROM armazenamento.CiclosArmazenamento WHERE UsuarioId = {autor.UsuarioId};
                DELETE FROM vidas.HistoriasHistorico WHERE HistoriaId IN
                    (SELECT HistoriaId FROM vidas.Historias WHERE VidaId = {vida});
                DELETE FROM vidas.Historias WHERE VidaId = {vida};
                DELETE FROM vidas.CategoriasHistoria WHERE VidaId = {vida};
                DELETE FROM memorias.Categorias WHERE VidaId = {vida};
                """);
            await db.ParticipantesVida.Where(p => p.VidaId == vida).ExecuteDeleteAsync();
            await db.Vidas.Where(v => v.VidaId == vida).ExecuteDeleteAsync();
            await db.Credenciais.Where(c => c.UsuarioId == autor.UsuarioId || c.UsuarioId == leitor.UsuarioId).ExecuteDeleteAsync();
            await db.Usuarios.Where(u => u.UsuarioId == autor.UsuarioId || u.UsuarioId == leitor.UsuarioId).ExecuteDeleteAsync();
        }
    }

    private static Usuario CriarUsuario()
    {
        var email = $"historias-{Guid.NewGuid():N}@parallelme.local";
        var senha = new PasswordHasher().GerarHash("HistoriasTeste123!abc");
        var agora = DateTime.UtcNow;
        var usuario = Usuario.Criar("Maria", "Teste", email, email.ToUpperInvariant(),
            new DateOnly(1990, 1, 1), "1.0", agora, "1.0", agora,
            senha.PasswordHash, senha.AlgoritmoHash, senha.ParametrosHash);
        usuario.ConfirmarEmail();
        return usuario;
    }

    private static ParticipanteVida Participacao(Guid vida, Guid usuario, PapelParticipanteVidaEnum papel) =>
        new()
        {
            ParticipanteId = Guid.NewGuid(),
            VidaId = vida,
            UsuarioId = usuario,
            Papel = papel,
            DataEntrada = DateTime.UtcNow
        };
}
