SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'notificacoes.DispositivosPush', N'U') IS NULL
    THROW 51002, N'Execute o script 084 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF OBJECT_ID(N'privacidade.RevisoesRetencaoConta', N'U') IS NULL
    BEGIN
        CREATE TABLE privacidade.RevisoesRetencaoConta
        (
            RevisaoId bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_RevisoesRetencaoConta PRIMARY KEY,
            PedidoId uniqueidentifier NOT NULL,
            Escopo varchar(16) NOT NULL,
            Estado varchar(12) NOT NULL,
            RevisarEm date NULL,
            ReferenciaEvidencia varchar(64) NOT NULL,
            OperadorId uniqueidentifier NOT NULL,
            CriadoEm datetime2(3) NOT NULL CONSTRAINT DF_RevisoesRetencaoConta_Data DEFAULT SYSUTCDATETIME(),
            CONSTRAINT FK_RevisoesRetencaoConta_Pedido FOREIGN KEY (PedidoId) REFERENCES privacidade.DesidentificacoesConta (PedidoId),
            CONSTRAINT FK_RevisoesRetencaoConta_Operador FOREIGN KEY (OperadorId) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT CK_RevisoesRetencaoConta_Escopo CHECK (Escopo IN ('TEXTOS_LIVRES','BACKUPS','FORNECEDORES')),
            CONSTRAINT CK_RevisoesRetencaoConta_Estado CHECK (
                (Estado = 'TRATADO' AND RevisarEm IS NULL) OR (Estado = 'RETIDO' AND RevisarEm IS NOT NULL))
        );
        CREATE INDEX IX_RevisoesRetencaoConta_Pedido ON privacidade.RevisoesRetencaoConta (PedidoId, Escopo, RevisaoId DESC);
    END;
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
