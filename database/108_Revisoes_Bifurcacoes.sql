SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'vidas.Bifurcacoes', N'U') IS NULL OR OBJECT_ID(N'vidas.AlternativasBifurcacao', N'U') IS NULL
    THROW 51002, N'Aplique primeiro o script de bifurcações e missões reais.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF COL_LENGTH(N'vidas.Bifurcacoes', N'VersaoRegistro') IS NULL
        ALTER TABLE vidas.Bifurcacoes ADD VersaoRegistro rowversion;
    IF COL_LENGTH(N'vidas.AlternativasBifurcacao', N'VersaoRegistro') IS NULL
        ALTER TABLE vidas.AlternativasBifurcacao ADD VersaoRegistro rowversion;

    IF OBJECT_ID(N'vidas.RevisoesBifurcacao', N'U') IS NULL
    BEGIN
        CREATE TABLE vidas.RevisoesBifurcacao
        (
            RevisaoId bigint IDENTITY NOT NULL CONSTRAINT PK_RevisoesBifurcacao PRIMARY KEY,
            BifurcacaoId uniqueidentifier NOT NULL,
            Titulo nvarchar(200) NOT NULL,
            Decisao nvarchar(4000) NOT NULL,
            AlteradaEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            CONSTRAINT FK_RevisoesBifurcacao_Bifurcacao FOREIGN KEY (BifurcacaoId)
                REFERENCES vidas.Bifurcacoes(BifurcacaoId) ON DELETE CASCADE
        );
        CREATE INDEX IX_RevisoesBifurcacao_Historico ON vidas.RevisoesBifurcacao(BifurcacaoId, RevisaoId DESC);
    END;
    IF OBJECT_ID(N'vidas.RevisoesAlternativa', N'U') IS NULL
    BEGIN
        CREATE TABLE vidas.RevisoesAlternativa
        (
            RevisaoId bigint IDENTITY NOT NULL CONSTRAINT PK_RevisoesAlternativa PRIMARY KEY,
            AlternativaId uniqueidentifier NOT NULL,
            Titulo nvarchar(200) NOT NULL,
            Consequencia nvarchar(4000) NOT NULL,
            Classificacao tinyint NOT NULL,
            AlteradaEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            CONSTRAINT FK_RevisoesAlternativa_Alternativa FOREIGN KEY (AlternativaId)
                REFERENCES vidas.AlternativasBifurcacao(AlternativaId) ON DELETE CASCADE
        );
        CREATE INDEX IX_RevisoesAlternativa_Historico ON vidas.RevisoesAlternativa(AlternativaId, RevisaoId DESC);
    END;
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
