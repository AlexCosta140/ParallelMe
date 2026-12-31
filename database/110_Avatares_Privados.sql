SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF NOT EXISTS (SELECT 1 FROM ia.Funcoes WITH (UPDLOCK,HOLDLOCK) WHERE Codigo = N'AVATAR')
        INSERT ia.Funcoes (Codigo, Nome, Descricao)
        VALUES (N'AVATAR', N'Avatar privado', N'Geração de avatar a partir da foto do titular com autorização explícita.');

    INSERT ia.Modelos (ProvedorId, CodigoModelo, NomeExibicao, SuportaTexto, SuportaImagem)
    SELECT p.ProvedorId, N'gpt-image-1', N'GPT Image 1', 0, 1
    FROM ia.Provedores p WHERE p.Codigo = N'OPENAI'
        AND NOT EXISTS (SELECT 1 FROM ia.Modelos m WITH (UPDLOCK,HOLDLOCK)
            WHERE m.ProvedorId = p.ProvedorId AND m.CodigoModelo = N'gpt-image-1');

    IF OBJECT_ID(N'ia.AvataresPrivados', N'U') IS NULL
    BEGIN
        CREATE TABLE ia.AvataresPrivados
        (
            OperacaoId uniqueidentifier NOT NULL CONSTRAINT PK_AvataresPrivados PRIMARY KEY,
            UsuarioId uniqueidentifier NOT NULL,
            VidaId uniqueidentifier NOT NULL,
            Estilo varchar(16) NOT NULL,
            ConsentidoEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            Estado varchar(14) NOT NULL,
            Imagem varbinary(max) NULL,
            ExpiraEm datetime2(3) NOT NULL,
            CONSTRAINT FK_AvataresPrivados_Usuario FOREIGN KEY (UsuarioId) REFERENCES usuarios.Usuarios(UsuarioId) ON DELETE CASCADE,
            CONSTRAINT CK_AvataresPrivados_Estilo CHECK (Estilo IN ('ILUSTRACAO','AQUARELA','QUADRINHOS')),
            CONSTRAINT CK_AvataresPrivados_Estado CHECK (
                (Estado = 'DISPONIVEL' AND Imagem IS NOT NULL AND DATALENGTH(Imagem) BETWEEN 45 AND 2097152)
                OR (Estado IN ('PROCESSANDO','FALHOU','DESCARTADO') AND Imagem IS NULL))
        );
        CREATE INDEX IX_AvataresPrivados_Expiracao ON ia.AvataresPrivados(Estado, ExpiraEm) INCLUDE (UsuarioId, VidaId);
        CREATE UNIQUE INDEX UX_AvataresPrivados_Processando ON ia.AvataresPrivados(UsuarioId) WHERE Estado = 'PROCESSANDO';
        CREATE INDEX IX_AvataresPrivados_Titular ON ia.AvataresPrivados(UsuarioId, VidaId, ExpiraEm) INCLUDE (Estado);
    END;
    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'ia.AvataresPrivados')
        AND name = N'IX_AvataresPrivados_Consentimento')
        CREATE INDEX IX_AvataresPrivados_Consentimento ON ia.AvataresPrivados(UsuarioId, ConsentidoEm DESC, OperacaoId)
            INCLUDE (VidaId, Estilo, Estado, ExpiraEm);
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
