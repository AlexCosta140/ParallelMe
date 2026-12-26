SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'armazenamento.ExclusoesNuvem', N'U') IS NULL
    THROW 51002, N'Execute o script 083 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'notificacoes.DispositivosPush', N'U') IS NULL
    BEGIN
        CREATE TABLE notificacoes.DispositivosPush
        (
            DispositivoPushId uniqueidentifier NOT NULL CONSTRAINT PK_DispositivosPush PRIMARY KEY,
            UsuarioId uniqueidentifier NOT NULL,
            SessaoId uniqueidentifier NOT NULL,
            HashToken binary(32) NOT NULL CONSTRAINT UQ_DispositivosPush_Hash UNIQUE,
            TokenCifrado varbinary(2048) NOT NULL,
            RegistradoEm datetime2(3) NOT NULL,
            CONSTRAINT FK_DispositivosPush_Usuario FOREIGN KEY (UsuarioId) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT FK_DispositivosPush_Sessao FOREIGN KEY (SessaoId) REFERENCES seguranca.Sessoes (SessaoId)
        );
        CREATE INDEX IX_DispositivosPush_Usuario ON notificacoes.DispositivosPush (UsuarioId, SessaoId);
    END;

    IF OBJECT_ID(N'notificacoes.FilaPush', N'U') IS NULL
    BEGIN
        CREATE TABLE notificacoes.FilaPush
        (
            NotificacaoId uniqueidentifier NOT NULL,
            DispositivoPushId uniqueidentifier NOT NULL,
            Estado varchar(12) NOT NULL,
            Tentativas tinyint NOT NULL CONSTRAINT DF_FilaPush_Tentativas DEFAULT 0,
            TentarEm datetime2(3) NOT NULL,
            ExpiraEm datetime2(3) NOT NULL,
            CONSTRAINT PK_FilaPush PRIMARY KEY (NotificacaoId, DispositivoPushId),
            CONSTRAINT FK_FilaPush_Notificacao FOREIGN KEY (NotificacaoId) REFERENCES notificacoes.Notificacoes (NotificacaoId) ON DELETE CASCADE,
            CONSTRAINT FK_FilaPush_Dispositivo FOREIGN KEY (DispositivoPushId) REFERENCES notificacoes.DispositivosPush (DispositivoPushId) ON DELETE CASCADE,
            CONSTRAINT CK_FilaPush_Estado CHECK (Estado IN ('PENDENTE','PROCESSANDO','ENVIADO','FALHOU','CANCELADO'))
        );
        CREATE INDEX IX_FilaPush_Estado_Data ON notificacoes.FilaPush (Estado, TentarEm);
    END;

    INSERT notificacoes.ConfiguracoesEventos (TipoNotificacaoId, CanalNotificacaoId, Habilitado, Obrigatorio)
    SELECT t.TipoNotificacaoId, c.CanalNotificacaoId, 1, 0
    FROM notificacoes.Tipos t CROSS JOIN notificacoes.Canais c
    WHERE c.Codigo = 'PUSH' AND t.Codigo IN ('ARMAZENAMENTO_70','ARMAZENAMENTO_85','ARMAZENAMENTO_95','ARMAZENAMENTO_100')
        AND NOT EXISTS (SELECT 1 FROM notificacoes.ConfiguracoesEventos e WITH (UPDLOCK,HOLDLOCK)
            WHERE e.TipoNotificacaoId = t.TipoNotificacaoId AND e.CanalNotificacaoId = c.CanalNotificacaoId);

    EXEC(N'CREATE OR ALTER VIEW notificacoes.DestinosPush AS
    SELECT n.NotificacaoId, d.DispositivoPushId, d.TokenCifrado, d.RegistradoEm,
        CASE WHEN n.DataExpiracao < DATEADD(hour, 24, n.DataCriacao) THEN n.DataExpiracao
            ELSE DATEADD(hour, 24, n.DataCriacao) END AS ExpiraEm
    FROM notificacoes.Notificacoes n
    JOIN notificacoes.Tipos t ON t.TipoNotificacaoId = n.TipoNotificacaoId AND t.Ativo = 1
    JOIN notificacoes.ConfiguracoesEventos e ON e.TipoNotificacaoId = n.TipoNotificacaoId AND e.Habilitado = 1
    JOIN notificacoes.Canais c ON c.CanalNotificacaoId = e.CanalNotificacaoId AND c.Codigo = ''PUSH'' AND c.Ativo = 1
    JOIN notificacoes.DispositivosPush d ON d.UsuarioId = n.UsuarioId AND n.DataCriacao >= d.RegistradoEm
    JOIN seguranca.Sessoes s ON s.SessaoId = d.SessaoId AND s.UsuarioId = d.UsuarioId
    JOIN usuarios.Usuarios u ON u.UsuarioId = d.UsuarioId
    LEFT JOIN notificacoes.PreferenciasUsuario p ON p.UsuarioId = n.UsuarioId AND p.TipoNotificacaoId = e.TipoNotificacaoId
        AND p.CanalNotificacaoId = e.CanalNotificacaoId
    WHERE n.Arquivada = 0 AND n.Lida = 0 AND n.DataCriacao > DATEADD(hour, -24, SYSUTCDATETIME())
        AND (n.DataExpiracao IS NULL OR n.DataExpiracao > SYSUTCDATETIME())
        AND u.StatusConta = 2 AND u.EmailConfirmado = 1 AND s.StatusSessao = ''ATIVA''
        AND s.DataExpiracao > SYSUTCDATETIME() AND COALESCE(p.Habilitada, 1) = 1;');

    EXEC(N'CREATE OR ALTER TRIGGER seguranca.TR_Sessoes_RemoverPush ON seguranca.Sessoes AFTER UPDATE AS
    BEGIN
        SET NOCOUNT ON;
        IF UPDATE(StatusSessao)
            DELETE d FROM notificacoes.DispositivosPush d
            JOIN inserted i ON i.SessaoId = d.SessaoId WHERE i.StatusSessao <> ''ATIVA'';
    END;');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
