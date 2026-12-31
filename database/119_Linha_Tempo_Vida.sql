SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev',N'ParallelMe_Test',N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
BEGIN TRY
    BEGIN TRANSACTION;
    IF OBJECT_ID(N'vidas.MarcosPessoais', N'U') IS NULL
    BEGIN
        CREATE TABLE vidas.MarcosPessoais
        (
            MarcoId uniqueidentifier NOT NULL CONSTRAINT PK_MarcosPessoais PRIMARY KEY,
            VidaId uniqueidentifier NOT NULL,
            UsuarioId uniqueidentifier NOT NULL,
            Titulo nvarchar(200) NOT NULL,
            Descricao nvarchar(2000) NULL,
            DataMarco date NOT NULL,
            AlteradoEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            Versao rowversion NOT NULL,
            CONSTRAINT FK_MarcosPessoais_Vida FOREIGN KEY (VidaId) REFERENCES vidas.Vidas(VidaId) ON DELETE CASCADE,
            CONSTRAINT FK_MarcosPessoais_Usuario FOREIGN KEY (UsuarioId) REFERENCES usuarios.Usuarios(UsuarioId) ON DELETE CASCADE,
            CONSTRAINT CK_MarcosPessoais_Titulo CHECK (LEN(TRIM(Titulo)) > 0)
        );
        CREATE INDEX IX_MarcosPessoais_Calendario ON vidas.MarcosPessoais(UsuarioId, VidaId, DataMarco, MarcoId);
    END;
    EXEC(N'CREATE OR ALTER VIEW vidas.ItensLinhaTempo AS
        SELECT h.VidaId, h.HistoriaId AS ItemId, ''historia'' AS Tipo, h.Titulo,
            COALESCE(h.DataAcontecimento, CONVERT(date, h.DataCriacao)) AS Dia,
            h.CriadoPorUsuarioId AS UsuarioId, h.Visibilidade
        FROM vidas.Historias h WHERE h.StatusHistoria = 1
        UNION ALL
        SELECT m.VidaId, m.MemoriaId, ''memoria'', m.Titulo, CONVERT(date, m.DataCriacao), m.CriadoPorUsuarioId, m.Visibilidade
        FROM memorias.Memorias m WHERE m.StatusMemoria = 1
        UNION ALL
        SELECT p.VidaId, p.MarcoId, ''marco'', p.Titulo, p.DataMarco, p.UsuarioId, CONVERT(tinyint, 2)
        FROM vidas.MarcosPessoais p;');
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
