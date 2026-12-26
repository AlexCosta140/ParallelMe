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

    INSERT admin.Permissoes (Codigo, Nome, Modulo, Descricao)
    SELECT v.Codigo, v.Nome, 'SISTEMA', v.Descricao
    FROM (VALUES
        ('SISTEMA.GERIR_PERFIS', N'Gerir perfis de acesso', N'Criar e alterar perfis personalizados e suas permissões.'),
        ('SISTEMA.GERIR_ADMINISTRADORES', N'Gerir administradores', N'Conceder e revogar acesso administrativo e alterar seus perfis.')
    ) v(Codigo, Nome, Descricao)
    WHERE NOT EXISTS (SELECT 1 FROM admin.Permissoes p WITH (UPDLOCK,HOLDLOCK) WHERE p.Codigo = v.Codigo);


    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
