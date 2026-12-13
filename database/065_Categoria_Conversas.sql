SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF COL_LENGTH(N'ia.Conversas', N'CategoriaHistoriaId') IS NULL
        ALTER TABLE ia.Conversas ADD CategoriaHistoriaId uniqueidentifier NULL
            CONSTRAINT FK_Conversas_CategoriaHistoria REFERENCES vidas.CategoriasHistoria(CategoriaHistoriaId);
    IF COL_LENGTH(N'ia.ConversaCompartilhamentos', N'CategoriaSnapshotId') IS NULL
        ALTER TABLE ia.ConversaCompartilhamentos ADD CategoriaSnapshotId uniqueidentifier NULL
            CONSTRAINT FK_ConversaCompartilhamentos_CategoriaSnapshot REFERENCES vidas.CategoriasHistoria(CategoriaHistoriaId);
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
