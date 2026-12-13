-- Execute após implantar a API que executa as operações diretamente.
SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    DROP PROCEDURE IF EXISTS armazenamento.usp_ProcessarAlertasCota;
    DROP PROCEDURE IF EXISTS vidas.usp_ExpurgarConteudosLixeira;
    DROP PROCEDURE IF EXISTS vidas.usp_ExpurgarVida;
    DROP PROCEDURE IF EXISTS ia.usp_ReservarCreditos;
    DROP PROCEDURE IF EXISTS ia.usp_FinalizarCreditosConversa;
    DROP PROCEDURE IF EXISTS notificacoes.usp_AlterarPreferenciasCanal;
    DROP PROCEDURE IF EXISTS admin.GerirAcessoAdministrativo;
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
