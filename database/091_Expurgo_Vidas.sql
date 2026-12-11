SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'seguranca.DesafiosIdentidadeExterna', N'U') IS NULL
    THROW 51002, N'Execute o script 090 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
IF OBJECT_ID(N'vidas.ExpurgosVida', N'U') IS NULL
BEGIN
    CREATE TABLE vidas.ExpurgosVida
    (
        VidaId uniqueidentifier NOT NULL CONSTRAINT PK_ExpurgosVida PRIMARY KEY,
        SolicitanteId uniqueidentifier NOT NULL,
        OperadorId uniqueidentifier NULL,
        Prazo datetime2(3) NOT NULL,
        ConcluidoEm datetime2(3) NOT NULL,
        Historias int NOT NULL,
        Memorias int NOT NULL,
        Conversas int NOT NULL,
        Arquivos int NOT NULL,
        CONSTRAINT FK_ExpurgosVida_Vida FOREIGN KEY (VidaId) REFERENCES vidas.Vidas (VidaId)
    );
    CREATE INDEX IX_ExpurgosVida_Solicitante ON vidas.ExpurgosVida (SolicitanteId, ConcluidoEm DESC);
END;

IF OBJECT_ID(N'vidas.ExpurgosVidaObjetos', N'U') IS NULL
    CREATE TABLE vidas.ExpurgosVidaObjetos
    (
        VidaId uniqueidentifier NOT NULL,
        ChaveNuvem uniqueidentifier NOT NULL,
        CONSTRAINT PK_ExpurgosVidaObjetos PRIMARY KEY (VidaId, ChaveNuvem),
        CONSTRAINT FK_ExpurgosVidaObjetos_Vida FOREIGN KEY (VidaId) REFERENCES vidas.ExpurgosVida (VidaId)
    );

INSERT admin.Permissoes (Codigo, Nome, Modulo, Descricao)
SELECT v.Codigo, v.Nome, 'PRIVACIDADE', v.Descricao FROM (VALUES
    ('PRIVACIDADE.CONSULTAR_EXPURGOS_VIDAS', N'Consultar expurgos de vidas', N'Consulta fila e comprovantes de expurgo.'),
    ('PRIVACIDADE.PROCESSAR_EXPURGOS_VIDAS', N'Processar expurgos de vidas', N'Processa exclusivamente solicitações vencidas e aptas.'))
    v(Codigo, Nome, Descricao)
