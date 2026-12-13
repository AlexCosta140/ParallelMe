SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'ia.usp_ReservarCreditos', N'P') IS NULL OR OBJECT_ID(N'ia.usp_FinalizarCreditosConversa', N'P') IS NULL
    THROW 51002, N'Instale a reserva e a finalização de créditos de IA.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF OBJECT_ID(N'ia.SugestoesVida', N'U') IS NULL
    BEGIN
        CREATE TABLE ia.SugestoesVida
        (
            OperacaoId uniqueidentifier NOT NULL CONSTRAINT PK_SugestoesVida PRIMARY KEY,
            UsuarioId uniqueidentifier NOT NULL,
            HashPedido binary(32) NOT NULL,
            Estado varchar(16) NOT NULL,
            Nome nvarchar(120) NULL,
            Descricao nvarchar(1000) NULL,
            CriadaEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            ExpiraEm datetime2(3) NOT NULL,
            FinalizadaEm datetime2(3) NULL,
            CONSTRAINT FK_SugestoesVida_Usuario FOREIGN KEY (UsuarioId) REFERENCES usuarios.Usuarios (UsuarioId) ON DELETE CASCADE,
            CONSTRAINT CK_SugestoesVida_Estado CHECK (
                (Estado = 'PROCESSANDO' AND FinalizadaEm IS NULL AND Nome IS NULL AND Descricao IS NULL) OR
                (Estado = 'DISPONIVEL' AND FinalizadaEm IS NOT NULL AND Nome IS NOT NULL AND Descricao IS NOT NULL) OR
                (Estado IN ('FALHOU','DESCARTADA') AND FinalizadaEm IS NOT NULL AND Nome IS NULL AND Descricao IS NULL))
        );
        CREATE INDEX IX_SugestoesVida_Expiracao ON ia.SugestoesVida (Estado, ExpiraEm, OperacaoId) INCLUDE (UsuarioId);
        CREATE INDEX IX_SugestoesVida_Usuario ON ia.SugestoesVida (UsuarioId, Estado);
    END;
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
