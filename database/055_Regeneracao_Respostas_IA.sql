SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF NOT EXISTS (
    SELECT 1 FROM sys.parameters WHERE object_id = OBJECT_ID(N'ia.usp_FinalizarCreditosConversa')
        AND name = N'@Interrompido'
)
    THROW 51002, N'Execute o script 054 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF COL_LENGTH(N'ia.Mensagens', N'RespostaOriginalId') IS NULL
        ALTER TABLE ia.Mensagens ADD RespostaOriginalId uniqueidentifier NULL;

    IF COL_LENGTH(N'ia.ConversaCompartilhamentoMensagens', N'RespostaOriginalId') IS NULL
        ALTER TABLE ia.ConversaCompartilhamentoMensagens ADD RespostaOriginalId uniqueidentifier NULL;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
