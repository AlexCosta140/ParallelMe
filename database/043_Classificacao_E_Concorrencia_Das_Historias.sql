-- Executar no banco do ParallelMe após o script 005.
-- A classificação de registros anteriores permanece desconhecida até revisão.
SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe antes de executar.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'vidas.Historias', N'U') IS NULL OR OBJECT_ID(N'vidas.HistoriasHistorico', N'U') IS NULL
    THROW 51002, N'As tabelas de histórias do script 005 são obrigatórias.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF COL_LENGTH(N'vidas.Historias', N'Classificacao') IS NULL
        ALTER TABLE vidas.Historias ADD Classificacao tinyint NULL;

    IF COL_LENGTH(N'vidas.HistoriasHistorico', N'Classificacao') IS NULL
        ALTER TABLE vidas.HistoriasHistorico ADD Classificacao tinyint NULL;

    IF COL_LENGTH(N'vidas.Historias', N'VersaoRegistro') IS NULL
        ALTER TABLE vidas.Historias ADD VersaoRegistro rowversion NOT NULL;

    -- 1 fato informado, 2 decisão simulada, 3 consequência hipotética,
    -- 4 possibilidade estimada, 5 acontecimento fictício.
    IF OBJECT_ID(N'vidas.CK_Historias_Classificacao', N'C') IS NULL
        EXEC(N'ALTER TABLE vidas.Historias WITH CHECK
            ADD CONSTRAINT CK_Historias_Classificacao CHECK (Classificacao BETWEEN 1 AND 5)');

    IF OBJECT_ID(N'vidas.CK_HistoriasHistorico_Classificacao', N'C') IS NULL
        EXEC(N'ALTER TABLE vidas.HistoriasHistorico WITH CHECK
            ADD CONSTRAINT CK_HistoriasHistorico_Classificacao CHECK (Classificacao BETWEEN 1 AND 5)');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
