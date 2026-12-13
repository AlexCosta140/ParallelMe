-- Executar no banco do ParallelMe após o script 006.
-- A classificação de registros anteriores permanece desconhecida até revisão.
SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe antes de executar.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'memorias.Memorias', N'U') IS NULL OR OBJECT_ID(N'memorias.MemoriaHistorico', N'U') IS NULL
    THROW 51002, N'As tabelas de memórias do script 006 são obrigatórias.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF COL_LENGTH(N'memorias.Memorias', N'Classificacao') IS NULL
        ALTER TABLE memorias.Memorias ADD Classificacao tinyint NULL;

    IF COL_LENGTH(N'memorias.MemoriaHistorico', N'Classificacao') IS NULL
        ALTER TABLE memorias.MemoriaHistorico ADD Classificacao tinyint NULL;

    IF COL_LENGTH(N'memorias.Memorias', N'VersaoRegistro') IS NULL
        ALTER TABLE memorias.Memorias ADD VersaoRegistro rowversion NOT NULL;

    -- 1 fato informado, 2 decisão simulada, 3 consequência hipotética,
    -- 4 possibilidade estimada, 5 acontecimento fictício.
    IF OBJECT_ID(N'memorias.CK_Memorias_Classificacao', N'C') IS NULL
        EXEC(N'ALTER TABLE memorias.Memorias WITH CHECK
            ADD CONSTRAINT CK_Memorias_Classificacao CHECK (Classificacao BETWEEN 1 AND 5)');

    IF OBJECT_ID(N'memorias.CK_MemoriaHistorico_Classificacao', N'C') IS NULL
        EXEC(N'ALTER TABLE memorias.MemoriaHistorico WITH CHECK
            ADD CONSTRAINT CK_MemoriaHistorico_Classificacao CHECK (Classificacao BETWEEN 1 AND 5)');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
