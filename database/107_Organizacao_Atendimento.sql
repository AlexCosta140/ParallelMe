SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'db_a0c00f_parallelme')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'suporte.Chamados', N'U') IS NULL
    THROW 51002, N'Aplique primeiro os scripts de suporte.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF OBJECT_ID(N'suporte.Etiquetas', N'U') IS NULL
    BEGIN
        CREATE TABLE suporte.Etiquetas
        (
            EtiquetaId uniqueidentifier NOT NULL CONSTRAINT PK_SuporteEtiquetas PRIMARY KEY,
            Nome nvarchar(80) NOT NULL CONSTRAINT UQ_SuporteEtiquetas_Nome UNIQUE,
            Descricao nvarchar(300) NULL,
            Ativa bit NOT NULL DEFAULT 1,
            VersaoRegistro rowversion NOT NULL,
            CONSTRAINT CK_SuporteEtiquetas_Nome CHECK (LEN(TRIM(Nome)) > 0)
        );
    END;
    IF OBJECT_ID(N'suporte.EtiquetasChamado', N'U') IS NULL
    BEGIN
        CREATE TABLE suporte.EtiquetasChamado
        (
            ChamadoId uniqueidentifier NOT NULL,
            EtiquetaId uniqueidentifier NOT NULL,
            VinculadaEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            CONSTRAINT PK_EtiquetasChamado PRIMARY KEY (ChamadoId, EtiquetaId),
            CONSTRAINT FK_EtiquetasChamado_Chamado FOREIGN KEY (ChamadoId)
                REFERENCES suporte.Chamados(ChamadoId) ON DELETE CASCADE,
            CONSTRAINT FK_EtiquetasChamado_Etiqueta FOREIGN KEY (EtiquetaId)
                REFERENCES suporte.Etiquetas(EtiquetaId)
        );
        CREATE INDEX IX_EtiquetasChamado_Etiqueta ON suporte.EtiquetasChamado(EtiquetaId, ChamadoId);
    END;
    IF OBJECT_ID(N'suporte.ModelosResposta', N'U') IS NULL
    BEGIN
        CREATE TABLE suporte.ModelosResposta
        (
            ModeloId uniqueidentifier NOT NULL CONSTRAINT PK_ModelosResposta PRIMARY KEY,
            Titulo nvarchar(100) NOT NULL CONSTRAINT UQ_ModelosResposta_Titulo UNIQUE,
            Texto nvarchar(4000) NOT NULL,
            Ativo bit NOT NULL DEFAULT 1,
            VersaoRegistro rowversion NOT NULL,
            CONSTRAINT CK_ModelosResposta_Texto CHECK (LEN(TRIM(Titulo)) > 0 AND LEN(TRIM(Texto)) > 0)
        );
    END;
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
