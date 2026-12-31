SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'db_a0c00f_parallelme')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'assinaturas.PoliticaRenovacaoWeb', N'U') IS NULL
    THROW 51002, N'Execute o script 089 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF OBJECT_ID(N'seguranca.DesafiosIdentidadeExterna', N'U') IS NULL
    BEGIN
        CREATE TABLE seguranca.DesafiosIdentidadeExterna
        (
            DesafioId uniqueidentifier NOT NULL CONSTRAINT PK_DesafiosIdentidadeExterna PRIMARY KEY,
            Provedor tinyint NOT NULL,
            HashNonce binary(32) NOT NULL,
            UsuarioId uniqueidentifier NULL,
            SessaoId uniqueidentifier NULL,
            ExpiraEm datetimeoffset(3) NOT NULL,
            UtilizadoEm datetimeoffset(3) NULL,
            CONSTRAINT CK_DesafiosIdentidadeExterna_Provedor CHECK (Provedor IN (1,2)),
            CONSTRAINT CK_DesafiosIdentidadeExterna_Vinculo CHECK
                ((UsuarioId IS NULL AND SessaoId IS NULL) OR (UsuarioId IS NOT NULL AND SessaoId IS NOT NULL))
        );
        CREATE INDEX IX_DesafiosIdentidadeExterna_ExpiraEm ON seguranca.DesafiosIdentidadeExterna (ExpiraEm);
        CREATE INDEX IX_DesafiosIdentidadeExterna_Usuario ON seguranca.DesafiosIdentidadeExterna (UsuarioId, SessaoId);
    END;
    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'usuarios.IdentidadesExternas')
        AND name = N'IX_IdentidadesExternas_UsuarioProvedor')
        CREATE INDEX IX_IdentidadesExternas_UsuarioProvedor ON usuarios.IdentidadesExternas (UsuarioId, Provedor, Ativa);
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
