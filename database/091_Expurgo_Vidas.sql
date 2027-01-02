SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe', N'db_a0c00f_parallelme')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'vidas.Vidas', N'U') IS NULL
    OR OBJECT_ID(N'admin.Permissoes', N'U') IS NULL
    OR OBJECT_ID(N'ia.Mensagens', N'U') IS NULL
    OR OBJECT_ID(N'ia.Conversas', N'U') IS NULL
    OR OBJECT_ID(N'ia.Consumo', N'U') IS NULL
    OR OBJECT_ID(N'armazenamento.VinculosArquivos', N'U') IS NULL
    OR OBJECT_ID(N'armazenamento.Arquivos', N'U') IS NULL
    THROW 51002, N'Complete os esquemas de vidas, administração, IA e armazenamento antes do expurgo de vidas.', 1;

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

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
