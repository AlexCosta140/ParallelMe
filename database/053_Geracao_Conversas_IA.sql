SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ANSI_NULLS ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET QUOTED_IDENTIFIER ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET ARITHABORT ON;
SET NUMERIC_ROUNDABORT OFF;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'ia.Consumo', N'U') IS NULL
    OR COL_LENGTH(N'ia.MemoriasUtilizadasMensagem', N'VisibilidadeUtilizada') IS NULL
    THROW 51002, N'Execute os scripts 049 e 052 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'ia.Mensagens')
        AND name = N'UX_Mensagens_Resposta_EmProcessamento')
        CREATE UNIQUE INDEX UX_Mensagens_Resposta_EmProcessamento ON ia.Mensagens (ConversaId)
            INCLUDE (CodigoOperacao, DataInicioProcessamento) WHERE Papel = 3 AND StatusMensagem = 2;

    -- Contabiliza apenas uma vez e conserva o débito registrado na reserva bem-sucedida.

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
