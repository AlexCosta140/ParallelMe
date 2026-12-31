SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'db_a0c00f_parallelme')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'suporte.MetasAtendimento', N'U') IS NULL
    BEGIN
        CREATE TABLE suporte.MetasAtendimento
        (
            Versao bigint IDENTITY NOT NULL CONSTRAINT PK_MetasAtendimento PRIMARY KEY,
            CategoriaId smallint NOT NULL,
            OperadorId uniqueidentifier NOT NULL,
            VigenteEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            Ativa bit NOT NULL,
            MinutosResposta int NULL,
            MinutosResolucao int NULL,
            CONSTRAINT FK_MetasAtendimento_Categoria FOREIGN KEY (CategoriaId)
                REFERENCES suporte.Categorias (CategoriaSuporteId) ON DELETE CASCADE,
            CONSTRAINT FK_MetasAtendimento_Operador FOREIGN KEY (OperadorId) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT CK_MetasAtendimento_Prazos CHECK (
                (Ativa = 0 AND MinutosResposta IS NULL AND MinutosResolucao IS NULL) OR
                (Ativa = 1 AND MinutosResposta IS NOT NULL AND MinutosResolucao IS NOT NULL
                    AND MinutosResposta BETWEEN 1 AND 43200 AND MinutosResolucao BETWEEN MinutosResposta AND 43200))
        );
        CREATE INDEX IX_MetasAtendimento_Categoria_Vigencia ON suporte.MetasAtendimento (CategoriaId, VigenteEm DESC, Versao DESC)
            INCLUDE (Ativa, MinutosResposta, MinutosResolucao);
    END;

    EXEC(N'CREATE OR ALTER VIEW suporte.PrazosChamados AS
        SELECT c.ChamadoId, c.UsuarioSolicitanteId, c.NumeroProtocolo, c.CategoriaSuporteId AS CategoriaId,
            s.Codigo AS Status, c.DataCriacao, prazos.RespostaAte, prazos.ResolucaoAte, resposta.CriadaEm AS RespondidoEm,
            COALESCE(resolucao.ResolvidoEm, c.DataResolucao) AS ResolvidoEm
        FROM suporte.Chamados c
        JOIN suporte.StatusChamado s ON s.StatusChamadoId = c.StatusChamadoId
        OUTER APPLY (
            SELECT TOP (1) Ativa, MinutosResposta, MinutosResolucao
            FROM suporte.MetasAtendimento m WHERE m.CategoriaId = c.CategoriaSuporteId AND m.VigenteEm <= c.DataCriacao
            ORDER BY m.VigenteEm DESC, m.Versao DESC
        ) meta
        CROSS APPLY (VALUES (CASE WHEN meta.Ativa = 1 THEN DATEADD(minute, meta.MinutosResposta, c.DataCriacao) END,
            CASE WHEN meta.Ativa = 1 THEN DATEADD(minute, meta.MinutosResolucao, c.DataCriacao) END)) prazos(RespostaAte, ResolucaoAte)
        OUTER APPLY (
            SELECT MIN(m.DataCriacao) AS CriadaEm FROM suporte.MensagensChamado m
            WHERE m.ChamadoId = c.ChamadoId AND m.TipoAutor = ''SUPORTE'' AND m.NotaInterna = 0
        ) resposta
        OUTER APPLY (
            SELECT MIN(h.DataEvento) AS ResolvidoEm FROM suporte.HistoricoChamado h
            JOIN suporte.StatusChamado st ON st.StatusChamadoId = h.StatusNovoId AND st.Codigo = ''RESOLVIDO''
            WHERE h.ChamadoId = c.ChamadoId
        ) resolucao;');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
