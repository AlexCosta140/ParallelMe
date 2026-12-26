SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'ia.ConversaFavoritos', N'U') IS NULL
    THROW 51002, N'Execute o script 056 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'ia.PastasConversas', N'U') IS NULL
        CREATE TABLE ia.PastasConversas
        (
            PastaId uniqueidentifier NOT NULL CONSTRAINT PK_PastasConversas PRIMARY KEY,
            VidaId uniqueidentifier NOT NULL,
            UsuarioId uniqueidentifier NOT NULL,
            Nome nvarchar(100) NOT NULL,
            CONSTRAINT CK_PastasConversas_Nome CHECK (LEN(LTRIM(RTRIM(Nome))) > 0),
            CONSTRAINT UQ_PastasConversas_Nome UNIQUE (VidaId, UsuarioId, Nome),
            CONSTRAINT UQ_PastasConversas_Proprietario UNIQUE (PastaId, UsuarioId),
            CONSTRAINT FK_PastasConversas_Vida FOREIGN KEY (VidaId) REFERENCES vidas.Vidas(VidaId) ON DELETE CASCADE,
            CONSTRAINT FK_PastasConversas_Usuario FOREIGN KEY (UsuarioId) REFERENCES usuarios.Usuarios(UsuarioId) ON DELETE CASCADE
        );

    IF OBJECT_ID(N'ia.ConversasEmPastas', N'U') IS NULL
        CREATE TABLE ia.ConversasEmPastas
        (
            PastaId uniqueidentifier NOT NULL,
            UsuarioId uniqueidentifier NOT NULL,
            ConversaId uniqueidentifier NOT NULL,
            CompartilhamentoId uniqueidentifier NULL,
            CONSTRAINT UQ_ConversasEmPastas UNIQUE CLUSTERED (UsuarioId, ConversaId, CompartilhamentoId),
            CONSTRAINT FK_ConversasEmPastas_Pasta FOREIGN KEY (PastaId, UsuarioId)
                REFERENCES ia.PastasConversas (PastaId, UsuarioId) ON DELETE CASCADE,
            CONSTRAINT FK_ConversasEmPastas_Conversa FOREIGN KEY (ConversaId) REFERENCES ia.Conversas(ConversaId) ON DELETE CASCADE,
            CONSTRAINT FK_ConversasEmPastas_Compartilhamento FOREIGN KEY (CompartilhamentoId)
                REFERENCES ia.ConversaCompartilhamentos(CompartilhamentoId) ON DELETE CASCADE
        );

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
