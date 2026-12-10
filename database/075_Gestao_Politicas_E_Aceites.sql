SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'privacidade.AceitesPoliticas', N'U') IS NULL OR OBJECT_ID(N'admin.PermissaoAtiva', N'IF') IS NULL
    THROW 51002, N'Instale as estruturas de privacidade e permissões antes deste script.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF COL_LENGTH(N'privacidade.PoliticasPrivacidade', N'VersaoGestao') IS NULL
        ALTER TABLE privacidade.PoliticasPrivacidade ADD VersaoGestao rowversion NOT NULL;
    IF NOT EXISTS (SELECT 1 FROM sys.indexes
        WHERE object_id = OBJECT_ID(N'privacidade.AceitesPoliticas') AND name = N'IX_AceitesPoliticas_Documento')
        CREATE INDEX IX_AceitesPoliticas_Documento ON privacidade.AceitesPoliticas (PoliticaPrivacidadeId);

    INSERT admin.Permissoes (Codigo, Nome, Modulo, Descricao)
    SELECT 'PRIVACIDADE.GERIR_POLITICAS', N'Gerir termos e políticas', 'PRIVACIDADE',
        N'Consultar, revisar, publicar e retirar documentos de privacidade.'
    WHERE NOT EXISTS (SELECT 1 FROM admin.Permissoes WITH (UPDLOCK,HOLDLOCK)
        WHERE Codigo = 'PRIVACIDADE.GERIR_POLITICAS');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
