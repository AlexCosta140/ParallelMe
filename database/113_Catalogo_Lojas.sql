SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF OBJECT_ID(N'assinaturas.ProdutosLojas', N'U') IS NULL
    BEGIN
        CREATE TABLE assinaturas.ProdutosLojas
        (
            ProdutoLojaId uniqueidentifier NOT NULL CONSTRAINT PK_ProdutosLojas PRIMARY KEY,
            Loja varchar(16) NOT NULL,
            Aplicativo varchar(160) COLLATE Latin1_General_100_BIN2 NOT NULL,
            Produto varchar(160) COLLATE Latin1_General_100_BIN2 NOT NULL,
            PlanoBase varchar(64) COLLATE Latin1_General_100_BIN2 NOT NULL,
            PlanoId uniqueidentifier NOT NULL,
            Ativo bit NOT NULL,
            AlteradoEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            Versao rowversion NOT NULL,
            CONSTRAINT UQ_ProdutosLojas_Codigo UNIQUE (Loja, Aplicativo, Produto, PlanoBase),
            CONSTRAINT FK_ProdutosLojas_Plano FOREIGN KEY (PlanoId) REFERENCES assinaturas.Planos(PlanoId),
            CONSTRAINT CK_ProdutosLojas_Identidade CHECK (LEN(Aplicativo) > 0 AND LEN(Produto) > 0 AND
                ((Loja = 'GOOGLE_PLAY' AND LEN(PlanoBase) > 0) OR (Loja = 'APP_STORE' AND PlanoBase = '')))
        );
        CREATE INDEX IX_ProdutosLojas_Consulta ON assinaturas.ProdutosLojas (Loja, Aplicativo, Ativo, Produto, PlanoBase);
    END;
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
