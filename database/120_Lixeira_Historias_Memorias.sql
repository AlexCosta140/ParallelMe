SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev',N'ParallelMe_Test',N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
BEGIN TRY
    BEGIN TRANSACTION;
    EXEC(N'CREATE OR ALTER VIEW vidas.ConteudosLixeira AS
        SELECT VidaId, CriadoPorUsuarioId AS UsuarioId, HistoriaId AS ConteudoId, ''historia'' AS Tipo,
            Titulo, DataExclusao, ExclusaoDefinitivaPrevistaEm AS RecuperavelAte, VersaoRegistro
        FROM vidas.Historias
        WHERE StatusHistoria = 2 AND DataExclusao IS NOT NULL AND ExclusaoDefinitivaPrevistaEm IS NOT NULL
        UNION ALL
        SELECT VidaId, CriadoPorUsuarioId, MemoriaId, ''memoria'', Titulo, DataExclusao,
            ExclusaoDefinitivaPrevistaEm, VersaoRegistro
        FROM memorias.Memorias
        WHERE StatusMemoria = 2 AND DataExclusao IS NOT NULL AND ExclusaoDefinitivaPrevistaEm IS NOT NULL;');
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
