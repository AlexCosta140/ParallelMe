SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF COL_LENGTH(N'admin.ParametrosSistema', N'VersaoRegistro') IS NULL
    THROW 51002, N'Execute o script 068 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    INSERT admin.Permissoes (Codigo, Nome, Modulo, Descricao)
    SELECT 'SEGURANCA.GERIR_PARAMETROS_OPERACIONAIS', N'Gerir parâmetros de confirmação e recuperação',
        'SEGURANCA', N'Autoriza alterações e restaurações nas regras de confirmação de e-mail e recuperação de senha.'
    WHERE NOT EXISTS (SELECT 1 FROM admin.Permissoes WITH (UPDLOCK,HOLDLOCK)
        WHERE Codigo = 'SEGURANCA.GERIR_PARAMETROS_OPERACIONAIS');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
