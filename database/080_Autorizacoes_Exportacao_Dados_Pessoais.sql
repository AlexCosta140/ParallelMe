SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'db_a0c00f_parallelme')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF SCHEMA_ID(N'privacidade') IS NULL OR OBJECT_ID(N'seguranca.Sessoes', N'U') IS NULL
    THROW 51002, N'Instale os módulos de privacidade e sessões antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'privacidade.ExportacoesDadosPessoais', N'U') IS NULL
    BEGIN
        CREATE TABLE privacidade.ExportacoesDadosPessoais
        (
            ExportacaoId uniqueidentifier NOT NULL CONSTRAINT PK_ExportacoesDadosPessoais PRIMARY KEY,
            UsuarioId uniqueidentifier NOT NULL,
            SessaoId uniqueidentifier NOT NULL,
            CriadaEm datetime2(3) NOT NULL,
            ExpiraEm datetime2(3) NOT NULL,
            RevogadaEm datetime2(3) NULL,
            CONSTRAINT FK_ExportacoesDadosPessoais_Usuario FOREIGN KEY (UsuarioId) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT FK_ExportacoesDadosPessoais_Sessao FOREIGN KEY (SessaoId) REFERENCES seguranca.Sessoes (SessaoId),
            CONSTRAINT CK_ExportacoesDadosPessoais_Datas CHECK
                (ExpiraEm > CriadaEm AND (RevogadaEm IS NULL OR RevogadaEm >= CriadaEm))
        );

        CREATE INDEX IX_ExportacoesDadosPessoais_Usuario_Data
            ON privacidade.ExportacoesDadosPessoais (UsuarioId, CriadaEm DESC, ExportacaoId DESC)
            INCLUDE (SessaoId, ExpiraEm, RevogadaEm);
    END;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
