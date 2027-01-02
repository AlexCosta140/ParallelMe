SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe', N'db_a0c00f_parallelme')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'vidas.Historias', N'U') IS NULL OR OBJECT_ID(N'memorias.Memorias', N'U') IS NULL
    THROW 51002, N'Aplique os scripts dos módulos de histórias e memórias.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'vidas.ComentariosConteudo', N'U') IS NULL
    BEGIN
        CREATE TABLE vidas.ComentariosConteudo
        (
            ComentarioId uniqueidentifier NOT NULL CONSTRAINT PK_ComentariosConteudo PRIMARY KEY,
            HistoriaId uniqueidentifier NULL,
            MemoriaId uniqueidentifier NULL,
            PaiId uniqueidentifier NULL,
            AutorId uniqueidentifier NOT NULL,
            Chave uniqueidentifier NOT NULL,
            Texto nvarchar(2000) NULL,
            CriadoEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            EditadoEm datetime2(3) NULL,
            Oculto bit NOT NULL DEFAULT 0,
            Excluido bit NOT NULL DEFAULT 0,
            Fixado bit NOT NULL DEFAULT 0,
            VersaoRegistro rowversion NOT NULL,
            CONSTRAINT FK_ComentariosConteudo_Historia FOREIGN KEY (HistoriaId) REFERENCES vidas.Historias (HistoriaId) ON DELETE CASCADE,
            CONSTRAINT FK_ComentariosConteudo_Memoria FOREIGN KEY (MemoriaId) REFERENCES memorias.Memorias (MemoriaId) ON DELETE CASCADE,
            CONSTRAINT FK_ComentariosConteudo_Pai FOREIGN KEY (PaiId) REFERENCES vidas.ComentariosConteudo (ComentarioId),
            CONSTRAINT FK_ComentariosConteudo_Autor FOREIGN KEY (AutorId) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT CK_ComentariosConteudo_Alvo CHECK (
                (HistoriaId IS NOT NULL AND MemoriaId IS NULL) OR (HistoriaId IS NULL AND MemoriaId IS NOT NULL)),
            CONSTRAINT CK_ComentariosConteudo_Exclusao CHECK ((Excluido = 0 AND Texto IS NOT NULL) OR (Excluido = 1 AND Texto IS NULL)),
            CONSTRAINT CK_ComentariosConteudo_Fixado CHECK (Fixado = 0 OR (PaiId IS NULL AND Oculto = 0 AND Excluido = 0))
        );
        CREATE UNIQUE INDEX UX_ComentariosConteudo_Historia ON vidas.ComentariosConteudo (HistoriaId, AutorId, Chave) WHERE HistoriaId IS NOT NULL;
        CREATE UNIQUE INDEX UX_ComentariosConteudo_Memoria ON vidas.ComentariosConteudo (MemoriaId, AutorId, Chave) WHERE MemoriaId IS NOT NULL;
        CREATE INDEX IX_ComentariosConteudo_Pai ON vidas.ComentariosConteudo (PaiId, CriadoEm);
    END;

    IF OBJECT_ID(N'vidas.ModeracaoComentariosConteudo', N'U') IS NULL
    BEGIN
        CREATE TABLE vidas.ModeracaoComentariosConteudo
        (
            EventoId bigint IDENTITY PRIMARY KEY,
            ComentarioId uniqueidentifier NOT NULL,
            OperadorId uniqueidentifier NOT NULL,
            Acao varchar(16) NOT NULL,
            Motivo nvarchar(500) NULL,
            CriadoEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            CONSTRAINT FK_ModeracaoComentarios_Comentario FOREIGN KEY (ComentarioId)
                REFERENCES vidas.ComentariosConteudo (ComentarioId) ON DELETE CASCADE,
            CONSTRAINT FK_ModeracaoComentarios_Operador FOREIGN KEY (OperadorId) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT CK_ModeracaoComentarios_Acao CHECK (
                (Acao = 'OCULTO' AND Motivo IS NOT NULL) OR
                (Acao IN ('RESTAURADO', 'FIXADO', 'DESFIXADO') AND Motivo IS NULL))
        );
        CREATE INDEX IX_ModeracaoComentarios_Comentario ON vidas.ModeracaoComentariosConteudo (ComentarioId, EventoId DESC);
    END;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
