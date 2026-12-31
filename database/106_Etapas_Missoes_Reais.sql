SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'db_a0c00f_parallelme')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'usuarios.MissoesReais', N'U') IS NULL
    THROW 51002, N'Aplique primeiro o script de missões reais.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'usuarios.EtapasMissao', N'U') IS NULL
    BEGIN
        CREATE TABLE usuarios.EtapasMissao
        (
            EtapaId uniqueidentifier NOT NULL CONSTRAINT PK_EtapasMissao PRIMARY KEY,
            MissaoId uniqueidentifier NOT NULL,
            Titulo nvarchar(200) NOT NULL,
            Ordem int NOT NULL,
            Prazo date NULL,
            CriadaEm datetime2(3) NOT NULL CONSTRAINT DF_EtapasMissao_Criada DEFAULT SYSUTCDATETIME(),
            ConcluidaEm datetime2(3) NULL,
            VersaoRegistro rowversion NOT NULL,
            CONSTRAINT FK_EtapasMissao_Missao FOREIGN KEY (MissaoId)
                REFERENCES usuarios.MissoesReais(MissaoId) ON DELETE CASCADE,
            CONSTRAINT CK_EtapasMissao_Titulo CHECK (LEN(TRIM(Titulo)) > 0),
            CONSTRAINT CK_EtapasMissao_Ordem CHECK (Ordem BETWEEN 0 AND 10000)
        );
        CREATE INDEX IX_EtapasMissao_Missao_Ordem ON usuarios.EtapasMissao(MissaoId, Ordem, EtapaId);
    END;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
