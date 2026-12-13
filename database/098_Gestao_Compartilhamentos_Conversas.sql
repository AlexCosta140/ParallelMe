SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'ia.ConversasAcessiveis', N'IF') IS NULL
    THROW 51002, N'Aplique os scripts de compartilhamento de conversas.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF COL_LENGTH(N'ia.ConversaCompartilhamentos', N'VersaoPublico') IS NULL
        ALTER TABLE ia.ConversaCompartilhamentos ADD VersaoPublico rowversion NOT NULL;

    IF OBJECT_ID(N'ia.ConversaCompartilhamentosRecebidosArquivados', N'U') IS NULL
    BEGIN
        CREATE TABLE ia.ConversaCompartilhamentosRecebidosArquivados
        (
            UsuarioId uniqueidentifier NOT NULL,
            CompartilhamentoId uniqueidentifier NOT NULL,
            ArquivadoEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            CONSTRAINT PK_CompartilhamentosRecebidosArquivados PRIMARY KEY (UsuarioId, CompartilhamentoId),
            CONSTRAINT FK_CompartilhamentosRecebidosArquivados_Usuario FOREIGN KEY (UsuarioId) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT FK_CompartilhamentosRecebidosArquivados_Compartilhamento FOREIGN KEY (CompartilhamentoId)
                REFERENCES ia.ConversaCompartilhamentos (CompartilhamentoId) ON DELETE CASCADE
        );
        CREATE INDEX IX_CompartilhamentosRecebidosArquivados_Compartilhamento
            ON ia.ConversaCompartilhamentosRecebidosArquivados (CompartilhamentoId);
    END;

    IF OBJECT_ID(N'ia.HistoricoPublicoCompartilhamento', N'U') IS NULL
    BEGIN
        CREATE TABLE ia.HistoricoPublicoCompartilhamento
        (
            EventoId bigint IDENTITY NOT NULL PRIMARY KEY,
            CompartilhamentoId uniqueidentifier NOT NULL,
            EscopoAnterior tinyint NOT NULL,
            EscopoNovo tinyint NOT NULL,
            Incluidos nvarchar(max) NOT NULL,
            Removidos nvarchar(max) NOT NULL,
            RegistradoEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            CONSTRAINT FK_HistoricoPublico_Compartilhamento FOREIGN KEY (CompartilhamentoId)
                REFERENCES ia.ConversaCompartilhamentos (CompartilhamentoId) ON DELETE CASCADE,
            CONSTRAINT CK_HistoricoPublico_Escopos CHECK (EscopoAnterior IN (1,2) AND EscopoNovo IN (1,2)),
            CONSTRAINT CK_HistoricoPublico_Destinatarios CHECK (ISJSON(Incluidos) = 1 AND ISJSON(Removidos) = 1)
        );
        CREATE INDEX IX_HistoricoPublico_Compartilhamento ON ia.HistoricoPublicoCompartilhamento (CompartilhamentoId, EventoId DESC);
    END;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
