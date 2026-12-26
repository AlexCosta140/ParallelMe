SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF OBJECT_ID(N'vidas.OrigensAlternativa', N'U') IS NULL
        CREATE TABLE vidas.OrigensAlternativa (
            VidaId uniqueidentifier NOT NULL CONSTRAINT PK_OrigensAlternativa PRIMARY KEY,
            VidaOrigemId uniqueidentifier NOT NULL,
            AlternativaId uniqueidentifier NOT NULL,
            OperacaoId uniqueidentifier NOT NULL CONSTRAINT UQ_OrigensAlternativa_Operacao UNIQUE,
            CONSTRAINT FK_OrigensAlternativa_Vida FOREIGN KEY (VidaId)
                REFERENCES vidas.Vidas(VidaId) ON DELETE CASCADE,
            CONSTRAINT CK_OrigensAlternativa_Vidas CHECK (VidaOrigemId <> VidaId)
        );
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
