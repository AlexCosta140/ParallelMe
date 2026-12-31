SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
BEGIN TRY
    BEGIN TRANSACTION;
    IF NOT EXISTS (SELECT 1 FROM pagamentos.Provedores WITH (UPDLOCK,HOLDLOCK) WHERE Codigo = 'FAKE' AND Ambiente = 'TESTE')
        INSERT pagamentos.Provedores (Codigo, Nome, Ambiente, Ativo, DisponivelParaNovasTransacoes)
        VALUES ('FAKE', N'Simulador de pagamentos ParallelMe', 'TESTE', 1, 1);
    IF OBJECT_ID(N'pagamentos.ReferenciasSimuladas', N'SO') IS NULL
        CREATE SEQUENCE pagamentos.ReferenciasSimuladas AS bigint START WITH 1 INCREMENT BY 1;
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
