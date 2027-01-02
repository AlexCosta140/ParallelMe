SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe', N'db_a0c00f_parallelme')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'vidas.ExpurgosVida', N'U') IS NULL
    THROW 51002, N'Aplique primeiro o script 091_Expurgo_Vidas.sql.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'vidas.ChatsVida', N'U') IS NULL
    BEGIN
        CREATE TABLE vidas.ChatsVida
        (
            ChatId uniqueidentifier NOT NULL CONSTRAINT PK_ChatsVida PRIMARY KEY,
            VidaId uniqueidentifier NOT NULL,
            CriadoPor uniqueidentifier NOT NULL,
            Chave uniqueidentifier NOT NULL,
            HashPedido binary(32) NOT NULL,
            Tipo varchar(6) NOT NULL,
            Titulo nvarchar(120) NULL,
            CriadoEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            AtividadeEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            CONSTRAINT FK_ChatsVida_Vida FOREIGN KEY (VidaId) REFERENCES vidas.Vidas (VidaId) ON DELETE CASCADE,
            CONSTRAINT FK_ChatsVida_Autor FOREIGN KEY (CriadoPor) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT UQ_ChatsVida_Chave UNIQUE (VidaId, CriadoPor, Chave),
            CONSTRAINT CK_ChatsVida_Tipo CHECK ((Tipo = 'DIRETO' AND Titulo IS NULL) OR (Tipo = 'GRUPO' AND Titulo IS NOT NULL))
        );
        CREATE INDEX IX_ChatsVida_Atividade ON vidas.ChatsVida (VidaId, AtividadeEm DESC, ChatId);
    END;

    IF OBJECT_ID(N'vidas.MembrosChatVida', N'U') IS NULL
    BEGIN
        CREATE TABLE vidas.MembrosChatVida
        (
            MembroId bigint IDENTITY NOT NULL CONSTRAINT PK_MembrosChatVida PRIMARY KEY,
            ChatId uniqueidentifier NOT NULL,
            UsuarioId uniqueidentifier NOT NULL,
            EntradaNaVida datetime2(3) NOT NULL,
            AposMensagemId bigint NOT NULL,
            CONSTRAINT FK_MembrosChatVida_Chat FOREIGN KEY (ChatId) REFERENCES vidas.ChatsVida (ChatId) ON DELETE CASCADE,
            CONSTRAINT FK_MembrosChatVida_Usuario FOREIGN KEY (UsuarioId) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT UQ_MembrosChatVida_Usuario UNIQUE (ChatId, UsuarioId)
        );
        CREATE INDEX IX_MembrosChatVida_Usuario ON vidas.MembrosChatVida (UsuarioId, ChatId);
    END;

    IF OBJECT_ID(N'vidas.MensagensChatVida', N'U') IS NULL
    BEGIN
        CREATE TABLE vidas.MensagensChatVida
        (
            MensagemId bigint IDENTITY NOT NULL CONSTRAINT PK_MensagensChatVida PRIMARY KEY,
            ChatId uniqueidentifier NOT NULL,
            AutorId uniqueidentifier NOT NULL,
            Chave uniqueidentifier NOT NULL,
            Texto nvarchar(4000) NOT NULL,
            EnviadaEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            CONSTRAINT FK_MensagensChatVida_Chat FOREIGN KEY (ChatId) REFERENCES vidas.ChatsVida (ChatId) ON DELETE CASCADE,
            CONSTRAINT FK_MensagensChatVida_Autor FOREIGN KEY (AutorId) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT UQ_MensagensChatVida_Chave UNIQUE (ChatId, AutorId, Chave)
        );
        CREATE INDEX IX_MensagensChatVida_Chat ON vidas.MensagensChatVida (ChatId, MensagemId DESC);
    END;

    EXEC(N'CREATE OR ALTER VIEW vidas.MembrosChatVidaAtuais AS
        SELECT m.MembroId, m.ChatId, m.UsuarioId, m.AposMensagemId
        FROM vidas.MembrosChatVida m
        JOIN vidas.ChatsVida c ON c.ChatId = m.ChatId
        JOIN vidas.Participantes p ON p.VidaId = c.VidaId AND p.UsuarioId = m.UsuarioId
            AND p.DataEntrada = m.EntradaNaVida AND p.StatusParticipacao = 1
        JOIN usuarios.Usuarios u ON u.UsuarioId = m.UsuarioId AND u.StatusConta = 2 AND u.EmailConfirmado = 1;');

    EXEC(N'CREATE OR ALTER TRIGGER vidas.TR_Vidas_ExpurgarChats ON vidas.Vidas AFTER UPDATE AS
    BEGIN
        SET NOCOUNT ON;
        IF UPDATE(StatusVida)
            DELETE c FROM vidas.ChatsVida c
            JOIN inserted i ON i.VidaId = c.VidaId
            JOIN deleted d ON d.VidaId = i.VidaId
            WHERE i.StatusVida = 4 AND d.StatusVida <> 4;
    END;');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
