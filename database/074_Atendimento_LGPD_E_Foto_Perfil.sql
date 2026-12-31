SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'db_a0c00f_parallelme')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'privacidade.HistoricoSolicitacoesPrivacidade', N'U') IS NULL
    OR OBJECT_ID(N'admin.PermissaoAtiva', N'IF') IS NULL
    THROW 51002, N'Instale as estruturas de privacidade e permissões antes deste script.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'usuarios.FotosPerfil', N'U') IS NULL
        CREATE TABLE usuarios.FotosPerfil
        (
            UsuarioId uniqueidentifier NOT NULL CONSTRAINT PK_FotosPerfil PRIMARY KEY,
            TipoMime varchar(10) NOT NULL,
            Conteudo varbinary(max) NOT NULL,
            CONSTRAINT FK_FotosPerfil_Usuario FOREIGN KEY (UsuarioId) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT CK_FotosPerfil_Tipo CHECK (TipoMime IN ('image/png', 'image/jpeg')),
            CONSTRAINT CK_FotosPerfil_Tamanho CHECK (DATALENGTH(Conteudo) BETWEEN 1 AND 2097152)
        );

    IF COL_LENGTH(N'privacidade.SolicitacoesPrivacidade', N'VersaoAtendimento') IS NULL
        ALTER TABLE privacidade.SolicitacoesPrivacidade ADD VersaoAtendimento rowversion NOT NULL;

    INSERT admin.Permissoes (Codigo, Nome, Modulo, Descricao)
    SELECT 'PRIVACIDADE.ATENDER_SOLICITACOES', N'Atender solicitações de privacidade', 'PRIVACIDADE',
        N'Consultar, acompanhar e registrar decisões sobre pedidos de titulares.'
    WHERE NOT EXISTS (SELECT 1 FROM admin.Permissoes WITH (UPDLOCK,HOLDLOCK)
        WHERE Codigo = 'PRIVACIDADE.ATENDER_SOLICITACOES');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
