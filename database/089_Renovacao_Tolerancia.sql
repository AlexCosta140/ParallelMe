SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'db_a0c00f_parallelme')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF COL_LENGTH(N'seguranca.MetodosAutenticacao', N'UltimoPassoTotp') IS NULL
    THROW 51002, N'Execute o script 088 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF OBJECT_ID(N'assinaturas.PoliticaRenovacaoWeb', N'U') IS NULL
    BEGIN
        CREATE TABLE assinaturas.PoliticaRenovacaoWeb
        (
            PoliticaId tinyint NOT NULL CONSTRAINT PK_PoliticaRenovacaoWeb PRIMARY KEY,
            ToleranciaDias tinyint NOT NULL,
            VersaoRegistro rowversion NOT NULL,
            AlteradaEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            CONSTRAINT CK_PoliticaRenovacaoWeb_Unica CHECK (PoliticaId = 1),
            CONSTRAINT CK_PoliticaRenovacaoWeb_Dias CHECK (ToleranciaDias BETWEEN 0 AND 30)
        );
        INSERT assinaturas.PoliticaRenovacaoWeb (PoliticaId, ToleranciaDias) VALUES (1, 0);
    END;

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'assinaturas.Assinaturas')
        AND name = N'IX_Assinaturas_RenovacaoWeb')
        CREATE INDEX IX_Assinaturas_RenovacaoWeb ON assinaturas.Assinaturas
            (StatusAssinatura, RenovacaoAutomatica, ProvedorPagamento, DataFimToleranciaPagamento, DataFimPeriodoAtual);

    INSERT admin.Permissoes (Codigo, Nome, Modulo, Descricao)
    SELECT v.Codigo, v.Nome, 'COMERCIAL', v.Descricao FROM (VALUES
        ('COMERCIAL.CONSULTAR_RENOVACOES', N'Consultar renovações Web', N'Consulta a fila de assinaturas e a política de tolerância.'),
        ('COMERCIAL.GERIR_TOLERANCIA', N'Gerir tolerância Web', N'Altera o prazo para futuros vencimentos.'))
        v(Codigo, Nome, Descricao)
    WHERE NOT EXISTS (SELECT 1 FROM admin.Permissoes p WITH (UPDLOCK,HOLDLOCK) WHERE p.Codigo = v.Codigo);
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
