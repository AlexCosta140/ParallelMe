SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'ia.MemoriasUtilizadasMensagem', N'U') IS NULL
    OR OBJECT_ID(N'ia.MemoriasExcluidasConversa', N'U') IS NULL
    THROW 51002, N'Execute o script 023 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF COL_LENGTH(N'ia.MemoriasUtilizadasMensagem', N'VisibilidadeUtilizada') IS NULL
        ALTER TABLE ia.MemoriasUtilizadasMensagem ADD VisibilidadeUtilizada tinyint NULL;

    IF OBJECT_ID(N'ia.CK_MemoriasUtilizadasMensagem_Visibilidade', N'C') IS NULL
        EXEC(N'ALTER TABLE ia.MemoriasUtilizadasMensagem WITH CHECK
            ADD CONSTRAINT CK_MemoriasUtilizadasMensagem_Visibilidade
            CHECK (VisibilidadeUtilizada IN (1, 2))');

    -- Um vínculo com a versão histórica da própria memória permite recuperar a visibilidade original.
    -- Nos outros casos, a visibilidade histórica continua desconhecida.
    EXEC(N'UPDATE u SET VisibilidadeUtilizada = h.Visibilidade
        FROM ia.MemoriasUtilizadasMensagem u
        JOIN memorias.MemoriaHistorico h ON h.MemoriaHistoricoId = u.MemoriaHistoricoId
            AND h.MemoriaId = u.MemoriaId
            AND (u.VersaoMemoriaUtilizada IS NULL OR u.VersaoMemoriaUtilizada = h.Versao)
        WHERE u.VisibilidadeUtilizada IS NULL');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
