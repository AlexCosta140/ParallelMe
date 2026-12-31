SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
BEGIN TRY
    BEGIN TRANSACTION;
    IF OBJECT_ID(N'assinaturas.AdicionaisPagosRenovacao', N'U') IS NULL
    BEGIN
        CREATE TABLE assinaturas.AdicionaisPagosRenovacao
        (
            TransacaoId uniqueidentifier NOT NULL CONSTRAINT PK_AdicionaisPagosRenovacao PRIMARY KEY,
            Vagas int NOT NULL,
            PacoteEspacoId int NULL,
            EspacoBytes bigint NOT NULL,
            ValorPlano decimal(12,2) NOT NULL,
            ValorVagas decimal(12,2) NOT NULL,
            ValorEspaco decimal(12,2) NOT NULL,
            VersaoSelecao binary(8) NOT NULL,
            CapacidadeReajustada bit NOT NULL DEFAULT 0,
            CONSTRAINT FK_AdicionaisPagosRenovacao_Transacao FOREIGN KEY (TransacaoId)
                REFERENCES pagamentos.Transacoes(TransacaoId) ON DELETE CASCADE,
            CONSTRAINT FK_AdicionaisPagosRenovacao_Pacote FOREIGN KEY (PacoteEspacoId)
                REFERENCES armazenamento.PacotesEspaco(PacoteEspacoId),
            CONSTRAINT CK_AdicionaisPagosRenovacao_Cobranca CHECK (Vagas BETWEEN 0 AND 50 AND EspacoBytes >= 0
                AND ValorPlano >= 0 AND ValorVagas >= 0 AND ValorEspaco >= 0
                AND ((Vagas = 0 AND ValorVagas = 0) OR (Vagas > 0 AND ValorVagas > 0))
                AND ((PacoteEspacoId IS NULL AND EspacoBytes = 0 AND ValorEspaco = 0)
                    OR (PacoteEspacoId IS NOT NULL AND EspacoBytes > 0 AND ValorEspaco > 0))
                AND (Vagas > 0 OR PacoteEspacoId IS NOT NULL))
        );
    END;
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
