SET NOCOUNT ON;
SET XACT_ABORT ON;

IF LOWER(DB_NAME()) NOT IN (N'parallelme_dev', N'parallelme_test', N'parallelme')
    AND LOWER(DB_NAME()) NOT LIKE N'db[_]%[_]parallelme'
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
DECLARE @TabelasAusentes nvarchar(1000);
SELECT @TabelasAusentes = STRING_AGG(t.Nome, N', ')
FROM (VALUES
    (N'admin.ParametrosSistema'),
    (N'admin.AuditoriaAdministrativa'),
    (N'admin.Permissoes'),
    (N'admin.PerfisAcesso'),
    (N'admin.PerfilPermissoes')
) t(Nome)
WHERE OBJECT_ID(t.Nome, N'U') IS NULL;

IF @TabelasAusentes IS NOT NULL
BEGIN
    DECLARE @Mensagem nvarchar(2048) =
        CONCAT(N'Tabelas administrativas ausentes: ', @TabelasAusentes,
            N'. Confira o script 015 no banco selecionado.');
    THROW 51002, @Mensagem, 1;
END;

IF OBJECT_ID(N'admin.PermissaoAtiva', N'IF') IS NULL
    THROW 51003, N'A função admin.PermissaoAtiva está ausente. Execute a atualização 047 e rode o script 127 novamente.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    DECLARE @TabelaParametros int = OBJECT_ID(N'admin.ParametrosSistema', N'U');

    -- A coluna também é criada pelo script 068. Preserve a existente.
    IF COL_LENGTH(N'admin.ParametrosSistema', N'VersaoRegistro') IS NULL
    BEGIN
        IF EXISTS (SELECT 1 FROM sys.columns
                   WHERE object_id = @TabelaParametros AND system_type_id = TYPE_ID(N'timestamp'))
            THROW 51004, N'admin.ParametrosSistema já tem uma coluna rowversion com outro nome. Confira o esquema antes de continuar.', 1;

        ALTER TABLE admin.ParametrosSistema ADD VersaoRegistro rowversion NOT NULL;
    END
    ELSE IF NOT EXISTS (
        SELECT 1 FROM sys.columns
        WHERE object_id = @TabelaParametros AND name = N'VersaoRegistro'
            AND system_type_id = TYPE_ID(N'timestamp')
    )
        THROW 51004, N'admin.ParametrosSistema.VersaoRegistro existe, mas seu tipo precisa ser rowversion.', 1;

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
