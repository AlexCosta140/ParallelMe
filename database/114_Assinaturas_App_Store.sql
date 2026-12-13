SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF OBJECT_ID(N'assinaturas.VinculosAppStore', N'U') IS NULL
    BEGIN
        CREATE TABLE assinaturas.VinculosAppStore
        (
            ReferenciaOriginal binary(32) NOT NULL CONSTRAINT PK_VinculosAppStore PRIMARY KEY,
            AssinaturaId uniqueidentifier NOT NULL CONSTRAINT UQ_VinculosAppStore_Assinatura UNIQUE,
            Ambiente varchar(10) NOT NULL,
            CONSTRAINT CK_VinculosAppStore_Ambiente CHECK (Ambiente IN ('Sandbox','Production')),
            CONSTRAINT FK_VinculosAppStore_Assinatura FOREIGN KEY (AssinaturaId)
                REFERENCES assinaturas.Assinaturas(AssinaturaId)
        );
    END;
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
