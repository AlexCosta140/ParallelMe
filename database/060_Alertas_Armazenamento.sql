SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'armazenamento.CiclosArmazenamento', N'U') IS NULL
    OR OBJECT_ID(N'notificacoes.ConfiguracoesEventos', N'U') IS NULL
    THROW 51002, N'Execute os scripts dos módulos de notificações e armazenamento primeiro.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF NOT EXISTS (SELECT 1 FROM notificacoes.Categorias WHERE Codigo = 'ARMAZENAMENTO')
        INSERT notificacoes.Categorias (Codigo, Nome, OrdemExibicao)
        VALUES ('ARMAZENAMENTO', N'Armazenamento', 9);

    INSERT notificacoes.Tipos (CategoriaNotificacaoId, Codigo, Nome, PrioridadePadrao)
    SELECT c.CategoriaNotificacaoId, v.Codigo, v.Nome, v.Prioridade
    FROM notificacoes.Categorias c
    CROSS JOIN (VALUES
        ('ARMAZENAMENTO_70', N'Armazenamento em 70%', 'NORMAL'),
        ('ARMAZENAMENTO_85', N'Armazenamento em 85%', 'NORMAL'),
        ('ARMAZENAMENTO_95', N'Armazenamento em 95%', 'ALTA'),
        ('ARMAZENAMENTO_100', N'Limite de armazenamento atingido', 'ALTA')
    ) v(Codigo, Nome, Prioridade)
    WHERE c.Codigo = 'ARMAZENAMENTO'
        AND NOT EXISTS (SELECT 1 FROM notificacoes.Tipos t WHERE t.Codigo = v.Codigo);

    INSERT notificacoes.ConfiguracoesEventos (TipoNotificacaoId, CanalNotificacaoId)
    SELECT t.TipoNotificacaoId, c.CanalNotificacaoId
    FROM notificacoes.Tipos t CROSS JOIN notificacoes.Canais c
    WHERE t.Codigo IN ('ARMAZENAMENTO_70','ARMAZENAMENTO_85','ARMAZENAMENTO_95','ARMAZENAMENTO_100')
        AND c.Codigo = 'APP'
        AND NOT EXISTS (SELECT 1 FROM notificacoes.ConfiguracoesEventos e
            WHERE e.TipoNotificacaoId = t.TipoNotificacaoId AND e.CanalNotificacaoId = c.CanalNotificacaoId);

    EXEC(N'CREATE OR ALTER PROCEDURE armazenamento.usp_ProcessarAlertasCota
        @Agora datetime2(3)
    AS
    BEGIN
        SET NOCOUNT ON;
        SET XACT_ABORT ON;
        IF @@TRANCOUNT = 0 THROW 51003, N''Execute dentro de uma transação.'', 1;

        DECLARE @bloqueio int;
        EXEC @bloqueio = sys.sp_getapplock @Resource = N''armazenamento:alertas-cota'',
            @LockMode = N''Exclusive'', @LockOwner = N''Transaction'', @LockTimeout = 0;
        IF @bloqueio = -1 RETURN;
        IF @bloqueio < 0 THROW 51004, N''Não foi possível bloquear os alertas de cota.'', 1;

        INSERT notificacoes.Notificacoes
            (UsuarioId, TipoNotificacaoId, Titulo, Mensagem, Prioridade, EntidadeTipo, ChaveIdempotencia)
        SELECT TOP (200) c.UsuarioId, t.TipoNotificacaoId, t.Nome,
            CASE WHEN faixa.Percentual = 100 THEN N''Você atingiu o limite do seu espaço de armazenamento.''
                ELSE CONCAT(N''O uso do seu espaço de armazenamento atingiu '', faixa.Percentual, N''% da cota.'') END,
            t.PrioridadePadrao, ''ARMAZENAMENTO'', evento.Chave
        FROM armazenamento.CiclosArmazenamento c
        JOIN usuarios.Usuarios u ON u.UsuarioId = c.UsuarioId AND u.StatusConta = 2 AND u.EmailConfirmado = 1
        CROSS JOIN (VALUES (70), (85), (95), (100)) faixa(Percentual)
        CROSS APPLY (VALUES (
            CONVERT(decimal(24,0), c.CotaPlanoBytes) + CONVERT(decimal(24,0), c.CotaAdicionalBytes),
            CONCAT(''armazenamento:cota:'', c.CicloArmazenamentoId, '':'', faixa.Percentual)
        )) evento(Cota, Chave)
        JOIN notificacoes.Tipos t ON t.Codigo = CONCAT(''ARMAZENAMENTO_'', faixa.Percentual) AND t.Ativo = 1
        JOIN notificacoes.ConfiguracoesEventos e ON e.TipoNotificacaoId = t.TipoNotificacaoId AND e.Habilitado = 1
        JOIN notificacoes.Canais canal ON canal.CanalNotificacaoId = e.CanalNotificacaoId
            AND canal.Codigo = ''APP'' AND canal.Ativo = 1
        LEFT JOIN notificacoes.PreferenciasUsuario p ON p.UsuarioId = c.UsuarioId
            AND p.TipoNotificacaoId = t.TipoNotificacaoId AND p.CanalNotificacaoId = canal.CanalNotificacaoId
        WHERE c.StatusCiclo = ''ATIVO'' AND c.InicioCiclo <= @Agora AND c.FimCiclo > @Agora
            AND evento.Cota > 0
            AND CONVERT(decimal(24,0), c.EspacoUtilizadoBytes) * 100 >= evento.Cota * faixa.Percentual
            AND (e.Obrigatorio = 1 OR t.Obrigatoria = 1 OR COALESCE(p.Habilitada, 1) = 1)
            AND NOT EXISTS (SELECT 1 FROM notificacoes.Notificacoes n
                WHERE n.UsuarioId = c.UsuarioId AND n.ChaveIdempotencia = evento.Chave)
        ORDER BY c.CicloArmazenamentoId, faixa.Percentual DESC;
    END');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
