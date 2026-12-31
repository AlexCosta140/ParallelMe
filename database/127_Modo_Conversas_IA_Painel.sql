SET NOCOUNT ON;
SET XACT_ABORT ON;

IF LOWER(DB_NAME()) NOT IN (N'parallelme_dev', N'parallelme_test', N'parallelme')
    AND LOWER(DB_NAME()) NOT LIKE N'db[_]%[_]parallelme'
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'admin.PermissaoAtiva', N'IF') IS NULL
    OR OBJECT_ID(N'admin.AuditoriaAdministrativa', N'U') IS NULL
    OR COL_LENGTH(N'admin.ParametrosSistema', N'VersaoRegistro') IS NULL
    THROW 51002, N'Complete o esquema administrativo do ParallelMe antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF NOT EXISTS (SELECT 1 FROM admin.Permissoes WITH (UPDLOCK, HOLDLOCK)
                   WHERE Codigo = 'IA.GERIR_MODO_CONVERSA')
    BEGIN
        INSERT admin.Permissoes (Codigo, Nome, Modulo, Descricao)
        VALUES ('IA.GERIR_MODO_CONVERSA', N'Gerir modo da IA das conversas', 'IA',
            N'Alterar e auditar o modo de geração de texto em produção.');

        INSERT admin.PerfilPermissoes (PerfilAcessoId, PermissaoId)
        SELECT perfil.PerfilAcessoId, permissao.PermissaoId
        FROM admin.PerfisAcesso perfil
        CROSS JOIN admin.Permissoes permissao
        WHERE perfil.Codigo = 'ADMIN_GERAL' AND perfil.Ativo = 1
            AND permissao.Codigo = 'IA.GERIR_MODO_CONVERSA' AND permissao.Ativa = 1;
    END;

    IF NOT EXISTS (SELECT 1 FROM admin.ParametrosSistema WITH (UPDLOCK, HOLDLOCK)
                   WHERE Chave = 'IA.CONVERSAS.MODO')
        INSERT admin.ParametrosSistema (Chave, Nome, Descricao, Valor, TipoValor, Grupo, Editavel, Ativo)
        VALUES ('IA.CONVERSAS.MODO', N'Modo da IA das conversas',
            N'Operação de produção editável exclusivamente pelo controle de IA do painel.',
            N'SERVIDOR', 'TEXTO', 'IA', 0, 1);

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
