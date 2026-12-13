SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'notificacoes.DestinosPush', N'V') IS NULL OR OBJECT_ID(N'notificacoes.EventosCotaEmail', N'V') IS NULL
    THROW 51002, N'Aplique os scripts anteriores de e-mail e push.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'notificacoes.HistoricoPreferenciasUsuario', N'U') IS NULL
    BEGIN
        CREATE TABLE notificacoes.HistoricoPreferenciasUsuario
        (
            EventoId bigint IDENTITY NOT NULL PRIMARY KEY,
            UsuarioId uniqueidentifier NOT NULL,
            TipoNotificacaoId int NOT NULL,
            CanalNotificacaoId tinyint NOT NULL,
            Anterior bit NULL,
            Atual bit NULL,
            AlteradoEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            CONSTRAINT FK_HistoricoPreferencias_Usuario FOREIGN KEY (UsuarioId) REFERENCES usuarios.Usuarios (UsuarioId) ON DELETE CASCADE,
            CONSTRAINT FK_HistoricoPreferencias_Tipo FOREIGN KEY (TipoNotificacaoId) REFERENCES notificacoes.Tipos (TipoNotificacaoId) ON DELETE CASCADE,
            CONSTRAINT FK_HistoricoPreferencias_Canal FOREIGN KEY (CanalNotificacaoId) REFERENCES notificacoes.Canais (CanalNotificacaoId) ON DELETE CASCADE
        );
        CREATE INDEX IX_HistoricoPreferencias_UsuarioCanal ON notificacoes.HistoricoPreferenciasUsuario (UsuarioId, CanalNotificacaoId, EventoId DESC);
    END;

    EXEC(N'CREATE OR ALTER TRIGGER notificacoes.TR_PreferenciasUsuario_Historico ON notificacoes.PreferenciasUsuario
    AFTER INSERT, UPDATE, DELETE AS
    BEGIN
        SET NOCOUNT ON;
        INSERT notificacoes.HistoricoPreferenciasUsuario (UsuarioId, TipoNotificacaoId, CanalNotificacaoId, Anterior, Atual)
        SELECT COALESCE(i.UsuarioId, d.UsuarioId), COALESCE(i.TipoNotificacaoId, d.TipoNotificacaoId),
            COALESCE(i.CanalNotificacaoId, d.CanalNotificacaoId), d.Habilitada, i.Habilitada
        FROM inserted i FULL JOIN deleted d ON i.UsuarioId = d.UsuarioId AND i.TipoNotificacaoId = d.TipoNotificacaoId
            AND i.CanalNotificacaoId = d.CanalNotificacaoId
        WHERE i.Habilitada IS NULL OR d.Habilitada IS NULL OR i.Habilitada <> d.Habilitada;
    END;');

    EXEC(N'CREATE OR ALTER FUNCTION notificacoes.PreferenciasCanal(@Usuario uniqueidentifier, @Canal varchar(20))
    RETURNS TABLE AS RETURN (
        SELECT t.TipoNotificacaoId, c.CanalNotificacaoId, t.Codigo AS Tipo, t.Nome, g.Codigo AS Categoria,
            g.Nome AS NomeCategoria, g.OrdemExibicao, t.Descricao, e.Habilitado AS Disponivel,
            CONVERT(bit, CASE WHEN e.Obrigatorio = 1 OR t.Obrigatoria = 1 THEN 1 ELSE 0 END) AS Obrigatorio,
            p.Habilitada AS Preferencia,
            CONVERT(bit, CASE WHEN e.Habilitado = 0 THEN 0 WHEN e.Obrigatorio = 1 OR t.Obrigatoria = 1 THEN 1
                ELSE COALESCE(p.Habilitada, CASE WHEN c.Codigo = ''EMAIL'' THEN 0 ELSE 1 END) END) AS Efetiva
        FROM notificacoes.ConfiguracoesEventos e
        JOIN notificacoes.Canais c ON c.CanalNotificacaoId = e.CanalNotificacaoId AND c.Codigo = @Canal AND c.Ativo = 1
        JOIN notificacoes.Tipos t ON t.TipoNotificacaoId = e.TipoNotificacaoId AND t.Ativo = 1
        JOIN notificacoes.Categorias g ON g.CategoriaNotificacaoId = t.CategoriaNotificacaoId AND g.Ativa = 1
        LEFT JOIN notificacoes.PreferenciasUsuario p ON p.UsuarioId = @Usuario AND p.TipoNotificacaoId = e.TipoNotificacaoId
            AND p.CanalNotificacaoId = e.CanalNotificacaoId
        WHERE c.Codigo <> ''EMAIL'' OR EXISTS (
            SELECT 1 FROM notificacoes.EventosCotaEmail x WHERE x.TipoNotificacaoId = t.TipoNotificacaoId
                AND x.CanalNotificacaoId = c.CanalNotificacaoId)
    );');

    EXEC(N'CREATE OR ALTER PROCEDURE notificacoes.usp_AlterarPreferenciasCanal
        @Usuario uniqueidentifier, @Canal varchar(20), @Tipo varchar(80) = NULL,
        @Categoria varchar(40) = NULL, @Habilitada bit = NULL
    AS
    BEGIN
        SET NOCOUNT ON;
        IF @@TRANCOUNT = 0 THROW 51000, N''A alteração requer uma transação.'', 1;
        IF (@Tipo IS NULL AND @Categoria IS NULL) OR (@Tipo IS NOT NULL AND @Categoria IS NOT NULL)
            THROW 51001, N''Informe um tipo ou uma categoria.'', 1;

        IF NOT EXISTS (SELECT 1 FROM usuarios.Usuarios WITH (UPDLOCK,HOLDLOCK)
            WHERE UsuarioId = @Usuario AND StatusConta = 2 AND EmailConfirmado = 1)
        BEGIN
            SELECT -1 AS Resultado, 0 AS Alteradas;
            RETURN;
        END;

        DECLARE @eventos TABLE (TipoId int PRIMARY KEY, CanalId tinyint, Disponivel bit, Obrigatorio bit);
        INSERT @eventos (TipoId, CanalId, Disponivel, Obrigatorio)
        SELECT TipoNotificacaoId, CanalNotificacaoId, Disponivel, Obrigatorio
        FROM notificacoes.PreferenciasCanal(@Usuario, @Canal)
        WHERE (@Tipo IS NULL OR Tipo = @Tipo) AND (@Categoria IS NULL OR Categoria = @Categoria);

        IF NOT EXISTS (SELECT 1 FROM @eventos)
        BEGIN
            SELECT -1 AS Resultado, 0 AS Alteradas;
            RETURN;
        END;
        IF @Tipo IS NOT NULL AND EXISTS (SELECT 1 FROM @eventos WHERE Disponivel = 0 OR Obrigatorio = 1)
        BEGIN
            SELECT -2 AS Resultado, 0 AS Alteradas;
            RETURN;
        END;

        DELETE @eventos WHERE Disponivel = 0 OR Obrigatorio = 1;
        DECLARE @alteradas int = 0;
        IF @Habilitada IS NULL
        BEGIN
            DELETE p FROM notificacoes.PreferenciasUsuario p JOIN @eventos e
                ON e.TipoId = p.TipoNotificacaoId AND e.CanalId = p.CanalNotificacaoId
            WHERE p.UsuarioId = @Usuario;
            SET @alteradas = @@ROWCOUNT;
        END
        ELSE
        BEGIN
            UPDATE p SET Habilitada = @Habilitada, DataAlteracao = SYSUTCDATETIME()
            FROM notificacoes.PreferenciasUsuario p JOIN @eventos e
                ON e.TipoId = p.TipoNotificacaoId AND e.CanalId = p.CanalNotificacaoId
            WHERE p.UsuarioId = @Usuario AND p.Habilitada <> @Habilitada;
            SET @alteradas = @@ROWCOUNT;

            INSERT notificacoes.PreferenciasUsuario (UsuarioId, TipoNotificacaoId, CanalNotificacaoId, Habilitada)
            SELECT @Usuario, e.TipoId, e.CanalId, @Habilitada FROM @eventos e
            WHERE NOT EXISTS (SELECT 1 FROM notificacoes.PreferenciasUsuario p
                WHERE p.UsuarioId = @Usuario AND p.TipoNotificacaoId = e.TipoId AND p.CanalNotificacaoId = e.CanalId);
            SET @alteradas += @@ROWCOUNT;
        END;
        SELECT 0 AS Resultado, @alteradas AS Alteradas;
    END;');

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
        AND s.DataExpiracao > SYSUTCDATETIME() AND (e.Obrigatorio = 1 OR t.Obrigatoria = 1 OR COALESCE(p.Habilitada, 1) = 1);');

    EXEC(N'CREATE OR ALTER VIEW notificacoes.DestinosAlertasCotaEmail AS
    SELECT n.NotificacaoId, n.UsuarioId, u.Email, n.Titulo, n.Mensagem, n.DataCriacao,
        CASE WHEN n.DataExpiracao < DATEADD(hour, 24, n.DataCriacao) THEN n.DataExpiracao
            ELSE DATEADD(hour, 24, n.DataCriacao) END AS DataExpiracao
    FROM notificacoes.Notificacoes n
    JOIN notificacoes.EventosCotaEmail e ON e.TipoNotificacaoId = n.TipoNotificacaoId AND e.Habilitado = 1
    JOIN notificacoes.Tipos t ON t.TipoNotificacaoId = e.TipoNotificacaoId
    JOIN notificacoes.ConfiguracoesEventos c ON c.TipoNotificacaoId = e.TipoNotificacaoId AND c.CanalNotificacaoId = e.CanalNotificacaoId
    LEFT JOIN notificacoes.PreferenciasUsuario p ON p.UsuarioId = n.UsuarioId AND p.TipoNotificacaoId = e.TipoNotificacaoId
        AND p.CanalNotificacaoId = e.CanalNotificacaoId AND p.Habilitada = 1 AND p.DataAlteracao <= n.DataCriacao
    JOIN usuarios.Usuarios u ON u.UsuarioId = n.UsuarioId AND u.StatusConta = 2 AND u.EmailConfirmado = 1
    WHERE n.EntidadeTipo = ''ARMAZENAMENTO'' AND (p.UsuarioId IS NOT NULL OR t.Obrigatoria = 1 OR c.Obrigatorio = 1);');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
