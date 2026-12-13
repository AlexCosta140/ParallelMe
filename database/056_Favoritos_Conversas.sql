SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'ia.ConversasAcessiveis', N'IF') IS NULL
    THROW 51002, N'Execute o script 046 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'ia.ConversaFavoritos', N'U') IS NULL
        CREATE TABLE ia.ConversaFavoritos
        (
            UsuarioId uniqueidentifier NOT NULL,
            ConversaId uniqueidentifier NOT NULL,
            CompartilhamentoId uniqueidentifier NULL,

            CONSTRAINT UQ_ConversaFavoritos_Usuario_Conversa UNIQUE CLUSTERED (UsuarioId, ConversaId, CompartilhamentoId),
            CONSTRAINT FK_ConversaFavoritos_Usuario FOREIGN KEY (UsuarioId) REFERENCES usuarios.Usuarios(UsuarioId) ON DELETE CASCADE,
            CONSTRAINT FK_ConversaFavoritos_Conversa FOREIGN KEY (ConversaId) REFERENCES ia.Conversas(ConversaId) ON DELETE CASCADE,
            CONSTRAINT FK_ConversaFavoritos_Compartilhamento FOREIGN KEY (CompartilhamentoId)
                REFERENCES ia.ConversaCompartilhamentos(CompartilhamentoId) ON DELETE CASCADE
        );

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
