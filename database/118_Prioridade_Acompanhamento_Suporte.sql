SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev',N'ParallelMe_Test',N'db_a0c00f_parallelme')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
BEGIN TRY
    BEGIN TRANSACTION;
    IF OBJECT_ID(N'suporte.HistoricoPrioridades', N'U') IS NULL
    BEGIN
        CREATE TABLE suporte.HistoricoPrioridades
        (
            Versao bigint IDENTITY NOT NULL CONSTRAINT PK_HistoricoPrioridades PRIMARY KEY,
            ChamadoId uniqueidentifier NOT NULL,
            OperadorId uniqueidentifier NOT NULL,
            Anterior varchar(15) NOT NULL,
            Nova varchar(15) NOT NULL,
            Motivo nvarchar(500) NOT NULL,
            AlteradaEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            CONSTRAINT FK_HistoricoPrioridades_Chamado FOREIGN KEY (ChamadoId) REFERENCES suporte.Chamados(ChamadoId) ON DELETE CASCADE,
            CONSTRAINT FK_HistoricoPrioridades_Operador FOREIGN KEY (OperadorId) REFERENCES usuarios.Usuarios(UsuarioId),
            CONSTRAINT CK_HistoricoPrioridades_Mudanca CHECK (Anterior IN ('BAIXA','NORMAL','ALTA','CRITICA')
                AND Nova IN ('BAIXA','NORMAL','ALTA','CRITICA') AND Anterior <> Nova AND LEN(TRIM(Motivo)) > 0)
        );
        CREATE INDEX IX_HistoricoPrioridades_Chamado ON suporte.HistoricoPrioridades(ChamadoId, Versao DESC);
    END;
    IF OBJECT_ID(N'suporte.ChamadosAcompanhados', N'U') IS NULL
    BEGIN
        CREATE TABLE suporte.ChamadosAcompanhados
        (
            OperadorId uniqueidentifier NOT NULL,
            ChamadoId uniqueidentifier NOT NULL,
            SeguidoEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            CONSTRAINT PK_ChamadosAcompanhados PRIMARY KEY (OperadorId, ChamadoId),
            CONSTRAINT FK_ChamadosAcompanhados_Operador FOREIGN KEY (OperadorId) REFERENCES usuarios.Usuarios(UsuarioId) ON DELETE CASCADE,
            CONSTRAINT FK_ChamadosAcompanhados_Chamado FOREIGN KEY (ChamadoId) REFERENCES suporte.Chamados(ChamadoId) ON DELETE CASCADE
        );
    END;
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
