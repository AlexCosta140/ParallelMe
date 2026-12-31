using Microsoft.EntityFrameworkCore;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Vidas;

public sealed class ExpurgoConteudos(ParallelMeDbContext db)
{
    public async Task ProcessarAsync(CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is not null)
        {
            await ProcessarLoteAsync(ct);
            return;
        }

        await using var transacao = await db.Database.BeginTransactionAsync(ct);
        await ProcessarLoteAsync(ct);
        await transacao.CommitAsync(ct);
    }
    private Task ProcessarLoteAsync(CancellationToken ct) =>
        db.Database.ExecuteSqlRawAsync("""
            SET NOCOUNT ON;
            SET XACT_ABORT ON;

            IF @@TRANCOUNT = 0
                THROW 51003, N'Execute o expurgo dentro de uma transação.', 1;

            DECLARE @bloqueio int;
            EXEC @bloqueio = sys.sp_getapplock @Resource = N'vidas:expurgo-conteudos',
                @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = 0;
            IF @bloqueio = -1 RETURN;
            IF @bloqueio < 0 THROW 51004, N'Não foi possível bloquear o expurgo de conteúdos.', 1;

            DECLARE @agora datetime2(3) = SYSUTCDATETIME();
            DECLARE @historias TABLE (Id uniqueidentifier PRIMARY KEY, VidaId uniqueidentifier NOT NULL);
            DECLARE @memorias TABLE (Id uniqueidentifier PRIMARY KEY, VidaId uniqueidentifier NOT NULL);

            INSERT @historias
            SELECT TOP (50) HistoriaId, VidaId
            FROM vidas.Historias WITH (UPDLOCK)
            WHERE StatusHistoria = 2 AND DataExclusao IS NOT NULL AND ExclusaoDefinitivaPrevistaEm <= @agora
            ORDER BY ExclusaoDefinitivaPrevistaEm, HistoriaId;

            INSERT @memorias
            SELECT TOP (50) MemoriaId, VidaId
            FROM memorias.Memorias WITH (UPDLOCK)
            WHERE StatusMemoria = 2 AND DataExclusao IS NOT NULL AND ExclusaoDefinitivaPrevistaEm <= @agora
            ORDER BY ExclusaoDefinitivaPrevistaEm, MemoriaId;

            IF NOT EXISTS (SELECT 1 FROM @historias) AND NOT EXISTS (SELECT 1 FROM @memorias) RETURN;

            DECLARE @arquivosVinculados TABLE (Id uniqueidentifier NOT NULL, DataDesvinculo datetime2(3) NULL);
            DELETE v
            OUTPUT deleted.ArquivoId, deleted.DataDesvinculo INTO @arquivosVinculados
            FROM armazenamento.VinculosArquivos v
            JOIN @historias h ON h.Id = v.RegistroId AND h.VidaId = v.VidaId
            WHERE v.TipoRegistro = 'HISTORIA';

            DELETE v
            OUTPUT deleted.ArquivoId, deleted.DataDesvinculo INTO @arquivosVinculados
            FROM armazenamento.VinculosArquivos v
            JOIN @memorias m ON m.Id = v.RegistroId AND m.VidaId = v.VidaId
            WHERE v.TipoRegistro = 'MEMORIA';

            DECLARE @arquivosExpurgados TABLE (
                Id uniqueidentifier PRIMARY KEY, Titular uniqueidentifier NOT NULL, Bytes bigint NOT NULL, Cobrado bit NOT NULL
            );
            INSERT @arquivosExpurgados
            SELECT a.ArquivoId, a.UsuarioProprietarioId, a.TamanhoBytes,
                CONVERT(bit, CASE WHEN a.StatusArquivo IN ('ATIVO', 'NA_LIXEIRA') THEN 1 ELSE 0 END)
            FROM armazenamento.Arquivos a WITH (UPDLOCK)
            WHERE a.ArquivoId IN (SELECT Id FROM @arquivosVinculados WHERE DataDesvinculo IS NULL)
                AND a.StatusArquivo IN ('ATIVO', 'NA_LIXEIRA', 'FALHA')
                AND a.ProvedorArmazenamento = 'SQL_SERVER'
                AND NOT EXISTS (
                    SELECT 1 FROM armazenamento.VinculosArquivos v WITH (UPDLOCK, HOLDLOCK)
                    WHERE v.ArquivoId = a.ArquivoId AND v.DataDesvinculo IS NULL
                );

            -- O gatilho de ConteudosArquivos enfileira os objetos externos para remoção.
            DELETE c FROM armazenamento.ConteudosArquivos c JOIN @arquivosExpurgados a ON a.Id = c.ArquivoId;

            UPDATE a SET StatusArquivo = 'EXCLUIDO', DataExclusaoDefinitiva = @agora,
                NomeOriginal = N'Arquivo excluído', NomeArmazenado = CONVERT(varchar(36), a.ArquivoId),
                Extensao = NULL, HashConteudo = NULL, Container = NULL,
                ChaveObjeto = CONCAT('expurgado/', CONVERT(varchar(36), a.ArquivoId)), ContentType = 'application/octet-stream'
            FROM armazenamento.Arquivos a JOIN @arquivosExpurgados x ON x.Id = a.ArquivoId;

            UPDATE l SET StatusItem = 'EXCLUIDO_DEFINITIVAMENTE', DataExclusaoDefinitiva = @agora
            FROM armazenamento.Lixeira l JOIN @arquivosExpurgados a ON a.Id = l.ArquivoId
            WHERE l.StatusItem = 'NA_LIXEIRA';

            UPDATE c SET EspacoUtilizadoBytes = CASE WHEN c.EspacoUtilizadoBytes >= x.Bytes
                THEN c.EspacoUtilizadoBytes - x.Bytes ELSE 0 END
            FROM armazenamento.CiclosArmazenamento c
            JOIN (SELECT Titular, SUM(Bytes) AS Bytes FROM @arquivosExpurgados WHERE Cobrado = 1 GROUP BY Titular) x
                ON x.Titular = c.UsuarioId
            WHERE c.StatusCiclo = 'ATIVO' AND c.FimCiclo > @agora;

            INSERT armazenamento.MovimentacoesEspaco (UsuarioId, ArquivoId, TipoMovimentacao, QuantidadeBytes)
            SELECT Titular, Id, 'EXPURGO', Bytes FROM @arquivosExpurgados WHERE Cobrado = 1;

            DELETE FROM vidas.ItensColecaoPrivada WHERE Tipo = 'historia' AND ConteudoId IN (SELECT Id FROM @historias);
            DELETE FROM vidas.ItensColecaoPrivada WHERE Tipo = 'memoria' AND ConteudoId IN (SELECT Id FROM @memorias);
            DELETE FROM ia.MemoriasUtilizadasMensagem WHERE MemoriaId IN (SELECT Id FROM @memorias);
            DELETE FROM ia.MemoriasExcluidasConversa WHERE MemoriaId IN (SELECT Id FROM @memorias);

            DELETE f FROM memorias.SugestaoMemoriaFontes f
            JOIN memorias.SugestoesMemoria s ON s.SugestaoMemoriaId = f.SugestaoMemoriaId
            JOIN @memorias m ON m.Id = s.MemoriaCriadaId;

            DELETE FROM memorias.SugestoesMemoria WHERE MemoriaCriadaId IN (SELECT Id FROM @memorias);
            DELETE FROM memorias.MemoriaHistorico WHERE MemoriaId IN (SELECT Id FROM @memorias);
            DELETE FROM memorias.Memorias WHERE MemoriaId IN (SELECT Id FROM @memorias);
            DELETE FROM vidas.HistoriasHistorico WHERE HistoriaId IN (SELECT Id FROM @historias);
            DELETE FROM vidas.Historias WHERE HistoriaId IN (SELECT Id FROM @historias);
            """, ct);
}
