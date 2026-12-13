SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF OBJECT_ID(N'assinaturas.UpgradesWeb', N'U') IS NULL
    BEGIN
        CREATE TABLE assinaturas.UpgradesWeb
        (
            TransacaoId uniqueidentifier NOT NULL CONSTRAINT PK_UpgradesWeb PRIMARY KEY,
            PlanoAnteriorId uniqueidentifier NOT NULL,
            MensalidadeDestino decimal(18,2) NOT NULL,
            Estado varchar(20) NOT NULL DEFAULT 'AGUARDANDO',
            CotaAnteriorBytes bigint NULL,
            FranquiaAnteriorId uniqueidentifier NULL,
            BonusCreditos bigint NOT NULL DEFAULT 0,
            ConfirmadoEm datetime2(3) NULL,
            RevertidoEm datetime2(3) NULL,
            CONSTRAINT FK_UpgradesWeb_Transacao FOREIGN KEY (TransacaoId) REFERENCES pagamentos.Transacoes (TransacaoId) ON DELETE CASCADE,
            CONSTRAINT FK_UpgradesWeb_Plano FOREIGN KEY (PlanoAnteriorId) REFERENCES assinaturas.Planos (PlanoId),
            CONSTRAINT CK_UpgradesWeb_Valores CHECK (MensalidadeDestino > 0 AND BonusCreditos >= 0 AND
                (CotaAnteriorBytes IS NULL OR CotaAnteriorBytes >= 0)),
            CONSTRAINT CK_UpgradesWeb_Estado CHECK (
                (Estado = 'AGUARDANDO' AND ConfirmadoEm IS NULL AND RevertidoEm IS NULL) OR
                (Estado = 'APLICADO' AND ConfirmadoEm IS NOT NULL AND CotaAnteriorBytes IS NOT NULL) OR
                (Estado = 'SEM_APLICACAO' AND ConfirmadoEm IS NOT NULL AND RevertidoEm IS NULL))
        );
    END;
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
