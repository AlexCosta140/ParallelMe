SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev',N'ParallelMe_Test',N'db_a0c00f_parallelme')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
BEGIN TRY
    BEGIN TRANSACTION;
    IF OBJECT_ID(N'usuarios.LembretesMissoes', N'U') IS NULL
    BEGIN
        CREATE TABLE usuarios.LembretesMissoes
        (
            LembreteId uniqueidentifier NOT NULL CONSTRAINT PK_LembretesMissoes PRIMARY KEY,
            MissaoId uniqueidentifier NOT NULL,
            AgendadoEm datetime2(3) NOT NULL,
            Situacao varchar(12) NOT NULL DEFAULT 'PENDENTE',
            FinalizadoEm datetime2(3) NULL,
            Versao rowversion NOT NULL,
            CONSTRAINT FK_LembretesMissoes_Missao FOREIGN KEY (MissaoId) REFERENCES usuarios.MissoesReais(MissaoId) ON DELETE CASCADE,
            CONSTRAINT CK_LembretesMissoes_Situacao CHECK (
                (Situacao = 'PENDENTE' AND FinalizadoEm IS NULL)
                OR (Situacao IN ('ENTREGUE','CANCELADO','IGNORADO') AND FinalizadoEm IS NOT NULL))
        );
        CREATE INDEX IX_LembretesMissoes_Despacho ON usuarios.LembretesMissoes(Situacao, AgendadoEm, LembreteId) INCLUDE (MissaoId);
        CREATE INDEX IX_LembretesMissoes_Missao ON usuarios.LembretesMissoes(MissaoId, AgendadoEm, LembreteId);
    END;
    IF NOT EXISTS (SELECT 1 FROM notificacoes.Categorias WHERE Codigo = 'MISSOES')
        INSERT notificacoes.Categorias (Codigo, Nome, OrdemExibicao) VALUES ('MISSOES', N'Missões reais', 100);
    IF NOT EXISTS (SELECT 1 FROM notificacoes.Tipos WHERE Codigo = 'LEMBRETE_MISSAO')
        INSERT notificacoes.Tipos (CategoriaNotificacaoId, Codigo, Nome, PrioridadePadrao)
        SELECT CategoriaNotificacaoId, 'LEMBRETE_MISSAO', N'Lembrete de missão', 'NORMAL'
        FROM notificacoes.Categorias WHERE Codigo = 'MISSOES';
    INSERT notificacoes.ConfiguracoesEventos (TipoNotificacaoId, CanalNotificacaoId, Habilitado, Obrigatorio)
    SELECT t.TipoNotificacaoId, c.CanalNotificacaoId, 1, 0
    FROM notificacoes.Tipos t CROSS JOIN notificacoes.Canais c
    WHERE t.Codigo = 'LEMBRETE_MISSAO' AND c.Codigo = 'APP'
        AND NOT EXISTS (SELECT 1 FROM notificacoes.ConfiguracoesEventos e
            WHERE e.TipoNotificacaoId = t.TipoNotificacaoId AND e.CanalNotificacaoId = c.CanalNotificacaoId);
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
