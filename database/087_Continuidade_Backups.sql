SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'admin.AvisosManutencao', N'U') IS NULL
    THROW 51002, N'Execute o script 086 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'admin.ExecucoesBackup', N'U') IS NULL
    BEGIN
        CREATE TABLE admin.ExecucoesBackup
        (
            BackupId uniqueidentifier NOT NULL CONSTRAINT PK_ExecucoesBackup PRIMARY KEY,
            Escopo varchar(8) NOT NULL,
            Resultado varchar(10) NOT NULL,
            InicioEm datetimeoffset(3) NOT NULL,
            FimEm datetimeoffset(3) NOT NULL,
            PontoRecuperacaoEm datetimeoffset(3) NULL,
            EvidenciaId uniqueidentifier NOT NULL,
            RegistradoPor uniqueidentifier NOT NULL,
            RegistradoEm datetimeoffset(3) NOT NULL CONSTRAINT DF_ExecucoesBackup_Registro DEFAULT SYSUTCDATETIME(),
            CONSTRAINT FK_ExecucoesBackup_Operador FOREIGN KEY (RegistradoPor) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT UQ_ExecucoesBackup_Evidencia UNIQUE (Escopo, EvidenciaId),
            CONSTRAINT CK_ExecucoesBackup_Escopo CHECK (Escopo IN ('BANCO','ARQUIVOS')),
            CONSTRAINT CK_ExecucoesBackup_Periodo CHECK (InicioEm <= FimEm),
            CONSTRAINT CK_ExecucoesBackup_Resultado CHECK (
                (Resultado = 'CONCLUIDO' AND PontoRecuperacaoEm IS NOT NULL AND PontoRecuperacaoEm <= FimEm) OR
                (Resultado = 'FALHOU' AND PontoRecuperacaoEm IS NULL))
        );
        CREATE INDEX IX_ExecucoesBackup_EscopoPonto ON admin.ExecucoesBackup (Escopo, Resultado, PontoRecuperacaoEm DESC);
        CREATE INDEX IX_ExecucoesBackup_Fim ON admin.ExecucoesBackup (FimEm DESC, BackupId);
    END;

    IF OBJECT_ID(N'admin.EnsaiosRestauracao', N'U') IS NULL
    BEGIN
        CREATE TABLE admin.EnsaiosRestauracao
        (
            EnsaioId uniqueidentifier NOT NULL CONSTRAINT PK_EnsaiosRestauracao PRIMARY KEY,
            BackupId uniqueidentifier NOT NULL,
            IncidenteSimuladoEm datetimeoffset(3) NOT NULL,
            InicioEm datetimeoffset(3) NOT NULL,
            Resultado varchar(10) NOT NULL CONSTRAINT DF_EnsaiosRestauracao_Resultado DEFAULT 'EM_CURSO',
            FimEm datetimeoffset(3) NULL,
            EvidenciaId uniqueidentifier NULL,
            IniciadoPor uniqueidentifier NOT NULL,
            ConcluidoPor uniqueidentifier NULL,
            VersaoRegistro rowversion NOT NULL,
            CONSTRAINT FK_EnsaiosRestauracao_Backup FOREIGN KEY (BackupId) REFERENCES admin.ExecucoesBackup (BackupId),
            CONSTRAINT FK_EnsaiosRestauracao_OperadorInicio FOREIGN KEY (IniciadoPor) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT FK_EnsaiosRestauracao_OperadorFim FOREIGN KEY (ConcluidoPor) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT CK_EnsaiosRestauracao_Inicio CHECK (IncidenteSimuladoEm <= InicioEm),
            CONSTRAINT CK_EnsaiosRestauracao_Resultado CHECK (
                (Resultado = 'EM_CURSO' AND FimEm IS NULL AND EvidenciaId IS NULL AND ConcluidoPor IS NULL) OR
                (Resultado IN ('VERIFICADO','FALHOU') AND FimEm IS NOT NULL AND
                    FimEm >= InicioEm AND EvidenciaId IS NOT NULL AND ConcluidoPor IS NOT NULL))
        );
        CREATE INDEX IX_EnsaiosRestauracao_Backup ON admin.EnsaiosRestauracao (BackupId, InicioEm DESC, EnsaioId);
        CREATE INDEX IX_EnsaiosRestauracao_Pendentes ON admin.EnsaiosRestauracao (Resultado, InicioEm, EnsaioId);
    END;

    INSERT admin.Permissoes (Codigo, Nome, Modulo, Descricao)
    SELECT p.Codigo, p.Nome, 'SISTEMA', p.Descricao FROM (VALUES
        ('SISTEMA.CONSULTAR_CONTINUIDADE', N'Consultar continuidade', N'Consulta histórico de backups e ensaios de restauração.'),
        ('SISTEMA.REGISTRAR_CONTINUIDADE', N'Registrar continuidade', N'Registra evidências de backups e ensaios de restauração.')
    ) p(Codigo, Nome, Descricao)
    WHERE NOT EXISTS (SELECT 1 FROM admin.Permissoes a WITH (UPDLOCK,HOLDLOCK) WHERE a.Codigo = p.Codigo);

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
