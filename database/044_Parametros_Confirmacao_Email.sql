SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe', N'ParallelMe_Dev', N'ParallelMe_Test')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    DECLARE @Parametros table (Chave varchar(150), Nome nvarchar(300), Valor int, Minimo int, Maximo int);
    INSERT @Parametros VALUES
        ('USUARIOS.CONFIRMACAO_EMAIL.VALIDADE_MINUTOS', N'Validade do código de e-mail em minutos', 10, 1, 60),
        ('USUARIOS.CONFIRMACAO_EMAIL.MAX_TENTATIVAS', N'Máximo de tentativas por código de e-mail', 5, 1, 10),
        ('USUARIOS.CONFIRMACAO_EMAIL.REENVIO_SEGUNDOS', N'Intervalo de reenvio do código de e-mail em segundos', 60, 30, 3600);

    INSERT admin.ParametrosSistema (Chave, Nome, Descricao, Valor, TipoValor, Grupo, Editavel, Ativo)
    SELECT p.Chave, p.Nome, CONCAT(N'Mínimo: ',p.Minimo,N'; máximo: ',p.Maximo),
           CONVERT(nvarchar(20),p.Valor), 'INTEIRO', 'USUARIOS', 1, 1
    FROM @Parametros p
    WHERE NOT EXISTS (SELECT 1 FROM admin.ParametrosSistema a WITH (UPDLOCK,HOLDLOCK) WHERE a.Chave = p.Chave);

    IF EXISTS (SELECT 1 FROM @Parametros p LEFT JOIN admin.ParametrosSistema a ON a.Chave=p.Chave
        WHERE a.Chave IS NULL OR a.TipoValor <> 'INTEIRO' OR a.Ativo <> 1 OR TRY_CONVERT(int,a.Valor) IS NULL
        OR TRY_CONVERT(int,a.Valor) NOT BETWEEN p.Minimo AND p.Maximo)
        THROW 51002, N'Parâmetro inválido ou inativo. Os valores existentes foram preservados.', 1;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
