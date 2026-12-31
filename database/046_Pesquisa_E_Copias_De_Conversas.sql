SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'ia.ConversaCompartilhamentos', N'U') IS NULL
    THROW 51002, N'Execute o script 007 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF COL_LENGTH(N'ia.ConversaCompartilhamentos', N'TituloSnapshot') IS NULL
        ALTER TABLE ia.ConversaCompartilhamentos ADD TituloSnapshot nvarchar(200) NULL;

    IF OBJECT_ID(N'ia.CK_ConversaCompartilhamentos_TituloSnapshot', N'C') IS NULL
        EXEC(N'ALTER TABLE ia.ConversaCompartilhamentos WITH CHECK
            ADD CONSTRAINT CK_ConversaCompartilhamentos_TituloSnapshot
            CHECK (TipoCompartilhamento = 2 OR TituloSnapshot IS NULL)');

    -- Chamadores também devem verificar elegibilidade da conta e participação ativa na vida.
    EXEC(N'CREATE OR ALTER FUNCTION ia.ConversasAcessiveis(@UsuarioId uniqueidentifier, @VidaId uniqueidentifier)
    RETURNS TABLE AS RETURN
    (
        SELECT c.ConversaId, CAST(NULL AS uniqueidentifier) AS CompartilhamentoId,
               c.Titulo, c.IniciadaPorUsuarioId, CAST(0 AS tinyint) AS Modo,
               c.StatusConversa, c.DataUltimaAtividade AS DataReferencia
        FROM ia.Conversas c
        WHERE c.VidaId = @VidaId AND c.IniciadaPorUsuarioId = @UsuarioId AND c.StatusConversa IN (1,2)

        UNION ALL

        SELECT c.ConversaId, s.CompartilhamentoId,
               CASE WHEN s.TipoCompartilhamento = 2
                    THEN COALESCE(s.TituloSnapshot, N''Cópia de conversa'') ELSE c.Titulo END,
               c.IniciadaPorUsuarioId, s.TipoCompartilhamento,
               c.StatusConversa,
               CASE WHEN s.TipoCompartilhamento = 2 THEN s.DataCompartilhamento ELSE c.DataUltimaAtividade END
        FROM ia.Conversas c
        JOIN ia.ConversaCompartilhamentos s ON s.ConversaId = c.ConversaId
        WHERE c.VidaId = @VidaId AND c.StatusConversa IN (1,2) AND s.StatusCompartilhamento = 1
            AND (s.CompartilhadoPorUsuarioId = @UsuarioId OR s.EscopoCompartilhamento = 1
                OR EXISTS (SELECT 1 FROM ia.ConversaCompartilhamentoDestinatarios d
                    WHERE d.CompartilhamentoId = s.CompartilhamentoId
                      AND d.UsuarioDestinatarioId = @UsuarioId AND d.DataRemocao IS NULL))
    );');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
