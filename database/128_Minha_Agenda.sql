SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'db_a0c00f_parallelme')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'usuarios.Usuarios', N'U') IS NULL
    THROW 51002, N'Instale primeiro o esquema de usuários do ParallelMe.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'usuarios.ItensAgendaPessoal', N'U') IS NULL
    BEGIN
        CREATE TABLE usuarios.ItensAgendaPessoal
        (
            ItemAgendaId uniqueidentifier NOT NULL CONSTRAINT PK_ItensAgendaPessoal PRIMARY KEY,
            UsuarioId uniqueidentifier NOT NULL,
            Titulo nvarchar(120) NOT NULL,
            Anotacao nvarchar(3000) NOT NULL,
            DataInicial date NULL,
            Horario time(0) NULL,
            Fuso varchar(100) NULL,
            Repeticao varchar(6) NOT NULL,
            Serie uniqueidentifier NOT NULL,
            AlteradoEm datetimeoffset(0) NOT NULL DEFAULT SYSUTCDATETIME(),
            Versao rowversion NOT NULL,
            CONSTRAINT FK_ItensAgendaPessoal_Usuario FOREIGN KEY (UsuarioId)
                REFERENCES usuarios.Usuarios(UsuarioId) ON DELETE CASCADE,
            CONSTRAINT CK_ItensAgendaPessoal_Agendamento CHECK (
                (DataInicial IS NULL AND Horario IS NULL AND Fuso IS NULL AND Repeticao = 'UNICA')
                OR (DataInicial IS NOT NULL AND Horario IS NOT NULL AND Fuso IS NOT NULL
                    AND Repeticao IN ('UNICA', 'DIARIA', 'MENSAL')))
        );
        CREATE INDEX IX_ItensAgendaPessoal_Usuario ON usuarios.ItensAgendaPessoal(UsuarioId, ItemAgendaId);
    END;

    IF OBJECT_ID(N'usuarios.OcorrenciasVistasAgendaPessoal', N'U') IS NULL
    BEGIN
        CREATE TABLE usuarios.OcorrenciasVistasAgendaPessoal
        (
            ItemAgendaId uniqueidentifier NOT NULL,
            Dia date NOT NULL,
            VistoEm datetimeoffset(0) NOT NULL DEFAULT SYSUTCDATETIME(),
            CONSTRAINT PK_OcorrenciasVistasAgendaPessoal PRIMARY KEY (ItemAgendaId, Dia),
            CONSTRAINT FK_OcorrenciasVistasAgendaPessoal_Item FOREIGN KEY (ItemAgendaId)
                REFERENCES usuarios.ItensAgendaPessoal(ItemAgendaId) ON DELETE CASCADE
        );
    END;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
