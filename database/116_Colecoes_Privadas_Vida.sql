SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
BEGIN TRY
    BEGIN TRANSACTION;
    IF OBJECT_ID(N'vidas.ColecoesPrivadas', N'U') IS NULL
    BEGIN
        CREATE TABLE vidas.ColecoesPrivadas
        (
            ColecaoId uniqueidentifier NOT NULL CONSTRAINT PK_ColecoesPrivadas PRIMARY KEY,
            VidaId uniqueidentifier NOT NULL,
            UsuarioId uniqueidentifier NOT NULL,
            Nome nvarchar(120) NOT NULL,
            Descricao nvarchar(500) NULL,
            AlteradaEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            Versao rowversion NOT NULL,
            CONSTRAINT UQ_ColecoesPrivadas_Nome UNIQUE (UsuarioId, VidaId, Nome),
            CONSTRAINT FK_ColecoesPrivadas_Vida FOREIGN KEY (VidaId) REFERENCES vidas.Vidas(VidaId) ON DELETE CASCADE,
            CONSTRAINT FK_ColecoesPrivadas_Usuario FOREIGN KEY (UsuarioId) REFERENCES usuarios.Usuarios(UsuarioId) ON DELETE CASCADE,
            CONSTRAINT CK_ColecoesPrivadas_Nome CHECK (LEN(TRIM(Nome)) > 0)
        );
    END;
    IF OBJECT_ID(N'vidas.ItensColecaoPrivada', N'U') IS NULL
    BEGIN
        CREATE TABLE vidas.ItensColecaoPrivada
        (
            ColecaoId uniqueidentifier NOT NULL,
            Tipo varchar(8) NOT NULL,
            ConteudoId uniqueidentifier NOT NULL,
            Ordem int NOT NULL,
            AdicionadoEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            CONSTRAINT PK_ItensColecaoPrivada PRIMARY KEY (ColecaoId, Tipo, ConteudoId),
            CONSTRAINT FK_ItensColecaoPrivada_Colecao FOREIGN KEY (ColecaoId) REFERENCES vidas.ColecoesPrivadas(ColecaoId) ON DELETE CASCADE,
            CONSTRAINT CK_ItensColecaoPrivada_Tipo CHECK (Tipo IN ('historia','memoria')),
            CONSTRAINT CK_ItensColecaoPrivada_Ordem CHECK (Ordem BETWEEN 0 AND 10000)
        );
    END;
    EXEC(N'CREATE OR ALTER VIEW vidas.ConteudosColecionaveis AS
        SELECT VidaId, HistoriaId AS ConteudoId, ''historia'' AS Tipo, Titulo, Visibilidade, CriadoPorUsuarioId
        FROM vidas.Historias WHERE StatusHistoria = 1
        UNION ALL
        SELECT VidaId, MemoriaId, ''memoria'', Titulo, Visibilidade, CriadoPorUsuarioId
        FROM memorias.Memorias WHERE StatusMemoria = 1;');
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
