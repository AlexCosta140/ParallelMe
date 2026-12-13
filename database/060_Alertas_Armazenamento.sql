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

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
