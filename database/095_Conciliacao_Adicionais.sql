SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'assinaturas.ComprasVagasWeb', N'U') IS NULL
    THROW 51002, N'Execute o script 094 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'pagamentos.ConciliacoesAdicionais', N'U') IS NULL
    BEGIN
        CREATE TABLE pagamentos.ConciliacoesAdicionais
        (
            TransacaoId uniqueidentifier NOT NULL CONSTRAINT PK_ConciliacoesAdicionais PRIMARY KEY,
            AbertaEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            OperadorId uniqueidentifier NULL,
            VersaoRegistro rowversion NOT NULL,
            CONSTRAINT FK_ConciliacoesAdicionais_Transacao FOREIGN KEY (TransacaoId) REFERENCES pagamentos.Transacoes (TransacaoId),
            CONSTRAINT FK_ConciliacoesAdicionais_Operador FOREIGN KEY (OperadorId) REFERENCES usuarios.Usuarios (UsuarioId)
        );
        CREATE INDEX IX_ConciliacoesAdicionais_Data ON pagamentos.ConciliacoesAdicionais (AbertaEm, TransacaoId);
    END;

    IF OBJECT_ID(N'pagamentos.EventosConciliacaoAdicional', N'U') IS NULL
    BEGIN
        CREATE TABLE pagamentos.EventosConciliacaoAdicional
        (
            EventoId bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_EventosConciliacaoAdicional PRIMARY KEY,
            TransacaoId uniqueidentifier NOT NULL,
            OperadorId uniqueidentifier NOT NULL,
            Tipo varchar(12) NOT NULL,
            Anotacao nvarchar(500) NULL,
            ChaveAnotacao uniqueidentifier NULL,
            CriadoEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            CONSTRAINT FK_EventosConciliacaoAdicional_Caso FOREIGN KEY (TransacaoId)
                REFERENCES pagamentos.ConciliacoesAdicionais (TransacaoId),
            CONSTRAINT FK_EventosConciliacaoAdicional_Operador FOREIGN KEY (OperadorId) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT CK_EventosConciliacaoAdicional_Tipo CHECK (
                (Tipo IN ('ASSUMIU','LIBEROU') AND Anotacao IS NULL AND ChaveAnotacao IS NULL) OR
                (Tipo = 'ANOTACAO' AND Anotacao IS NOT NULL AND ChaveAnotacao IS NOT NULL))
        );
        CREATE INDEX IX_EventosConciliacaoAdicional_Caso ON pagamentos.EventosConciliacaoAdicional (TransacaoId, EventoId DESC);
    END;

    ;WITH existentes AS (
        SELECT TransacaoId, ConfirmadaEm FROM armazenamento.ComprasEspacoWeb WHERE Estado = 'SEM_COTA'
        UNION ALL
        SELECT TransacaoId, ConfirmadaEm FROM assinaturas.ComprasVagasWeb WHERE Estado = 'SEM_VAGAS'
    )
    INSERT pagamentos.ConciliacoesAdicionais (TransacaoId, AbertaEm)
    SELECT e.TransacaoId, COALESCE(e.ConfirmadaEm, SYSUTCDATETIME()) FROM existentes e
    WHERE NOT EXISTS (SELECT 1 FROM pagamentos.ConciliacoesAdicionais c WITH (UPDLOCK,HOLDLOCK) WHERE c.TransacaoId = e.TransacaoId);

    INSERT admin.Permissoes (Codigo, Nome, Modulo, Descricao)
    SELECT v.Codigo, v.Nome, 'FINANCEIRO', N'Conciliação de adicionais pagos sem benefício.'
    FROM (VALUES ('FINANCEIRO.CONSULTAR_CONCILIACAO_ADICIONAIS', N'Consultar conciliação de adicionais'),
        ('FINANCEIRO.GERIR_CONCILIACAO_ADICIONAIS', N'Gerir conciliação de adicionais')) v(Codigo, Nome)
    WHERE NOT EXISTS (SELECT 1 FROM admin.Permissoes p WITH (UPDLOCK,HOLDLOCK) WHERE p.Codigo = v.Codigo);

    EXEC(N'CREATE OR ALTER VIEW pagamentos.SituacaoConciliacoesAdicionais AS
        SELECT c.TransacaoId, t.UsuarioId, t.TipoOrigem, t.Valor, t.Moeda, c.AbertaEm, c.OperadorId, c.VersaoRegistro,
            CASE WHEN t.StatusTransacao = ''ESTORNADA'' THEN ''RESOLVIDA''
                WHEN r.StatusReembolso IN (''SOLICITADO'',''PROCESSANDO'') THEN ''EM_ESTORNO''
                WHEN r.StatusReembolso IN (''CANCELADO'',''RECUSADO'',''ERRO'') THEN ''ESTORNO_FALHOU''
                WHEN c.OperadorId IS NOT NULL THEN ''EM_ANALISE'' ELSE ''PENDENTE'' END AS Estado
        FROM pagamentos.ConciliacoesAdicionais c
        JOIN pagamentos.Transacoes t ON t.TransacaoId = c.TransacaoId
        OUTER APPLY (SELECT TOP (1) StatusReembolso FROM pagamentos.Reembolsos
            WHERE TransacaoId = c.TransacaoId
            ORDER BY CASE WHEN StatusReembolso IN (''SOLICITADO'',''PROCESSANDO'') THEN 0 ELSE 1 END,
                DataSolicitacao DESC, ReembolsoId DESC) r;');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
