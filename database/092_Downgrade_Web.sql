SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'vidas.ExpurgosVida', N'U') IS NULL
    THROW 51002, N'Execute o script 091 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF COL_LENGTH(N'assinaturas.AlteracoesAgendadas', N'CanalWeb') IS NULL
    BEGIN
        ALTER TABLE assinaturas.AlteracoesAgendadas ADD CanalWeb bit NOT NULL
            CONSTRAINT DF_AlteracoesAgendadas_CanalWeb DEFAULT (0);
        EXEC(N'CREATE UNIQUE INDEX UX_AlteracoesAgendadas_WebPendente ON assinaturas.AlteracoesAgendadas (AssinaturaId)
            WHERE CanalWeb = 1 AND StatusAlteracao = ''AGENDADA'';');
    END;
    IF COL_LENGTH(N'pagamentos.Transacoes', N'AlteracaoPlanoId') IS NULL
    BEGIN
        ALTER TABLE pagamentos.Transacoes ADD AlteracaoPlanoId uniqueidentifier NULL
            CONSTRAINT FK_Transacoes_AlteracaoPlano REFERENCES assinaturas.AlteracoesAgendadas (AlteracaoAgendadaId);
        EXEC(N'CREATE INDEX IX_Transacoes_AlteracaoPlano ON pagamentos.Transacoes (AlteracaoPlanoId, StatusTransacao)
            WHERE AlteracaoPlanoId IS NOT NULL;');
    END;

    INSERT admin.Permissoes (Codigo, Nome, Modulo, Descricao)
    SELECT 'COMERCIAL.CONSULTAR_MUDANCAS_PLANO', N'Consultar mudanças de plano', 'COMERCIAL',
        N'Consulta alterações Web e pagamentos relacionados.'
    WHERE NOT EXISTS (SELECT 1 FROM admin.Permissoes WITH (UPDLOCK,HOLDLOCK)
        WHERE Codigo = 'COMERCIAL.CONSULTAR_MUDANCAS_PLANO');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
