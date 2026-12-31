SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'db_a0c00f_parallelme')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'vidas.Vidas', N'U') IS NULL OR OBJECT_ID(N'usuarios.Usuarios', N'U') IS NULL
    THROW 51002, N'Execute os scripts de usuários e vidas antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'vidas.Bifurcacoes', N'U') IS NULL
    BEGIN
        CREATE TABLE vidas.Bifurcacoes (
            BifurcacaoId uniqueidentifier NOT NULL,
            VidaId uniqueidentifier NOT NULL,
            UsuarioId uniqueidentifier NOT NULL,
            Titulo nvarchar(200) NOT NULL,
            Decisao nvarchar(4000) NOT NULL,
            Classificacao tinyint NOT NULL CONSTRAINT DF_Bifurcacoes_Classificacao DEFAULT (2),
            DataCriacao datetime2(3) NOT NULL CONSTRAINT DF_Bifurcacoes_Data DEFAULT SYSUTCDATETIME(),
            CONSTRAINT PK_Bifurcacoes PRIMARY KEY (BifurcacaoId),
            CONSTRAINT UQ_Bifurcacoes_Autor UNIQUE (BifurcacaoId, UsuarioId),
            CONSTRAINT FK_Bifurcacoes_Vida FOREIGN KEY (VidaId) REFERENCES vidas.Vidas(VidaId),
            CONSTRAINT FK_Bifurcacoes_Usuario FOREIGN KEY (UsuarioId) REFERENCES usuarios.Usuarios(UsuarioId),
            CONSTRAINT CK_Bifurcacoes_Conceito CHECK (Classificacao = 2),
            CONSTRAINT CK_Bifurcacoes_Texto CHECK (LEN(TRIM(Titulo)) > 0 AND LEN(TRIM(Decisao)) > 0)
        );
        CREATE INDEX IX_Bifurcacoes_Autor_Vida_Data ON vidas.Bifurcacoes (UsuarioId, VidaId, DataCriacao DESC);
    END;

    IF OBJECT_ID(N'vidas.AlternativasBifurcacao', N'U') IS NULL
    BEGIN
        CREATE TABLE vidas.AlternativasBifurcacao (
            AlternativaId uniqueidentifier NOT NULL,
            BifurcacaoId uniqueidentifier NOT NULL,
            UsuarioId uniqueidentifier NOT NULL,
            Titulo nvarchar(200) NOT NULL,
            Consequencia nvarchar(4000) NOT NULL,
            Classificacao tinyint NOT NULL,
            DataCriacao datetime2(3) NOT NULL CONSTRAINT DF_AlternativasBifurcacao_Data DEFAULT SYSUTCDATETIME(),
            CONSTRAINT PK_AlternativasBifurcacao PRIMARY KEY (AlternativaId),
            CONSTRAINT UQ_AlternativasBifurcacao_Autor UNIQUE (AlternativaId, UsuarioId),
            CONSTRAINT FK_AlternativasBifurcacao_Bifurcacao FOREIGN KEY (BifurcacaoId, UsuarioId)
                REFERENCES vidas.Bifurcacoes(BifurcacaoId, UsuarioId),
            CONSTRAINT CK_AlternativasBifurcacao_Conceito CHECK (Classificacao IN (3, 4, 5)),
            CONSTRAINT CK_AlternativasBifurcacao_Texto CHECK (LEN(TRIM(Titulo)) > 0 AND LEN(TRIM(Consequencia)) > 0)
        );
        CREATE INDEX IX_AlternativasBifurcacao_Ordem
            ON vidas.AlternativasBifurcacao (BifurcacaoId, UsuarioId, DataCriacao, AlternativaId);
    END;

    IF OBJECT_ID(N'usuarios.MissoesReais', N'U') IS NULL
    BEGIN
        CREATE TABLE usuarios.MissoesReais (
            MissaoId uniqueidentifier NOT NULL,
            UsuarioId uniqueidentifier NOT NULL,
            AlternativaOrigemId uniqueidentifier NULL,
            Titulo nvarchar(200) NOT NULL,
            AcaoPlanejada nvarchar(4000) NOT NULL,
            Prazo date NULL,
            StatusMissao tinyint NOT NULL CONSTRAINT DF_MissoesReais_Status DEFAULT (1),
            DataCriacao datetime2(3) NOT NULL CONSTRAINT DF_MissoesReais_Data DEFAULT SYSUTCDATETIME(),
            DataAlteracao datetime2(3) NULL,
            DataConclusao datetime2(3) NULL,
            VersaoRegistro rowversion NOT NULL,
            CONSTRAINT PK_MissoesReais PRIMARY KEY (MissaoId),
            CONSTRAINT FK_MissoesReais_Usuario FOREIGN KEY (UsuarioId) REFERENCES usuarios.Usuarios(UsuarioId),
            CONSTRAINT FK_MissoesReais_Origem FOREIGN KEY (AlternativaOrigemId, UsuarioId)
                REFERENCES vidas.AlternativasBifurcacao(AlternativaId, UsuarioId),
            CONSTRAINT CK_MissoesReais_Status CHECK (StatusMissao IN (1, 2, 3, 4)),
            CONSTRAINT CK_MissoesReais_Texto CHECK (LEN(TRIM(Titulo)) > 0 AND LEN(TRIM(AcaoPlanejada)) > 0),
            CONSTRAINT CK_MissoesReais_Conclusao CHECK (
                (StatusMissao = 3 AND DataConclusao IS NOT NULL) OR
                (StatusMissao <> 3 AND DataConclusao IS NULL))
        );
        CREATE INDEX IX_MissoesReais_Usuario_Data ON usuarios.MissoesReais (UsuarioId, DataCriacao DESC);
    END;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
