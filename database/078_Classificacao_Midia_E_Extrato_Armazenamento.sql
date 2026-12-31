SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'db_a0c00f_parallelme')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'armazenamento.ConteudosArquivos', N'U') IS NULL
    THROW 51002, N'Execute o script 061 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    EXEC(N'CREATE OR ALTER FUNCTION armazenamento.ClassificarMidia (@Prefixo varbinary(16))
    RETURNS TABLE AS RETURN
    (
        SELECT CONVERT(varchar(150), CASE
            WHEN SUBSTRING(@Prefixo, 1, 8) = 0x89504E470D0A1A0A AND SUBSTRING(@Prefixo, 13, 4) = 0x49484452 THEN ''image/png''
            WHEN SUBSTRING(@Prefixo, 1, 3) = 0xFFD8FF THEN ''image/jpeg''
            WHEN SUBSTRING(@Prefixo, 1, 6) IN (0x474946383761, 0x474946383961) THEN ''image/gif''
            WHEN SUBSTRING(@Prefixo, 1, 4) = 0x52494646 AND SUBSTRING(@Prefixo, 9, 4) = 0x57454250
                AND SUBSTRING(@Prefixo, 13, 4) IN (0x56503820, 0x5650384C, 0x56503858) THEN ''image/webp''
            WHEN SUBSTRING(@Prefixo, 1, 4) = 0x52494646 AND SUBSTRING(@Prefixo, 9, 4) = 0x57415645 THEN ''audio/wav''
            WHEN SUBSTRING(@Prefixo, 1, 3) = 0x494433 THEN ''audio/mpeg''
            WHEN SUBSTRING(@Prefixo, 5, 4) = 0x66747970 AND SUBSTRING(@Prefixo, 9, 4) = 0x4D344120 THEN ''audio/mp4''
            WHEN SUBSTRING(@Prefixo, 5, 4) = 0x66747970
                AND SUBSTRING(@Prefixo, 9, 4) IN (0x69736F6D, 0x6D703431, 0x6D703432, 0x61766331) THEN ''video/mp4''
            WHEN SUBSTRING(@Prefixo, 1, 5) = 0x255044462D THEN ''application/pdf''
            ELSE ''application/octet-stream''
        END) AS TipoMime
    );');

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'armazenamento.CiclosArmazenamento')
        AND name = N'IX_CiclosArmazenamento_Usuario_Inicio')
        CREATE INDEX IX_CiclosArmazenamento_Usuario_Inicio
            ON armazenamento.CiclosArmazenamento (UsuarioId, InicioCiclo DESC, CicloArmazenamentoId DESC);

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
