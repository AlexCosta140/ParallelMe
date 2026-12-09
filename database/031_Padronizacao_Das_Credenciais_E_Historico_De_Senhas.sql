-- 031 - Padronizacao das credenciais e historico de senhas
-- Selecione ParallelMe_Dev ou ParallelMe_Test no SSMS antes de executar.
SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test')
    THROW 51000, N'Banco nao autorizado para este script.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute sem transacao externa.', 1;

DECLARE @Esperado TABLE (Tabela sysname, Coluna sysname, Antes smallint, Depois smallint, Nulo bit);
INSERT @Esperado VALUES
(N'Credenciais',N'PasswordHash',1024,2048,0),
(N'Credenciais',N'AlgoritmoHash',80,160,0),
(N'Credenciais',N'ParametrosHash',1000,2000,1),
(N'HistoricoSenhas',N'PasswordHash',1024,2048,0),
(N'HistoricoSenhas',N'AlgoritmoHash',80,160,0),
(N'HistoricoSenhas',N'ParametrosHash',2000,2000,1);
DECLARE @Alteradas int = 0;
DECLARE @Collation sysname = (
    SELECT collation_name FROM sys.columns
    WHERE object_id = OBJECT_ID(N'usuarios.Credenciais', N'U') AND name = N'PasswordHash'
);
IF @Collation IS NULL OR @Collation NOT IN (N'Latin1_General_CI_AS', N'SQL_Latin1_General_CP1_CI_AS')
    THROW 51007, N'Collation original não reconhecida. Nenhuma alteração realizada.', 1;
