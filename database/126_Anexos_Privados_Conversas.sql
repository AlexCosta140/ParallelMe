SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF OBJECT_ID(N'ia.AnexosMensagem', N'U') IS NULL
        CREATE TABLE ia.AnexosMensagem (
            MensagemId uniqueidentifier NOT NULL CONSTRAINT PK_AnexosMensagem PRIMARY KEY,
            ArquivoId uniqueidentifier NOT NULL CONSTRAINT UQ_AnexosMensagem_Arquivo UNIQUE,
            CONSTRAINT FK_AnexosMensagem_Mensagem FOREIGN KEY (MensagemId)
                REFERENCES ia.Mensagens(MensagemId) ON DELETE CASCADE,
            CONSTRAINT FK_AnexosMensagem_Arquivo FOREIGN KEY (ArquivoId)
                REFERENCES armazenamento.Arquivos(ArquivoId)
        );
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
