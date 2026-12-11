SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'privacidade.RevisoesRetencaoConta', N'U') IS NULL
    THROW 51002, N'Execute o script 085 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF OBJECT_ID(N'admin.AvisosManutencao', N'U') IS NULL
    BEGIN
        CREATE TABLE admin.AvisosManutencao
        (
            AvisoId uniqueidentifier NOT NULL CONSTRAINT PK_AvisosManutencao PRIMARY KEY,
            Titulo nvarchar(200) NOT NULL,
            Mensagem nvarchar(2000) NOT NULL,
            InicioEm datetime2(3) NOT NULL,
            FimEm datetime2(3) NOT NULL,
            Estado varchar(10) NOT NULL,
            AlteradoEm datetime2(3) NOT NULL CONSTRAINT DF_AvisosManutencao_AlteradoEm DEFAULT SYSUTCDATETIME(),
            VersaoRegistro rowversion NOT NULL,
            CONSTRAINT CK_AvisosManutencao_Periodo CHECK (FimEm > InicioEm),
            CONSTRAINT CK_AvisosManutencao_Estado CHECK (Estado IN ('RASCUNHO','PUBLICADO','CANCELADO'))
        );
        CREATE INDEX IX_AvisosManutencao_Estado_Fim ON admin.AvisosManutencao (Estado, FimEm);
    END;
    INSERT admin.Permissoes (Codigo, Nome, Modulo, Descricao)
    SELECT p.Codigo, p.Nome, 'SISTEMA', p.Descricao FROM (VALUES
        ('SISTEMA.CONSULTAR_MANUTENCOES', N'Consultar manutenções', N'Consulta avisos e rascunhos de manutenção.'),
        ('SISTEMA.GERIR_MANUTENCOES', N'Gerir manutenções', N'Cria, edita, publica e cancela avisos de manutenção.')
    ) p(Codigo, Nome, Descricao)
    WHERE NOT EXISTS (SELECT 1 FROM admin.Permissoes a WITH (UPDLOCK,HOLDLOCK) WHERE a.Codigo = p.Codigo);
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
