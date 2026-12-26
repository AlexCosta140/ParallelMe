SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'admin.IncidentesPublicos', N'U') IS NULL
    THROW 51002, N'Aplique primeiro o script de incidentes públicos.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF OBJECT_ID(N'admin.ComponentesStatus', N'U') IS NULL
    BEGIN
        CREATE TABLE admin.ComponentesStatus
        (
            ComponenteId uniqueidentifier NOT NULL CONSTRAINT PK_ComponentesStatus PRIMARY KEY,
            Slug varchar(80) NOT NULL CONSTRAINT UQ_ComponentesStatus_Slug UNIQUE,
            Nome nvarchar(120) NOT NULL,
            Descricao nvarchar(300) NULL,
            Ordem int NOT NULL CONSTRAINT CK_ComponentesStatus_Ordem CHECK (Ordem BETWEEN 0 AND 10000),
            Ativo bit NOT NULL DEFAULT 1,
            VersaoRegistro rowversion NOT NULL,
            CONSTRAINT CK_ComponentesStatus_Nome CHECK (LEN(TRIM(Nome)) > 0)
        );
    END;
    IF OBJECT_ID(N'admin.ComponentesIncidente', N'U') IS NULL
    BEGIN
        CREATE TABLE admin.ComponentesIncidente
        (
            IncidenteId uniqueidentifier NOT NULL,
            ComponenteId uniqueidentifier NOT NULL,
            CONSTRAINT PK_ComponentesIncidente PRIMARY KEY (IncidenteId, ComponenteId),
            CONSTRAINT FK_ComponentesIncidente_Incidente FOREIGN KEY (IncidenteId)
                REFERENCES admin.IncidentesPublicos(IncidenteId) ON DELETE CASCADE,
            CONSTRAINT FK_ComponentesIncidente_Componente FOREIGN KEY (ComponenteId)
                REFERENCES admin.ComponentesStatus(ComponenteId)
        );
        CREATE INDEX IX_ComponentesIncidente_Componente ON admin.ComponentesIncidente(ComponenteId, IncidenteId);
    END;
    EXEC(N'CREATE OR ALTER VIEW admin.EstadoPublicoComponentes AS
        SELECT c.ComponenteId, c.Slug, c.Nome, c.Descricao, c.Ordem,
            COALESCE(MAX(CASE i.Impacto WHEN ''GRAVE'' THEN 3 WHEN ''PARCIAL'' THEN 2 WHEN ''LEVE'' THEN 1 END), 0) AS ImpactoAtual
        FROM admin.ComponentesStatus c
        LEFT JOIN admin.ComponentesIncidente v ON v.ComponenteId = c.ComponenteId
        LEFT JOIN admin.IncidentesPublicos i ON i.IncidenteId = v.IncidenteId
            AND i.PublicadoEm IS NOT NULL AND i.ResolvidoEm IS NULL
        WHERE c.Ativo = 1
        GROUP BY c.ComponenteId, c.Slug, c.Nome, c.Descricao, c.Ordem;');
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
