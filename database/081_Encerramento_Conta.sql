SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'db_a0c00f_parallelme')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'privacidade.ExportacoesDadosPessoais', N'U') IS NULL
    THROW 51002, N'Execute o script 080 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'privacidade.EncerramentosConta', N'U') IS NULL
    BEGIN
        CREATE TABLE privacidade.EncerramentosConta
        (
            EncerramentoId uniqueidentifier NOT NULL CONSTRAINT PK_EncerramentosConta PRIMARY KEY,
            UsuarioId uniqueidentifier NOT NULL,
            Status varchar(12) NOT NULL,
            CriadoEm datetime2(3) NOT NULL CONSTRAINT DF_EncerramentosConta_CriadoEm DEFAULT SYSUTCDATETIME(),
            FinalizadoEm datetime2(3) NULL,
            CONSTRAINT FK_EncerramentosConta_Usuario FOREIGN KEY (UsuarioId) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT CK_EncerramentosConta_Estado CHECK (
                (Status = 'PENDENTE' AND FinalizadoEm IS NULL) OR
                (Status IN ('CANCELADO','CONCLUIDO') AND FinalizadoEm IS NOT NULL AND FinalizadoEm >= CriadoEm))
        );

        CREATE UNIQUE INDEX UX_EncerramentosConta_Pendente
            ON privacidade.EncerramentosConta (UsuarioId) WHERE Status = 'PENDENTE';
        CREATE INDEX IX_EncerramentosConta_Usuario_Data
            ON privacidade.EncerramentosConta (UsuarioId, CriadoEm DESC, EncerramentoId DESC);
    END;

    IF OBJECT_ID(N'privacidade.EventosEncerramentoConta', N'U') IS NULL
    BEGIN
        CREATE TABLE privacidade.EventosEncerramentoConta
        (
            EventoId bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_EventosEncerramentoConta PRIMARY KEY,
            EncerramentoId uniqueidentifier NOT NULL,
            Acao varchar(20) NOT NULL,
            DataEvento datetime2(3) NOT NULL CONSTRAINT DF_EventosEncerramentoConta_Data DEFAULT SYSUTCDATETIME(),
            CONSTRAINT FK_EventosEncerramentoConta_Encerramento FOREIGN KEY (EncerramentoId)
                REFERENCES privacidade.EncerramentosConta (EncerramentoId),
            CONSTRAINT CK_EventosEncerramentoConta_Acao CHECK (Acao IN ('SOLICITADO','CANCELADO','CONCLUIDO'))
        );
        CREATE INDEX IX_EventosEncerramentoConta_Encerramento
            ON privacidade.EventosEncerramentoConta (EncerramentoId, EventoId);
    END;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
