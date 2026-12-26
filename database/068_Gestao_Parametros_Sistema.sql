SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'admin.PermissaoAtiva', N'IF') IS NULL
    THROW 51002, N'Execute o script 047 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF COL_LENGTH(N'admin.ParametrosSistema', N'VersaoRegistro') IS NULL
        ALTER TABLE admin.ParametrosSistema ADD VersaoRegistro rowversion NOT NULL;

    INSERT admin.Permissoes (Codigo, Nome, Modulo, Descricao)
    SELECT p.Codigo, p.Nome, 'SISTEMA', p.Descricao
    FROM (VALUES
        ('SISTEMA.CONSULTAR_PARAMETROS', N'Consultar parâmetros do sistema', N'Consultar valores dos parâmetros administrativos.'),
        ('SISTEMA.GERIR_PARAMETROS', N'Gerir parâmetros do sistema', N'Alterar os valores dos parâmetros administrativos editáveis.')
    ) p(Codigo, Nome, Descricao)
    WHERE NOT EXISTS (SELECT 1 FROM admin.Permissoes atual WITH (UPDLOCK,HOLDLOCK) WHERE atual.Codigo = p.Codigo);

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
