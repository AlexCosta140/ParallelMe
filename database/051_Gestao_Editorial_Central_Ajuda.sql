SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'suporte.Artigos', N'U') IS NULL
    OR OBJECT_ID(N'suporte.HistoricoArtigos', N'U') IS NULL
    OR OBJECT_ID(N'admin.PermissaoAtiva', N'IF') IS NULL
    THROW 51002, N'Execute os scripts 013 e 047 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'suporte.CK_SuporteArtigos_TipoComFaq', N'C') IS NULL
    BEGIN
        IF OBJECT_ID(N'suporte.CK_SuporteArtigos_Tipo', N'C') IS NOT NULL
            ALTER TABLE suporte.Artigos DROP CONSTRAINT CK_SuporteArtigos_Tipo;
        ALTER TABLE suporte.Artigos WITH CHECK ADD CONSTRAINT CK_SuporteArtigos_TipoComFaq
            CHECK (TipoConteudo IN ('ARTIGO','TUTORIAL','FAQ'));
    END;

    IF OBJECT_ID(N'suporte.CK_SuporteHistoricoArtigos_TipoComFaq', N'C') IS NULL
    BEGIN
        IF OBJECT_ID(N'suporte.CK_SuporteHistoricoArtigos_Tipo', N'C') IS NOT NULL
            ALTER TABLE suporte.HistoricoArtigos DROP CONSTRAINT CK_SuporteHistoricoArtigos_Tipo;
        ALTER TABLE suporte.HistoricoArtigos WITH CHECK ADD CONSTRAINT CK_SuporteHistoricoArtigos_TipoComFaq
            CHECK (TipoConteudo IN ('ARTIGO','TUTORIAL','FAQ'));
    END;

    IF COL_LENGTH(N'suporte.HistoricoArtigos', N'OrdemExibicao') IS NULL
        ALTER TABLE suporte.HistoricoArtigos ADD OrdemExibicao smallint NULL;

    IF NOT EXISTS (SELECT 1 FROM admin.Permissoes WITH (UPDLOCK,HOLDLOCK)
        WHERE Codigo = 'SUPORTE.GERIR_CONTEUDO')
        INSERT admin.Permissoes (Codigo, Nome, Modulo, Descricao)
        VALUES ('SUPORTE.GERIR_CONTEUDO', N'Gerir conteúdo da central de ajuda', 'SUPORTE',
            N'Criar, editar, publicar e arquivar artigos, tutoriais e perguntas frequentes.');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
