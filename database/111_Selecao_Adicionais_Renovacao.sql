SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF OBJECT_ID(N'assinaturas.SelecaoAdicionaisRenovacao', N'U') IS NULL
    BEGIN
        CREATE TABLE assinaturas.SelecaoAdicionaisRenovacao
        (
            AssinaturaId uniqueidentifier NOT NULL CONSTRAINT PK_SelecaoAdicionaisRenovacao PRIMARY KEY,
            Vagas int NOT NULL,
            PacoteEspacoId int NULL,
            AlteradaEm datetime2(3) NOT NULL CONSTRAINT DF_SelecaoAdicionaisRenovacao_Alterada DEFAULT SYSUTCDATETIME(),
            Versao rowversion NOT NULL,
            CONSTRAINT FK_SelecaoAdicionaisRenovacao_Assinatura FOREIGN KEY (AssinaturaId)
                REFERENCES assinaturas.Assinaturas(AssinaturaId) ON DELETE CASCADE,
            CONSTRAINT FK_SelecaoAdicionaisRenovacao_Pacote FOREIGN KEY (PacoteEspacoId)
                REFERENCES armazenamento.PacotesEspaco(PacoteEspacoId),
            CONSTRAINT CK_SelecaoAdicionaisRenovacao_Vagas CHECK (Vagas BETWEEN 0 AND 50)
        );
    END;
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
