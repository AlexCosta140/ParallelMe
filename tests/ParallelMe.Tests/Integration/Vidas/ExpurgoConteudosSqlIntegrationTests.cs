using Microsoft.EntityFrameworkCore;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Vidas;
using static ParallelMe.Tests.Integration.Vidas.MidiaExtratoArmazenamentoSqlIntegrationTests;

namespace ParallelMe.Tests.Integration.Vidas;

[Collection("Armazenamento SQL exclusivo")]
public sealed class ExpurgoConteudosSqlIntegrationTests
{
    [Fact]
    public async Task RemoveVencidosPreservaCompartilhadosELiberaCotaUmaVez()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        await using var db = new ParallelMeDbContext(new DbContextOptionsBuilder<ParallelMeDbContext>()
            .UseSqlServer(conexao).Options);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());

        await using var transacao = await db.Database.BeginTransactionAsync();
        var autor = NovoUsuario();
        db.Add(autor);
        await db.SaveChangesAsync();
        var dono = autor.UsuarioId;

        var vencida = Guid.NewGuid();
        var recuperavel = Guid.NewGuid();
        var memoria = Guid.NewGuid();
        var exclusivo = Guid.NewGuid();
        var compartilhado = Guid.NewGuid();
        var objeto = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @vida uniqueidentifier = NEWID(), @agora datetime2(3) = SYSUTCDATETIME();

            INSERT vidas.Vidas (VidaId, Nome) VALUES (@vida, N'Vida de expurgo');
            INSERT vidas.Historias (HistoriaId, VidaId, CriadoPorUsuarioId, Titulo, Conteudo,
                StatusHistoria, DataExclusao, ExclusaoDefinitivaPrevistaEm)
            VALUES ({vencida}, @vida, {dono}, N'História vencida', N'Vencida', 2, DATEADD(day, -2, @agora), DATEADD(day, -1, @agora)),
                   ({recuperavel}, @vida, {dono}, N'História recuperável', N'Recuperável', 2, @agora, DATEADD(day, 1, @agora));
            INSERT memorias.Memorias (MemoriaId, VidaId, CriadoPorUsuarioId, Titulo, Conteudo,
                StatusMemoria, DataExclusao, ExclusaoDefinitivaPrevistaEm)
            VALUES ({memoria}, @vida, {dono}, N'Memória vencida', N'Vencida', 2, DATEADD(day, -2, @agora), DATEADD(day, -1, @agora));

            INSERT armazenamento.CiclosArmazenamento (UsuarioId, IdentificadorCiclo, InicioCiclo, FimCiclo,
                CotaPlanoBytes, EspacoUtilizadoBytes)
            VALUES ({dono}, 'expurgo-teste', DATEADD(day, -1, @agora), DATEADD(day, 1, @agora), 1000, 30);

            INSERT armazenamento.Arquivos (ArquivoId, UsuarioProprietarioId, NomeOriginal, NomeArmazenado,
                ContentType, TamanhoBytes, ProvedorArmazenamento, ChaveObjeto, StatusArquivo, StatusVerificacao, CriadoPorUsuarioId)
            SELECT f.Id, {dono}, N'teste.bin', CONVERT(varchar(36), f.Id), 'application/octet-stream', f.Bytes,
                'SQL_SERVER', CONVERT(varchar(36), f.Id), 'ATIVO', 'INDEFINIDO', {dono}
            FROM (VALUES ({exclusivo}, 10), ({compartilhado}, 20)) f(Id, Bytes);

            INSERT armazenamento.ConteudosArquivos (ArquivoId, ChaveNuvem, HashNuvem, PrefixoMidia)
            VALUES ({exclusivo}, {objeto}, CONVERT(binary(32), 0x01), CONVERT(varbinary(16), 0x01));
            INSERT armazenamento.ConteudosArquivos (ArquivoId, Conteudo) VALUES ({compartilhado}, 0x01);

            INSERT armazenamento.VinculosArquivos (ArquivoId, VidaId, TipoRegistro, RegistroId, Finalidade, VinculadoPorUsuarioId)
            VALUES ({exclusivo}, @vida, 'HISTORIA', {vencida}, 'ANEXO', {dono}),
                   ({compartilhado}, @vida, 'HISTORIA', {vencida}, 'ANEXO', {dono}),
                   ({compartilhado}, @vida, 'HISTORIA', {recuperavel}, 'ANEXO', {dono});

            """);

        var expurgo = new ExpurgoConteudos(db);
        await expurgo.ProcessarAsync(default);
        await expurgo.ProcessarAsync(default);

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            IF EXISTS (SELECT 1 FROM vidas.Historias WHERE HistoriaId = {vencida})
                OR EXISTS (SELECT 1 FROM memorias.Memorias WHERE MemoriaId = {memoria})
                THROW 51901, N'Conteúdo vencido não expurgado.', 1;
            IF NOT EXISTS (SELECT 1 FROM vidas.Historias WHERE HistoriaId = {recuperavel})
                OR NOT EXISTS (SELECT 1 FROM armazenamento.ConteudosArquivos WHERE ArquivoId = {compartilhado})
                THROW 51902, N'Conteúdo recuperável ou arquivo compartilhado removido.', 1;
            IF EXISTS (SELECT 1 FROM armazenamento.ConteudosArquivos WHERE ArquivoId = {exclusivo})
                OR NOT EXISTS (SELECT 1 FROM armazenamento.ExclusoesNuvem WHERE ChaveNuvem = {objeto})
                THROW 51903, N'Arquivo exclusivo não encaminhado para exclusão.', 1;
            IF NOT EXISTS (SELECT 1 FROM armazenamento.CiclosArmazenamento WHERE UsuarioId = {dono} AND EspacoUtilizadoBytes = 20)
                OR (SELECT COUNT(*) FROM armazenamento.MovimentacoesEspaco WHERE ArquivoId = {exclusivo} AND TipoMovimentacao = 'EXPURGO') <> 1
                THROW 51904, N'Cota ou extrato incorreto após expurgos repetidos.', 1;
            """);
        await transacao.RollbackAsync();
    }
}

[CollectionDefinition("Armazenamento SQL exclusivo", DisableParallelization = true)]
public sealed class ArmazenamentoSqlCollection { }
