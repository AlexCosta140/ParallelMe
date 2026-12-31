SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'db_a0c00f_parallelme')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'privacidade.EncerramentosConta', N'U') IS NULL
    THROW 51002, N'Execute o script 081 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'privacidade.DesidentificacoesConta', N'U') IS NULL
    BEGIN
        CREATE TABLE privacidade.DesidentificacoesConta
        (
            PedidoId uniqueidentifier NOT NULL CONSTRAINT PK_DesidentificacoesConta PRIMARY KEY,
            UsuarioId uniqueidentifier NOT NULL,
            SolicitadoPor uniqueidentifier NOT NULL,
            AprovadoPor uniqueidentifier NULL,
            Status varchar(12) NOT NULL,
            CriadoEm datetime2(3) NOT NULL CONSTRAINT DF_DesidentificacoesConta_Criado DEFAULT SYSUTCDATETIME(),
            FinalizadoEm datetime2(3) NULL,
            CONSTRAINT FK_DesidentificacoesConta_Titular FOREIGN KEY (UsuarioId) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT FK_DesidentificacoesConta_Solicitante FOREIGN KEY (SolicitadoPor) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT FK_DesidentificacoesConta_Aprovador FOREIGN KEY (AprovadoPor) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT CK_DesidentificacoesConta_Aprovacao CHECK
                (AprovadoPor IS NULL OR (AprovadoPor <> SolicitadoPor AND AprovadoPor <> UsuarioId)),
            CONSTRAINT CK_DesidentificacoesConta_Solicitacao CHECK (SolicitadoPor <> UsuarioId),
            CONSTRAINT CK_DesidentificacoesConta_Status CHECK (
                (Status IN ('PENDENTE','APROVADO') AND FinalizadoEm IS NULL) OR
                (Status IN ('CANCELADO','REJEITADO','APLICADO') AND FinalizadoEm IS NOT NULL AND FinalizadoEm >= CriadoEm)),
            CONSTRAINT CK_DesidentificacoesConta_Revisao CHECK
                (Status NOT IN ('APROVADO','APLICADO') OR AprovadoPor IS NOT NULL)
        );
    END;

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'privacidade.DesidentificacoesConta')
        AND name = N'UX_DesidentificacoesConta_Aberto')
        CREATE UNIQUE INDEX UX_DesidentificacoesConta_Aberto ON privacidade.DesidentificacoesConta (UsuarioId)
            WHERE Status IN ('PENDENTE','APROVADO','APLICADO');

    IF OBJECT_ID(N'privacidade.EventosDesidentificacaoConta', N'U') IS NULL
    BEGIN
        CREATE TABLE privacidade.EventosDesidentificacaoConta
        (
            EventoId bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_EventosDesidentificacaoConta PRIMARY KEY,
            PedidoId uniqueidentifier NOT NULL,
            OperadorId uniqueidentifier NOT NULL,
            Acao varchar(12) NOT NULL,
            Motivo nvarchar(500) NOT NULL,
            DataEvento datetime2(3) NOT NULL CONSTRAINT DF_EventosDesidentificacaoConta_Data DEFAULT SYSUTCDATETIME(),
            CONSTRAINT FK_EventosDesidentificacaoConta_Pedido FOREIGN KEY (PedidoId)
                REFERENCES privacidade.DesidentificacoesConta (PedidoId),
            CONSTRAINT FK_EventosDesidentificacaoConta_Operador FOREIGN KEY (OperadorId) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT CK_EventosDesidentificacaoConta_Acao CHECK (Acao IN ('PENDENTE','APROVADO','CANCELADO','REJEITADO','APLICADO'))
        );
        CREATE INDEX IX_EventosDesidentificacaoConta_Pedido
            ON privacidade.EventosDesidentificacaoConta (PedidoId, EventoId);
    END;

    INSERT admin.Permissoes (Codigo, Nome, Modulo, Descricao)
    SELECT v.Codigo, v.Nome, 'PRIVACIDADE', v.Descricao
    FROM (VALUES
        ('PRIVACIDADE.PREPARAR_DESIDENTIFICACAO', N'Preparar desidentificação de conta', N'Abre um pedido para conta encerrada.'),
        ('PRIVACIDADE.REVISAR_DESIDENTIFICACAO', N'Revisar desidentificação de conta', N'Revisa e aplica pedidos preparados por outro operador.')
    ) v(Codigo, Nome, Descricao)
    WHERE NOT EXISTS (SELECT 1 FROM admin.Permissoes p WITH (UPDLOCK,HOLDLOCK) WHERE p.Codigo = v.Codigo);

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
