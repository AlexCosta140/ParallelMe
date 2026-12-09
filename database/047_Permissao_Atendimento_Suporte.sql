SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'admin.Permissoes', N'U') IS NULL
    THROW 51002, N'Execute o script 015 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF NOT EXISTS (SELECT 1 FROM admin.Permissoes WITH (UPDLOCK, HOLDLOCK)
        WHERE Codigo = 'SUPORTE.ATENDER')
        INSERT admin.Permissoes (Codigo, Nome, Modulo, Descricao)
        VALUES ('SUPORTE.ATENDER', N'Atender chamados', 'SUPORTE',
            N'Consultar chamados, responder e alterar o status de atendimento.');

    EXEC(N'CREATE OR ALTER FUNCTION admin.PermissaoAtiva
        (@UsuarioId uniqueidentifier, @Codigo varchar(100))
    RETURNS TABLE AS RETURN
    (
        SELECT 1 AS Permitido
        WHERE EXISTS (
            SELECT 1 FROM admin.Administradores a
            JOIN admin.AdministradorPerfis ap ON ap.AdministradorId = a.AdministradorId
            JOIN admin.PerfisAcesso p ON p.PerfilAcessoId = ap.PerfilAcessoId
            JOIN admin.PerfilPermissoes pp ON pp.PerfilAcessoId = p.PerfilAcessoId
            JOIN admin.Permissoes perm ON perm.PermissaoId = pp.PermissaoId
            WHERE a.UsuarioId = @UsuarioId AND a.Ativo = 1 AND a.DataRevogacao IS NULL
                AND p.Ativo = 1 AND perm.Ativa = 1 AND perm.Codigo = @Codigo
        )
    );');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
