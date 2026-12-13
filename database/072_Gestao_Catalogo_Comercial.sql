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

    IF COL_LENGTH(N'assinaturas.Planos', N'VersaoCatalogo') IS NULL
        ALTER TABLE assinaturas.Planos ADD VersaoCatalogo rowversion NOT NULL;
    IF COL_LENGTH(N'ia.PacotesCreditos', N'VersaoCatalogo') IS NULL
        ALTER TABLE ia.PacotesCreditos ADD VersaoCatalogo rowversion NOT NULL;
    IF COL_LENGTH(N'armazenamento.PacotesEspaco', N'VersaoCatalogo') IS NULL
        ALTER TABLE armazenamento.PacotesEspaco ADD VersaoCatalogo rowversion NOT NULL;

    INSERT admin.Permissoes (Codigo, Nome, Modulo, Descricao)
    SELECT v.Codigo, v.Nome, 'COMERCIAL', v.Descricao
    FROM (VALUES
        ('COMERCIAL.CONSULTAR_CATALOGO', N'Consultar catálogo comercial', N'Consultar planos e pacotes no painel administrativo.'),
        ('COMERCIAL.GERIR_CATALOGO', N'Gerir catálogo comercial', N'Editar planos e gerenciar ofertas de créditos e armazenamento.')
    ) v(Codigo, Nome, Descricao)
    WHERE NOT EXISTS (SELECT 1 FROM admin.Permissoes p WITH (UPDLOCK,HOLDLOCK) WHERE p.Codigo = v.Codigo);

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
