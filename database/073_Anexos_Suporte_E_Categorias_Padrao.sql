SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'db_a0c00f_parallelme')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'admin.PermissaoAtiva', N'IF') IS NULL OR OBJECT_ID(N'suporte.AnexosChamado', N'U') IS NULL
    THROW 51002, N'Instale as estruturas de suporte e permissões antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'suporte.ConteudosAnexosChamado', N'U') IS NULL
        CREATE TABLE suporte.ConteudosAnexosChamado
        (
            AnexoChamadoId uniqueidentifier NOT NULL CONSTRAINT PK_ConteudosAnexosChamado PRIMARY KEY,
            Conteudo varbinary(max) NOT NULL,
            ContextoEnvio varchar(7) NOT NULL,
            CONSTRAINT FK_ConteudosAnexosChamado_Anexo FOREIGN KEY (AnexoChamadoId)
                REFERENCES suporte.AnexosChamado (AnexoChamadoId),
            CONSTRAINT CK_ConteudosAnexosChamado_Tamanho CHECK (DATALENGTH(Conteudo) BETWEEN 1 AND 5242880),
            CONSTRAINT CK_ConteudosAnexosChamado_Contexto CHECK (ContextoEnvio IN ('USUARIO','SUPORTE'))
        );

    IF COL_LENGTH(N'vidas.CategoriasVida', N'VersaoGestao') IS NULL
        ALTER TABLE vidas.CategoriasVida ADD VersaoGestao rowversion NOT NULL;

    INSERT admin.Permissoes (Codigo, Nome, Modulo, Descricao)
    SELECT 'VIDAS.GERIR_CATEGORIAS_PADRAO', N'Gerir categorias padrão de vidas', 'VIDAS',
        N'Consultar e alterar categorias oferecidas a todas as contas.'
    WHERE NOT EXISTS (SELECT 1 FROM admin.Permissoes WITH (UPDLOCK,HOLDLOCK)
        WHERE Codigo = 'VIDAS.GERIR_CATEGORIAS_PADRAO');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