WHERE NOT EXISTS (SELECT 1 FROM admin.Permissoes p WITH (UPDLOCK,HOLDLOCK) WHERE p.Codigo = v.Codigo);

    EXEC(N'CREATE OR ALTER VIEW vidas.FilaExpurgosVida AS
SELECT v.VidaId, v.ExclusaoSolicitadaPorUsuarioId AS SolicitanteId, v.SolicitacaoExclusaoEm AS SolicitadoEm,
    v.ExclusaoDefinitivaPrevistaEm AS Prazo,
    CASE WHEN v.ExclusaoDefinitivaPrevistaEm > SYSUTCDATETIME() THEN ''EM_RECUPERACAO''
        WHEN EXISTS (SELECT 1 FROM ia.Mensagens m JOIN ia.Conversas c ON c.ConversaId = m.ConversaId
            LEFT JOIN ia.Consumo g ON g.OperacaoId = m.CodigoOperacao
            WHERE c.VidaId = v.VidaId AND (m.StatusMensagem = 2 OR g.StatusConsumo = ''RESERVADO''))
            THEN ''GERACAO_EM_PROCESSAMENTO''
        WHEN EXISTS (SELECT 1 FROM armazenamento.VinculosArquivos l JOIN armazenamento.Arquivos a ON a.ArquivoId = l.ArquivoId
            WHERE l.VidaId = v.VidaId AND a.StatusArquivo <> ''EXCLUIDO''
                AND (a.StatusArquivo = ''PENDENTE'' OR a.ProvedorArmazenamento <> ''SQL_SERVER'')
                AND NOT EXISTS (SELECT 1 FROM armazenamento.VinculosArquivos outro
                    WHERE outro.ArquivoId = a.ArquivoId AND outro.VidaId <> v.VidaId AND outro.DataDesvinculo IS NULL))
            THEN ''ARQUIVO_REQUER_REVISAO''
        ELSE ''APTO'' END AS Estado
FROM vidas.Vidas v WHERE v.StatusVida = 3;');

    EXEC(N'CREATE OR ALTER PROCEDURE vidas.usp_ExpurgarVida
    @VidaId uniqueidentifier,
    @OperadorId uniqueidentifier = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @@TRANCOUNT <> 0 THROW 51003, ''O expurgo exige transação própria.'', 1;

    BEGIN TRY
        BEGIN TRANSACTION;
        IF @OperadorId IS NOT NULL AND (
            NOT EXISTS (SELECT 1 FROM admin.PermissaoAtiva(@OperadorId, ''PRIVACIDADE.CONSULTAR_EXPURGOS_VIDAS'')) OR
            NOT EXISTS (SELECT 1 FROM admin.PermissaoAtiva(@OperadorId, ''PRIVACIDADE.PROCESSAR_EXPURGOS_VIDAS'')))
        BEGIN
            ROLLBACK TRANSACTION;
            SELECT ''PROIBIDO'' AS [Value];
            RETURN;
        END;

        DECLARE @solicitante uniqueidentifier, @prazo datetime2(3), @agora datetime2(3) = SYSUTCDATETIME();
        SELECT @solicitante = ExclusaoSolicitadaPorUsuarioId, @prazo = ExclusaoDefinitivaPrevistaEm
        FROM vidas.Vidas WITH (UPDLOCK,HOLDLOCK) WHERE VidaId = @VidaId AND StatusVida = 3;
        IF EXISTS (SELECT 1 FROM vidas.ExpurgosVida WHERE VidaId = @VidaId)
        BEGIN
            COMMIT TRANSACTION;
            SELECT ''CONCLUIDO'' AS [Value];
            RETURN;
        END;

        DECLARE @estado varchar(32);
        SELECT @estado = Estado FROM vidas.FilaExpurgosVida WHERE VidaId = @VidaId;
        IF @solicitante IS NULL OR @estado IS NULL OR @estado <> ''APTO'' OR @prazo > @agora
        BEGIN
            ROLLBACK TRANSACTION;
            SELECT COALESCE(@estado, ''AUSENTE'') AS [Value];
            RETURN;
        END;

        DECLARE @conversas TABLE (Id uniqueidentifier PRIMARY KEY);
        DECLARE @mensagens TABLE (Id uniqueidentifier PRIMARY KEY);
        DECLARE @copias TABLE (Id uniqueidentifier PRIMARY KEY);
        DECLARE @historias TABLE (Id uniqueidentifier PRIMARY KEY);
        DECLARE @memorias TABLE (Id uniqueidentifier PRIMARY KEY);
        DECLARE @sugestoes TABLE (Id uniqueidentifier PRIMARY KEY);
        DECLARE @arquivos TABLE (Id uniqueidentifier PRIMARY KEY, Titular uniqueidentifier, Bytes bigint, Cobrado bit, ChaveNuvem uniqueidentifier NULL);
        INSERT @conversas SELECT ConversaId FROM ia.Conversas WHERE VidaId = @VidaId;
        INSERT @mensagens SELECT MensagemId FROM ia.Mensagens WHERE ConversaId IN (SELECT Id FROM @conversas);
        INSERT @copias SELECT CompartilhamentoId FROM ia.ConversaCompartilhamentos WHERE ConversaId IN (SELECT Id FROM @conversas);
        INSERT @historias SELECT HistoriaId FROM vidas.Historias WHERE VidaId = @VidaId;
        INSERT @memorias SELECT MemoriaId FROM memorias.Memorias WHERE VidaId = @VidaId;
        INSERT @sugestoes SELECT SugestaoMemoriaId FROM memorias.SugestoesMemoria WHERE VidaId = @VidaId;

        INSERT @arquivos
        SELECT a.ArquivoId, a.UsuarioProprietarioId, a.TamanhoBytes,
            CONVERT(bit, CASE WHEN a.StatusArquivo IN (''ATIVO'',''NA_LIXEIRA'') THEN 1 ELSE 0 END), c.ChaveNuvem
        FROM armazenamento.Arquivos a WITH (UPDLOCK,HOLDLOCK)
        LEFT JOIN armazenamento.ConteudosArquivos c WITH (UPDLOCK,HOLDLOCK) ON c.ArquivoId = a.ArquivoId
        WHERE a.StatusArquivo IN (''ATIVO'',''NA_LIXEIRA'',''FALHA'') AND a.ProvedorArmazenamento = ''SQL_SERVER''
            AND EXISTS (SELECT 1 FROM armazenamento.VinculosArquivos l WHERE l.ArquivoId = a.ArquivoId AND l.VidaId = @VidaId)
            AND NOT EXISTS (SELECT 1 FROM armazenamento.VinculosArquivos l WITH (UPDLOCK,HOLDLOCK)
                WHERE l.ArquivoId = a.ArquivoId AND l.VidaId <> @VidaId AND l.DataDesvinculo IS NULL);

        INSERT vidas.ExpurgosVida (VidaId, SolicitanteId, OperadorId, Prazo, ConcluidoEm, Historias, Memorias, Conversas, Arquivos)
        SELECT @VidaId, @solicitante, @OperadorId, @prazo, @agora, (SELECT COUNT(*) FROM @historias),
            (SELECT COUNT(*) FROM @memorias), (SELECT COUNT(*) FROM @conversas), (SELECT COUNT(*) FROM @arquivos);
        INSERT vidas.ExpurgosVidaObjetos (VidaId, ChaveNuvem)
        SELECT DISTINCT @VidaId, ChaveNuvem FROM @arquivos WHERE ChaveNuvem IS NOT NULL;

        -- O gatilho do armazenamento inclui os objetos externos na fila durável de exclusão.
        DELETE armazenamento.ConteudosArquivos WHERE ArquivoId IN (SELECT Id FROM @arquivos);
        UPDATE a SET StatusArquivo = ''EXCLUIDO'', DataExclusaoDefinitiva = @agora,
            NomeOriginal = N''Arquivo excluído'', NomeArmazenado = CONVERT(varchar(36), a.ArquivoId),
            Extensao = NULL, HashConteudo = NULL, Container = NULL,
            ChaveObjeto = CONCAT(''expurgado/'', CONVERT(varchar(36), a.ArquivoId)), ContentType = ''application/octet-stream''
        FROM armazenamento.Arquivos a JOIN @arquivos x ON x.Id = a.ArquivoId;
        UPDATE l SET StatusItem = ''EXCLUIDO_DEFINITIVAMENTE'', DataExclusaoDefinitiva = @agora
        FROM armazenamento.Lixeira l JOIN @arquivos x ON x.Id = l.ArquivoId WHERE l.StatusItem = ''NA_LIXEIRA'';
        DELETE armazenamento.VinculosArquivos WHERE VidaId = @VidaId OR ArquivoId IN (SELECT Id FROM @arquivos);
        UPDATE c SET EspacoUtilizadoBytes = CASE WHEN c.EspacoUtilizadoBytes >= x.Bytes THEN c.EspacoUtilizadoBytes - x.Bytes ELSE 0 END
        FROM armazenamento.CiclosArmazenamento c
        JOIN (SELECT Titular, SUM(Bytes) AS Bytes FROM @arquivos WHERE Cobrado = 1 GROUP BY Titular) x ON x.Titular = c.UsuarioId
        WHERE c.StatusCiclo = ''ATIVO'' AND c.FimCiclo > @agora;
        INSERT armazenamento.MovimentacoesEspaco (UsuarioId, ArquivoId, TipoMovimentacao, QuantidadeBytes)
        SELECT Titular, Id, ''EXPURGO'', Bytes FROM @arquivos WHERE Cobrado = 1;

        DELETE ia.MemoriasUtilizadasMensagem WHERE MensagemId IN (SELECT Id FROM @mensagens) OR MemoriaId IN (SELECT Id FROM @memorias);
        DELETE ia.MemoriasExcluidasConversa WHERE ConversaId IN (SELECT Id FROM @conversas) OR MemoriaId IN (SELECT Id FROM @memorias);
        DELETE memorias.SugestaoMemoriaFontes WHERE SugestaoMemoriaId IN (SELECT Id FROM @sugestoes)
            OR ConversaId IN (SELECT Id FROM @conversas) OR MensagemId IN (SELECT Id FROM @mensagens);
        DELETE ia.ConversaCompartilhamentoDestinatarios WHERE CompartilhamentoId IN (SELECT Id FROM @copias);
        DELETE ia.ConversaCompartilhamentoMensagens WHERE CompartilhamentoId IN (SELECT Id FROM @copias);
        DELETE ia.ConversaCompartilhamentos WHERE CompartilhamentoId IN (SELECT Id FROM @copias);
        DELETE ia.ConfiguracoesPersonalidadeEscopo WHERE VidaId = @VidaId OR ConversaId IN (SELECT Id FROM @conversas);
        DELETE ia.HistoricoPersonalidadeEscopo WHERE VidaId = @VidaId OR ConversaId IN (SELECT Id FROM @conversas);
        DELETE ia.Mensagens WHERE MensagemId IN (SELECT Id FROM @mensagens);
        DELETE ia.Conversas WHERE ConversaId IN (SELECT Id FROM @conversas);
        DELETE ia.PastasConversas WHERE VidaId = @VidaId;
        DELETE memorias.SugestoesMemoria WHERE SugestaoMemoriaId IN (SELECT Id FROM @sugestoes);
        DELETE memorias.MemoriaHistorico WHERE MemoriaId IN (SELECT Id FROM @memorias);
        DELETE memorias.Memorias WHERE MemoriaId IN (SELECT Id FROM @memorias);
        DELETE memorias.Categorias WHERE VidaId = @VidaId;
        DELETE vidas.HistoriasHistorico WHERE HistoriaId IN (SELECT Id FROM @historias);
        DELETE vidas.Historias WHERE HistoriaId IN (SELECT Id FROM @historias);
        DELETE vidas.CategoriasHistoria WHERE VidaId = @VidaId;

        -- Missões reais pertencem à conta, portanto a origem é desvinculada.
        UPDATE m SET AlternativaOrigemId = NULL, DataAlteracao = @agora
        FROM usuarios.MissoesReais m JOIN vidas.AlternativasBifurcacao a
            ON a.AlternativaId = m.AlternativaOrigemId AND a.UsuarioId = m.UsuarioId
        JOIN vidas.Bifurcacoes b ON b.BifurcacaoId = a.BifurcacaoId AND b.UsuarioId = a.UsuarioId WHERE b.VidaId = @VidaId;
        DELETE a FROM vidas.AlternativasBifurcacao a JOIN vidas.Bifurcacoes b
            ON b.BifurcacaoId = a.BifurcacaoId AND b.UsuarioId = a.UsuarioId WHERE b.VidaId = @VidaId;
        DELETE vidas.Bifurcacoes WHERE VidaId = @VidaId;

        UPDATE notificacoes.EmailOutbox SET DestinoCifrado = 0x, AssuntoCifrado = 0x, CorpoCifrado = 0x,
            CodigoUltimaFalha = NULL, MensagemUltimaFalha = NULL, DataAlteracao = @agora,
            StatusProcessamento = CASE WHEN StatusProcessamento IN (''PENDENTE'',''PROCESSANDO'')
                THEN ''CANCELADO'' ELSE StatusProcessamento END
        WHERE TipoMensagem = ''CONVITE_VIDA'' AND EmailOutboxId IN (SELECT ConviteId FROM vidas.Convites WHERE VidaId = @VidaId);
        UPDATE vidas.ParticipantesHistorico SET EmailAfetado = NULL, DadosEvento = NULL, ConviteId = NULL
        WHERE VidaId = @VidaId;
        DELETE vidas.Convites WHERE VidaId = @VidaId;
        DELETE vidas.Participantes WHERE VidaId = @VidaId;
        UPDATE vidas.Vidas SET Nome = N''Vida excluída'', Descricao = NULL, ImagemCapaUrl = NULL, Icone = NULL,
            Cor = NULL, CategoriaVidaId = NULL, StatusVida = 4, DataAlteracao = @agora
        WHERE VidaId = @VidaId;

        COMMIT TRANSACTION;
        SELECT ''CONCLUIDO'' AS [Value];
    END TRY
    BEGIN CATCH
        IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;');
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