BEGIN TRY
    BEGIN TRANSACTION;
    IF EXISTS (
        SELECT 1 FROM @Esperado e
        LEFT JOIN sys.columns c ON c.object_id = OBJECT_ID(N'usuarios.' + e.Tabela, N'U') AND c.name=e.Coluna
        WHERE c.column_id IS NULL OR c.user_type_id <> TYPE_ID(N'nvarchar')
           OR c.max_length NOT IN (e.Antes,e.Depois) OR c.is_nullable <> e.Nulo
           OR c.collation_name <> @Collation OR c.is_computed=1
    ) THROW 51002, N'Estrutura inesperada; nenhuma alteracao confirmada.', 1;
    -- Captura metadados dos objetos existentes para verificar preservacao.
    SELECT object_id, name, definition, is_disabled, is_not_trusted
    INTO #Checks031 FROM sys.check_constraints
    WHERE parent_object_id IN (OBJECT_ID(N'usuarios.Credenciais'),OBJECT_ID(N'usuarios.HistoricoSenhas'));
    SELECT object_id, name, is_disabled, is_not_trusted, delete_referential_action, update_referential_action
    INTO #FK031 FROM sys.foreign_keys
    WHERE parent_object_id IN (OBJECT_ID(N'usuarios.Credenciais'),OBJECT_ID(N'usuarios.HistoricoSenhas'));
    SELECT object_id,index_id,name,type,is_unique,is_primary_key,is_disabled,filter_definition
    INTO #IX031 FROM sys.indexes
    WHERE object_id IN (OBJECT_ID(N'usuarios.Credenciais'),OBJECT_ID(N'usuarios.HistoricoSenhas'));
    IF (SELECT COUNT(*) FROM #Checks031 WHERE name IN (N'CK_Credenciais_Algoritmo',N'CK_HistoricoSenhas_Algoritmo') AND is_disabled=0 AND is_not_trusted=0) <> 2
        THROW 51003, N'CHECK esperado ausente ou nao confiavel.', 1;
    IF (SELECT COUNT(*) FROM #FK031 WHERE name IN (N'FK_Credenciais_Usuarios',N'FK_HistoricoSenhas_Usuarios') AND is_disabled=0 AND is_not_trusted=0) <> 2
        THROW 51004, N'FK esperada ausente ou nao confiavel.', 1;
    IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id=OBJECT_ID(N'usuarios.Credenciais') AND name=N'PasswordHash' AND max_length=1024)
    BEGIN
        EXEC(N'ALTER TABLE [usuarios].[Credenciais] ALTER COLUMN [PasswordHash] nvarchar(1024) COLLATE ' + @Collation + N' NOT NULL');
        SET @Alteradas += 1;
    END;
    IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id=OBJECT_ID(N'usuarios.Credenciais') AND name=N'AlgoritmoHash' AND max_length=80)
    BEGIN
        EXEC(N'ALTER TABLE [usuarios].[Credenciais] ALTER COLUMN [AlgoritmoHash] nvarchar(80) COLLATE ' + @Collation + N' NOT NULL');
        SET @Alteradas += 1;
    END;
    IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id=OBJECT_ID(N'usuarios.Credenciais') AND name=N'ParametrosHash' AND max_length=1000)
    BEGIN
        EXEC(N'ALTER TABLE [usuarios].[Credenciais] ALTER COLUMN [ParametrosHash] nvarchar(1000) COLLATE ' + @Collation + N' NULL');
        SET @Alteradas += 1;
    END;
    IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id=OBJECT_ID(N'usuarios.HistoricoSenhas') AND name=N'PasswordHash' AND max_length=1024)
    BEGIN
        EXEC(N'ALTER TABLE [usuarios].[HistoricoSenhas] ALTER COLUMN [PasswordHash] nvarchar(1024) COLLATE ' + @Collation + N' NOT NULL');
        SET @Alteradas += 1;
    END;
    IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id=OBJECT_ID(N'usuarios.HistoricoSenhas') AND name=N'AlgoritmoHash' AND max_length=80)
    BEGIN
        EXEC(N'ALTER TABLE [usuarios].[HistoricoSenhas] ALTER COLUMN [AlgoritmoHash] nvarchar(80) COLLATE ' + @Collation + N' NOT NULL');
        SET @Alteradas += 1;
    END;
    IF EXISTS (
        SELECT 1 FROM @Esperado e
        LEFT JOIN sys.columns c ON c.object_id=OBJECT_ID(N'usuarios.'+e.Tabela,N'U') AND c.name=e.Coluna
        WHERE c.column_id IS NULL OR c.user_type_id<>TYPE_ID(N'nvarchar') OR c.max_length<>e.Depois
           OR c.is_nullable<>e.Nulo OR c.collation_name<>@Collation
    ) THROW 51005, N'Validacao final das colunas falhou.', 1;
    IF EXISTS (SELECT * FROM #Checks031 EXCEPT SELECT object_id, name, definition, is_disabled, is_not_trusted FROM sys.check_constraints WHERE parent_object_id IN (OBJECT_ID(N'usuarios.Credenciais'),OBJECT_ID(N'usuarios.HistoricoSenhas')))
       OR EXISTS (SELECT object_id, name, definition, is_disabled, is_not_trusted FROM sys.check_constraints WHERE parent_object_id IN (OBJECT_ID(N'usuarios.Credenciais'),OBJECT_ID(N'usuarios.HistoricoSenhas')) EXCEPT SELECT * FROM #Checks031)
        THROW 51006, N'Metadados Checks alterados.', 1;
    IF EXISTS (SELECT * FROM #FK031 EXCEPT SELECT object_id, name, is_disabled, is_not_trusted, delete_referential_action, update_referential_action FROM sys.foreign_keys WHERE parent_object_id IN (OBJECT_ID(N'usuarios.Credenciais'),OBJECT_ID(N'usuarios.HistoricoSenhas')))
       OR EXISTS (SELECT object_id, name, is_disabled, is_not_trusted, delete_referential_action, update_referential_action FROM sys.foreign_keys WHERE parent_object_id IN (OBJECT_ID(N'usuarios.Credenciais'),OBJECT_ID(N'usuarios.HistoricoSenhas')) EXCEPT SELECT * FROM #FK031)
        THROW 51006, N'Metadados FK alterados.', 1;
    IF EXISTS (SELECT * FROM #IX031 EXCEPT SELECT object_id,index_id,name,type,is_unique,is_primary_key,is_disabled,filter_definition FROM sys.indexes WHERE object_id IN (OBJECT_ID(N'usuarios.Credenciais'),OBJECT_ID(N'usuarios.HistoricoSenhas')))
       OR EXISTS (SELECT object_id,index_id,name,type,is_unique,is_primary_key,is_disabled,filter_definition FROM sys.indexes WHERE object_id IN (OBJECT_ID(N'usuarios.Credenciais'),OBJECT_ID(N'usuarios.HistoricoSenhas')) EXCEPT SELECT * FROM #IX031)
        THROW 51006, N'Metadados IX alterados.', 1;
    DROP TABLE #Checks031, #FK031, #IX031;
    COMMIT TRANSACTION;
    SELECT DB_NAME() AS Banco, @Alteradas AS ColunasAlteradas, N'OK' AS Resultado;
    SELECT e.Tabela,e.Coluna,c.max_length/2 AS TamanhoDeclarado,c.is_nullable AS AceitaNulo
    FROM @Esperado e JOIN sys.columns c ON c.object_id=OBJECT_ID(N'usuarios.'+e.Tabela) AND c.name=e.Coluna
    ORDER BY e.Tabela,e.Coluna;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
