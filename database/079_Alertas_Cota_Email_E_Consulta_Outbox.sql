SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'notificacoes.EmailOutbox', N'U') IS NULL OR OBJECT_ID(N'admin.PermissaoAtiva', N'IF') IS NULL
    THROW 51002, N'Instale as estruturas de notificações e de permissões antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    INSERT notificacoes.ConfiguracoesEventos (TipoNotificacaoId, CanalNotificacaoId, Habilitado, Obrigatorio)
    SELECT t.TipoNotificacaoId, c.CanalNotificacaoId, 1, 0
    FROM notificacoes.Tipos t CROSS JOIN notificacoes.Canais c
    WHERE t.Codigo IN ('ARMAZENAMENTO_70','ARMAZENAMENTO_85','ARMAZENAMENTO_95','ARMAZENAMENTO_100')
        AND c.Codigo = 'EMAIL'
        AND NOT EXISTS (SELECT 1 FROM notificacoes.ConfiguracoesEventos e WITH (UPDLOCK,HOLDLOCK)
            WHERE e.TipoNotificacaoId = t.TipoNotificacaoId AND e.CanalNotificacaoId = c.CanalNotificacaoId);

    EXEC(N'CREATE OR ALTER VIEW notificacoes.EventosCotaEmail AS
    SELECT t.TipoNotificacaoId, c.CanalNotificacaoId, t.Codigo, e.Habilitado
    FROM notificacoes.Tipos t
    JOIN notificacoes.ConfiguracoesEventos e ON e.TipoNotificacaoId = t.TipoNotificacaoId
    JOIN notificacoes.Canais c ON c.CanalNotificacaoId = e.CanalNotificacaoId
    WHERE t.Codigo IN (''ARMAZENAMENTO_70'',''ARMAZENAMENTO_85'',''ARMAZENAMENTO_95'',''ARMAZENAMENTO_100'')
        AND c.Codigo = ''EMAIL'' AND c.Ativo = 1 AND t.Ativo = 1;');

    EXEC(N'CREATE OR ALTER VIEW notificacoes.DestinosAlertasCotaEmail AS
    SELECT n.NotificacaoId, n.UsuarioId, u.Email, n.Titulo, n.Mensagem, n.DataCriacao,
        CASE WHEN n.DataExpiracao < DATEADD(hour, 24, n.DataCriacao) THEN n.DataExpiracao
            ELSE DATEADD(hour, 24, n.DataCriacao) END AS DataExpiracao
    FROM notificacoes.Notificacoes n
    JOIN notificacoes.EventosCotaEmail e ON e.TipoNotificacaoId = n.TipoNotificacaoId AND e.Habilitado = 1
    JOIN notificacoes.PreferenciasUsuario p ON p.UsuarioId = n.UsuarioId AND p.TipoNotificacaoId = e.TipoNotificacaoId
        AND p.CanalNotificacaoId = e.CanalNotificacaoId AND p.Habilitada = 1 AND p.DataAlteracao <= n.DataCriacao
    JOIN usuarios.Usuarios u ON u.UsuarioId = n.UsuarioId AND u.StatusConta = 2 AND u.EmailConfirmado = 1
    WHERE n.EntidadeTipo = ''ARMAZENAMENTO'';');

    INSERT admin.Permissoes (Codigo, Nome, Modulo, Descricao)
    SELECT 'NOTIFICACOES.CONSULTAR_ENTREGAS_EMAIL', N'Consultar entregas de e-mail', 'NOTIFICACOES',
        N'Acesso aos estados e às tentativas da fila transacional de e-mails.'
    WHERE NOT EXISTS (SELECT 1 FROM admin.Permissoes WITH (UPDLOCK,HOLDLOCK)
        WHERE Codigo = 'NOTIFICACOES.CONSULTAR_ENTREGAS_EMAIL');

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'notificacoes.EmailOutbox')
        AND name = N'IX_EmailOutbox_Monitoramento')
        CREATE INDEX IX_EmailOutbox_Monitoramento ON notificacoes.EmailOutbox (DataCriacao DESC, EmailOutboxId DESC)
            INCLUDE (TipoMensagem, StatusProcessamento, QuantidadeTentativas, DataAgendada, DataProximaTentativa, DataEnvio, DataFalha);

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
