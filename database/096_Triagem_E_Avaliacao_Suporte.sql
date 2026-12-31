SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'db_a0c00f_parallelme')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'suporte.Chamados', N'U') IS NULL OR OBJECT_ID(N'admin.PermissaoAtiva', N'IF') IS NULL
    THROW 51002, N'Aplique os scripts anteriores de suporte e administração.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'suporte.AtribuicoesChamado', N'U') IS NULL
    BEGIN
        CREATE TABLE suporte.AtribuicoesChamado
        (
            AtribuicaoId bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_AtribuicoesChamado PRIMARY KEY,
            ChamadoId uniqueidentifier NOT NULL,
            OperadorId uniqueidentifier NOT NULL,
            ResponsavelAnteriorId uniqueidentifier NULL,
            ResponsavelId uniqueidentifier NULL,
            DataEvento datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            CONSTRAINT FK_AtribuicoesChamado_Chamado FOREIGN KEY (ChamadoId)
                REFERENCES suporte.Chamados (ChamadoId) ON DELETE CASCADE,
            CONSTRAINT FK_AtribuicoesChamado_Operador FOREIGN KEY (OperadorId) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT FK_AtribuicoesChamado_Anterior FOREIGN KEY (ResponsavelAnteriorId) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT FK_AtribuicoesChamado_Responsavel FOREIGN KEY (ResponsavelId) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT CK_AtribuicoesChamado_Alteracao CHECK (
                (ResponsavelAnteriorId IS NULL AND ResponsavelId IS NOT NULL) OR
                (ResponsavelAnteriorId IS NOT NULL AND ResponsavelId IS NULL) OR
                (ResponsavelAnteriorId IS NOT NULL AND ResponsavelId IS NOT NULL AND ResponsavelAnteriorId <> ResponsavelId))
        );
        CREATE INDEX IX_AtribuicoesChamado_Historico ON suporte.AtribuicoesChamado (ChamadoId, AtribuicaoId DESC)
            INCLUDE (ResponsavelId);
    END;

    IF OBJECT_ID(N'suporte.AvaliacoesChamado', N'U') IS NULL
    BEGIN
        CREATE TABLE suporte.AvaliacoesChamado
        (
            ChamadoId uniqueidentifier NOT NULL CONSTRAINT PK_AvaliacoesChamado PRIMARY KEY,
            Estrelas int NOT NULL CONSTRAINT CK_AvaliacoesChamado_Estrelas CHECK (Estrelas BETWEEN 1 AND 5),
            AvaliadoEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            CONSTRAINT FK_AvaliacoesChamado_Chamado FOREIGN KEY (ChamadoId)
                REFERENCES suporte.Chamados (ChamadoId) ON DELETE CASCADE
        );
        CREATE INDEX IX_AvaliacoesChamado_Data ON suporte.AvaliacoesChamado (AvaliadoEm) INCLUDE (Estrelas);
    END;

    IF NOT EXISTS (SELECT 1 FROM admin.Permissoes WITH (UPDLOCK,HOLDLOCK) WHERE Codigo = 'SUPORTE.GERIR_FILA')
        INSERT admin.Permissoes (Codigo, Nome, Modulo, Descricao)
        VALUES ('SUPORTE.GERIR_FILA', N'Gerir fila de suporte', 'SUPORTE',
            N'Transferir e liberar chamados de outros atendentes e consultar avaliações agregadas.');

    EXEC(N'CREATE OR ALTER VIEW suporte.FilaAtendimento AS
        SELECT c.ChamadoId, c.NumeroProtocolo, c.UsuarioSolicitanteId, c.Assunto, c.DescricaoInicial,
            s.Codigo AS Status, c.DataAtualizacao, a.ResponsavelId,
            CASE WHEN a.ResponsavelId IS NULL OR p.Permitido IS NULL THEN CAST(1 AS bit) ELSE CAST(0 AS bit) END AS SemAtendente,
            COALESCE(a.AtribuicaoId, CONVERT(bigint, 0)) AS VersaoAtribuicao
        FROM suporte.Chamados c
        JOIN suporte.StatusChamado s ON s.StatusChamadoId = c.StatusChamadoId
        OUTER APPLY (
            SELECT TOP (1) AtribuicaoId, ResponsavelId FROM suporte.AtribuicoesChamado
            WHERE ChamadoId = c.ChamadoId ORDER BY AtribuicaoId DESC
        ) a
        OUTER APPLY admin.PermissaoAtiva(a.ResponsavelId, ''SUPORTE.ATENDER'') p;');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
