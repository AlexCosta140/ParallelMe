SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'db_a0c00f_parallelme')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'privacidade.DesidentificacoesConta', N'U') IS NULL
    THROW 51002, N'Execute o script 082 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'armazenamento.ExclusoesNuvem', N'U') IS NULL
        CREATE TABLE armazenamento.ExclusoesNuvem
        (
            ChaveNuvem uniqueidentifier NOT NULL CONSTRAINT PK_ExclusoesNuvem PRIMARY KEY,
            EnfileiradaEm datetime2(3) NOT NULL CONSTRAINT DF_ExclusoesNuvem_Data DEFAULT SYSUTCDATETIME()
        );

    IF COL_LENGTH(N'armazenamento.ConteudosArquivos', N'ChaveNuvem') IS NULL
    BEGIN
        ALTER TABLE armazenamento.ConteudosArquivos ALTER COLUMN Conteudo varbinary(max) NULL;
        ALTER TABLE armazenamento.ConteudosArquivos ADD ChaveNuvem uniqueidentifier NULL, HashNuvem binary(32) NULL,
            PrefixoMidia varbinary(16) NULL;
        EXEC(N'ALTER TABLE armazenamento.ConteudosArquivos ADD CONSTRAINT CK_ConteudosArquivos_Origem
            CHECK (Conteudo IS NOT NULL OR (ChaveNuvem IS NOT NULL AND HashNuvem IS NOT NULL AND PrefixoMidia IS NOT NULL))');
    END;

    IF COL_LENGTH(N'suporte.ConteudosAnexosChamado', N'ChaveNuvem') IS NULL
    BEGIN
        ALTER TABLE suporte.ConteudosAnexosChamado ALTER COLUMN Conteudo varbinary(max) NULL;
        ALTER TABLE suporte.ConteudosAnexosChamado ADD ChaveNuvem uniqueidentifier NULL, HashNuvem binary(32) NULL;
        EXEC(N'ALTER TABLE suporte.ConteudosAnexosChamado ADD CONSTRAINT CK_ConteudosAnexosChamado_Origem
            CHECK (Conteudo IS NOT NULL OR (ChaveNuvem IS NOT NULL AND HashNuvem IS NOT NULL))');
    END;

    IF COL_LENGTH(N'usuarios.FotosPerfil', N'ChaveNuvem') IS NULL
    BEGIN
        ALTER TABLE usuarios.FotosPerfil ALTER COLUMN Conteudo varbinary(max) NULL;
        ALTER TABLE usuarios.FotosPerfil ADD ChaveNuvem uniqueidentifier NULL, HashNuvem binary(32) NULL;
        EXEC(N'ALTER TABLE usuarios.FotosPerfil ADD CONSTRAINT CK_FotosPerfil_Origem
            CHECK (Conteudo IS NOT NULL OR (ChaveNuvem IS NOT NULL AND HashNuvem IS NOT NULL))');
    END;

    EXEC(N'CREATE OR ALTER TRIGGER armazenamento.TR_ConteudosArquivos_ExclusaoNuvem
    ON armazenamento.ConteudosArquivos AFTER DELETE, UPDATE AS
    BEGIN
        SET NOCOUNT ON;
        INSERT armazenamento.ExclusoesNuvem (ChaveNuvem)
        SELECT d.ChaveNuvem FROM deleted d
        WHERE d.ChaveNuvem IS NOT NULL AND NOT EXISTS (SELECT 1 FROM inserted i
            WHERE i.ArquivoId = d.ArquivoId AND i.ChaveNuvem = d.ChaveNuvem);
    END;');

    EXEC(N'CREATE OR ALTER TRIGGER suporte.TR_ConteudosAnexosChamado_ExclusaoNuvem
    ON suporte.ConteudosAnexosChamado AFTER DELETE, UPDATE AS
    BEGIN
        SET NOCOUNT ON;
        INSERT armazenamento.ExclusoesNuvem (ChaveNuvem)
        SELECT d.ChaveNuvem FROM deleted d
        WHERE d.ChaveNuvem IS NOT NULL AND NOT EXISTS (SELECT 1 FROM inserted i
            WHERE i.AnexoChamadoId = d.AnexoChamadoId AND i.ChaveNuvem = d.ChaveNuvem);
    END;');

    EXEC(N'CREATE OR ALTER TRIGGER usuarios.TR_FotosPerfil_ExclusaoNuvem
    ON usuarios.FotosPerfil AFTER DELETE, UPDATE AS
    BEGIN
        SET NOCOUNT ON;
        INSERT armazenamento.ExclusoesNuvem (ChaveNuvem)
        SELECT d.ChaveNuvem FROM deleted d
        WHERE d.ChaveNuvem IS NOT NULL AND NOT EXISTS (SELECT 1 FROM inserted i
            WHERE i.UsuarioId = d.UsuarioId AND i.ChaveNuvem = d.ChaveNuvem);
    END;');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
