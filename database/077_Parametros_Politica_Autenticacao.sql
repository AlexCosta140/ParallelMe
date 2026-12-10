SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF COL_LENGTH(N'admin.ParametrosSistema', N'VersaoRegistro') IS NULL
    THROW 51002, N'Execute o script 068 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    DECLARE @Novos table (Chave varchar(150) PRIMARY KEY, Nome nvarchar(150), Valor int, Minimo int, Maximo int);
    INSERT @Novos VALUES
        ('SEGURANCA.LOGIN.MAX_FALHAS', N'Falhas consecutivas antes do bloqueio temporário', 5, 3, 5),
        ('SEGURANCA.LOGIN.BLOQUEIO_MINUTOS', N'Duração do bloqueio temporário de login, em minutos', 15, 15, 60),
        ('SEGURANCA.SESSOES.DURACAO_DIAS', N'Prazo máximo para novas sessões, em dias', 30, 1, 30);

    INSERT admin.ParametrosSistema (Chave, Nome, Descricao, Valor, TipoValor, Grupo, Editavel, Ativo)
    SELECT n.Chave, n.Nome, CONCAT(N'Mínimo: ', n.Minimo, N'; máximo: ', n.Maximo),
        CONVERT(nvarchar(20), n.Valor), 'INTEIRO', 'SEGURANCA', 1, 1
    FROM @Novos n
    WHERE NOT EXISTS (SELECT 1 FROM admin.ParametrosSistema WITH (UPDLOCK,HOLDLOCK) WHERE Chave = n.Chave);

    IF EXISTS (SELECT 1 FROM @Novos n JOIN admin.ParametrosSistema p ON p.Chave = n.Chave
        WHERE p.TipoValor <> 'INTEIRO' OR p.Ativo <> 1 OR TRY_CONVERT(int, p.Valor) IS NULL
            OR TRY_CONVERT(int, p.Valor) NOT BETWEEN n.Minimo AND n.Maximo)
        THROW 51003, N'Parâmetro de autenticação existente incompatível. Valores preservados.', 1;

    INSERT admin.Permissoes (Codigo, Nome, Modulo, Descricao)
    SELECT 'SEGURANCA.GERIR_POLITICA_AUTENTICACAO', N'Gerir política numérica de autenticação',
        'SEGURANCA', N'Autoriza alterações e restaurações de parâmetros de senhas, bloqueio de login e sessões.'
    WHERE NOT EXISTS (SELECT 1 FROM admin.Permissoes WITH (UPDLOCK,HOLDLOCK)
        WHERE Codigo = 'SEGURANCA.GERIR_POLITICA_AUTENTICACAO');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
