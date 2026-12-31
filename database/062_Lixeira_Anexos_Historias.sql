SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'armazenamento.ConteudosArquivos', N'U') IS NULL
    THROW 51002, N'Execute o script 061 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF COL_LENGTH(N'armazenamento.Lixeira', N'StatusItem') < 30
    BEGIN
        DROP INDEX IF EXISTS UX_Lixeira_Arquivo_NA_LIXEIRA ON armazenamento.Lixeira;
        DROP INDEX IF EXISTS IX_Lixeira_Usuario_Status_Prazo ON armazenamento.Lixeira;
        ALTER TABLE armazenamento.Lixeira ALTER COLUMN StatusItem varchar(30) NOT NULL;

        CREATE UNIQUE INDEX UX_Lixeira_Arquivo_NA_LIXEIRA ON armazenamento.Lixeira (ArquivoId)
            WHERE StatusItem = 'NA_LIXEIRA';
        CREATE INDEX IX_Lixeira_Usuario_Status_Prazo
            ON armazenamento.Lixeira (UsuarioId, StatusItem, DataLimiteRestauracao);
    END;

    IF NOT EXISTS (SELECT 1 FROM sys.indexes
        WHERE object_id = OBJECT_ID(N'armazenamento.Lixeira') AND name = N'IX_Lixeira_Expurgo_Pendente')
        CREATE INDEX IX_Lixeira_Expurgo_Pendente ON armazenamento.Lixeira (DataLimiteRestauracao, ItemLixeiraId)
            INCLUDE (ArquivoId) WHERE StatusItem = 'NA_LIXEIRA';

    IF NOT EXISTS (SELECT 1 FROM admin.ParametrosSistema WITH (UPDLOCK, HOLDLOCK)
        WHERE Chave = 'ARMAZENAMENTO.LIXEIRA.PRAZO_RECUPERACAO_DIAS')
        INSERT admin.ParametrosSistema (Chave, Nome, Descricao, Valor, TipoValor, Grupo, Editavel, Ativo)
        VALUES ('ARMAZENAMENTO.LIXEIRA.PRAZO_RECUPERACAO_DIAS', N'Prazo de recuperação de anexos',
            N'Dias para restaurar arquivos enviados à lixeira.', N'30', 'INTEIRO', 'ARMAZENAMENTO', 1, 1);

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
