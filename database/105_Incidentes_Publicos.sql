SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF OBJECT_ID(N'admin.IncidentesPublicos', N'U') IS NULL
    BEGIN
        CREATE TABLE admin.IncidentesPublicos
        (
            IncidenteId uniqueidentifier NOT NULL CONSTRAINT PK_IncidentesPublicos PRIMARY KEY,
            CriadoPor uniqueidentifier NOT NULL,
            Titulo nvarchar(160) NOT NULL,
            Impacto varchar(10) NOT NULL,
            Estado varchar(15) NOT NULL DEFAULT 'RASCUNHO',
            CriadoEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            AlteradoEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            PublicadoEm datetime2(3) NULL,
            ResolvidoEm datetime2(3) NULL,
            VersaoRegistro rowversion NOT NULL,
            CONSTRAINT FK_IncidentesPublicos_Autor FOREIGN KEY (CriadoPor) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT CK_IncidentesPublicos_Impacto CHECK (Impacto IN ('LEVE','PARCIAL','GRAVE')),
            CONSTRAINT CK_IncidentesPublicos_Estado CHECK (
                (Estado = 'RASCUNHO' AND PublicadoEm IS NULL AND ResolvidoEm IS NULL) OR
                (Estado IN ('INVESTIGANDO','IDENTIFICADO','MONITORANDO') AND PublicadoEm IS NOT NULL AND ResolvidoEm IS NULL) OR
                (Estado = 'RESOLVIDO' AND PublicadoEm IS NOT NULL AND ResolvidoEm IS NOT NULL))
        );
        CREATE INDEX IX_IncidentesPublicos_Estado ON admin.IncidentesPublicos (Estado, AlteradoEm DESC, IncidenteId);
    END;

    IF OBJECT_ID(N'admin.AtualizacoesIncidente', N'U') IS NULL
    BEGIN
        CREATE TABLE admin.AtualizacoesIncidente
        (
            AtualizacaoId bigint IDENTITY NOT NULL CONSTRAINT PK_AtualizacoesIncidente PRIMARY KEY,
            IncidenteId uniqueidentifier NOT NULL,
            OperadorId uniqueidentifier NOT NULL,
            Estado varchar(15) NOT NULL,
            Mensagem nvarchar(2000) NOT NULL,
            RegistradaEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            CONSTRAINT FK_AtualizacoesIncidente_Incidente FOREIGN KEY (IncidenteId) REFERENCES admin.IncidentesPublicos (IncidenteId) ON DELETE CASCADE,
            CONSTRAINT FK_AtualizacoesIncidente_Operador FOREIGN KEY (OperadorId) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT CK_AtualizacoesIncidente_Estado CHECK (Estado IN ('INVESTIGANDO','IDENTIFICADO','MONITORANDO','RESOLVIDO'))
        );
        CREATE INDEX IX_AtualizacoesIncidente_Incidente ON admin.AtualizacoesIncidente (IncidenteId, AtualizacaoId DESC);
    END;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
