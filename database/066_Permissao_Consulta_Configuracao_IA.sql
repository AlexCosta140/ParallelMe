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

    IF NOT EXISTS (SELECT 1 FROM admin.Permissoes WITH (UPDLOCK,HOLDLOCK)
        WHERE Codigo = 'IA.CONSULTAR_CONFIGURACOES')
        INSERT admin.Permissoes (Codigo, Nome, Modulo, Descricao)
        VALUES ('IA.CONSULTAR_CONFIGURACOES', N'Consultar configurações de IA', 'IA',
            N'Consultar modelos e parâmetros operacionais por plano e função.');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
