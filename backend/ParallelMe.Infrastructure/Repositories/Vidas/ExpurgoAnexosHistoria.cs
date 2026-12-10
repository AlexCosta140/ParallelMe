using Microsoft.EntityFrameworkCore;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Vidas;

public sealed class ExpurgoAnexosHistoria(ParallelMeDbContext db, TimeProvider? relogio = null)
{
    public sealed record Item(long ItemLixeiraId, Guid ArquivoId, Guid UsuarioProprietarioId);

    private DateTime Agora => (relogio ?? TimeProvider.System).GetUtcNow().UtcDateTime;

    public async Task<IReadOnlyList<Item>> ListarVencidosAsync(CancellationToken ct)
        => await db.Database.SqlQuery<Item>($"""
            SELECT TOP (50) l.ItemLixeiraId, a.ArquivoId, a.UsuarioProprietarioId
            FROM armazenamento.Lixeira l JOIN armazenamento.Arquivos a ON a.ArquivoId = l.ArquivoId
            WHERE l.StatusItem = 'NA_LIXEIRA' AND l.DataLimiteRestauracao <= {Agora}
                AND a.ProvedorArmazenamento = 'SQL_SERVER' AND a.StatusArquivo = 'NA_LIXEIRA'
                AND EXISTS (SELECT 1 FROM armazenamento.VinculosArquivos v WHERE v.ArquivoId = a.ArquivoId
                    AND v.TipoRegistro = 'HISTORIA' AND v.Finalidade = 'ANEXO' AND v.DataDesvinculo IS NULL)
            ORDER BY l.DataLimiteRestauracao, l.ItemLixeiraId
            """).ToListAsync(ct);

    public async Task ExpurgarAsync(Item item, CancellationToken ct)
    {
        var agora = Agora;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @titular uniqueidentifier;
            SELECT @titular = UsuarioId FROM usuarios.Usuarios WITH (UPDLOCK,HOLDLOCK)
            WHERE UsuarioId = {item.UsuarioProprietarioId};
            IF @titular IS NULL RETURN;

            DECLARE @ciclos TABLE (Id bigint PRIMARY KEY);
            INSERT @ciclos
            SELECT CicloArmazenamentoId FROM armazenamento.CiclosArmazenamento WITH (UPDLOCK,HOLDLOCK)
            WHERE UsuarioId = @titular AND StatusCiclo = 'ATIVO' AND FimCiclo > {agora};

            DECLARE @bytes bigint;
            SELECT @bytes = a.TamanhoBytes FROM armazenamento.Arquivos a WITH (UPDLOCK,HOLDLOCK)
            WHERE a.ArquivoId = {item.ArquivoId} AND a.UsuarioProprietarioId = @titular
                AND a.ProvedorArmazenamento = 'SQL_SERVER' AND a.StatusArquivo = 'NA_LIXEIRA'
                AND EXISTS (SELECT 1 FROM armazenamento.Lixeira l WHERE l.ItemLixeiraId = {item.ItemLixeiraId}
                    AND l.ArquivoId = a.ArquivoId AND l.StatusItem = 'NA_LIXEIRA' AND l.DataLimiteRestauracao <= {agora})
                AND EXISTS (SELECT 1 FROM armazenamento.VinculosArquivos v WHERE v.ArquivoId = a.ArquivoId
                    AND v.TipoRegistro = 'HISTORIA' AND v.Finalidade = 'ANEXO' AND v.DataDesvinculo IS NULL)
                AND 1 = (SELECT COUNT(*) FROM armazenamento.VinculosArquivos v
                    WHERE v.ArquivoId = a.ArquivoId AND v.DataDesvinculo IS NULL);
            IF @bytes IS NULL RETURN;

            DELETE FROM armazenamento.ConteudosArquivos WHERE ArquivoId = {item.ArquivoId};

            UPDATE armazenamento.Arquivos SET StatusArquivo = 'EXCLUIDO', DataExclusaoDefinitiva = {agora}
            WHERE ArquivoId = {item.ArquivoId};
            UPDATE armazenamento.Lixeira SET StatusItem = 'EXCLUIDO_DEFINITIVAMENTE', DataExclusaoDefinitiva = {agora}
            WHERE ItemLixeiraId = {item.ItemLixeiraId};
            UPDATE armazenamento.VinculosArquivos SET DataDesvinculo = {agora}
            WHERE ArquivoId = {item.ArquivoId} AND DataDesvinculo IS NULL;

            UPDATE c SET EspacoUtilizadoBytes = CASE WHEN c.EspacoUtilizadoBytes >= @bytes
                THEN c.EspacoUtilizadoBytes - @bytes ELSE 0 END
            FROM armazenamento.CiclosArmazenamento c JOIN @ciclos ids ON ids.Id = c.CicloArmazenamentoId;

            INSERT armazenamento.MovimentacoesEspaco (UsuarioId, ArquivoId, TipoMovimentacao, QuantidadeBytes)
            VALUES (@titular, {item.ArquivoId}, 'EXPURGO', @bytes);
            """, ct);
        await tx.CommitAsync(ct);
    }
}
