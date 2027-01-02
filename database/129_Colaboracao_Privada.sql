SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe', N'db_a0c00f_parallelme')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'vidas.ChatsVida', N'U') IS NULL
    OR OBJECT_ID(N'vidas.MembrosChatVida', N'U') IS NULL
    OR OBJECT_ID(N'vidas.MensagensChatVida', N'U') IS NULL
    OR OBJECT_ID(N'vidas.MembrosChatVidaAtuais', N'V') IS NULL
    THROW 51002, N'Aplique primeiro o script 101_Chats_Da_Vida.sql.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF COL_LENGTH(N'vidas.MembrosChatVida', N'UltimaMensagemLidaId') IS NULL
    BEGIN
        ALTER TABLE vidas.MembrosChatVida
            ADD UltimaMensagemLidaId bigint NOT NULL
                CONSTRAINT DF_MembrosChatVida_UltimaMensagemLidaId DEFAULT (0);

        -- Preserve o histórico sem marcar mensagens anteriores à migração como novas.
        EXEC(N'UPDATE membro
            SET UltimaMensagemLidaId = ultima.MensagemId
            FROM vidas.MembrosChatVida membro
            CROSS APPLY (
                SELECT MAX(m.MensagemId) AS MensagemId
                FROM vidas.MensagensChatVida m
                WHERE m.ChatId = membro.ChatId AND m.MensagemId > membro.AposMensagemId
            ) ultima
            WHERE ultima.MensagemId IS NOT NULL;');
    END;

    IF OBJECT_ID(N'vidas.ReutilizacoesChatDireto', N'U') IS NULL
    BEGIN
        CREATE TABLE vidas.ReutilizacoesChatDireto
        (
            VidaId uniqueidentifier NOT NULL,
            UsuarioId uniqueidentifier NOT NULL,
            Chave uniqueidentifier NOT NULL,
            ChatId uniqueidentifier NOT NULL,
            HashPedido binary(32) NOT NULL,
            CONSTRAINT PK_ReutilizacoesChatDireto PRIMARY KEY (VidaId, UsuarioId, Chave),
            CONSTRAINT FK_ReutilizacoesChatDireto_Chat FOREIGN KEY (ChatId)
                REFERENCES vidas.ChatsVida (ChatId) ON DELETE CASCADE
        );
        CREATE INDEX IX_ReutilizacoesChatDireto_Chat ON vidas.ReutilizacoesChatDireto (ChatId);
    END;

    COMMIT TRANSACTION;
    PRINT N'Colaboração privada atualizada.';
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
