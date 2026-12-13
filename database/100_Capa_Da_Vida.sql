SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'vidas.CapasVida', N'U') IS NULL
    BEGIN
        CREATE TABLE vidas.CapasVida
        (
            VidaId uniqueidentifier NOT NULL CONSTRAINT PK_CapasVida PRIMARY KEY,
            HistoriaId uniqueidentifier NOT NULL,
            ArquivoId uniqueidentifier NOT NULL,
            CONSTRAINT FK_CapasVida_Vida FOREIGN KEY (VidaId) REFERENCES vidas.Vidas (VidaId),
            CONSTRAINT FK_CapasVida_Historia FOREIGN KEY (HistoriaId) REFERENCES vidas.Historias (HistoriaId) ON DELETE CASCADE,
            CONSTRAINT FK_CapasVida_Arquivo FOREIGN KEY (ArquivoId) REFERENCES armazenamento.Arquivos (ArquivoId) ON DELETE CASCADE
        );
        CREATE INDEX IX_CapasVida_Historia ON vidas.CapasVida (HistoriaId);
        CREATE INDEX IX_CapasVida_Arquivo ON vidas.CapasVida (ArquivoId);
    END;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
