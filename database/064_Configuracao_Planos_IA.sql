SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'ia.ConfiguracoesPlano', N'U') IS NULL
    THROW 51002, N'Execute primeiro o script de provedores e modelos de IA.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    DECLARE @funcao uniqueidentifier = (SELECT FuncaoId FROM ia.Funcoes WHERE Codigo = N'CONVERSA');
    IF @funcao IS NULL THROW 51003, N'Função CONVERSA ausente.', 1;

    IF NOT EXISTS (SELECT 1 FROM ia.Provedores WITH (UPDLOCK,HOLDLOCK) WHERE Codigo = N'OPENAI')
        INSERT ia.Provedores (Codigo, Nome, URLBase, ReferenciaCredencial)
        VALUES (N'OPENAI', N'OpenAI', N'https://api.openai.com/v1', N'OpenAI:ApiKey');

    DECLARE @provedor uniqueidentifier = (SELECT ProvedorId FROM ia.Provedores WHERE Codigo = N'OPENAI');
    INSERT ia.Modelos (ProvedorId, CodigoModelo, NomeExibicao)
    SELECT @provedor, v.Codigo, v.Nome
    FROM (VALUES (N'gpt-4.1-nano', N'GPT-4.1 nano'), (N'gpt-4.1-mini', N'GPT-4.1 mini'),
        (N'gpt-4.1', N'GPT-4.1')) v(Codigo, Nome)
    WHERE NOT EXISTS (SELECT 1 FROM ia.Modelos m WHERE m.ProvedorId = @provedor AND m.CodigoModelo = v.Codigo);

    INSERT ia.ConfiguracoesPlano (CodigoPlano, FuncaoId, ModeloId, ParametrosJson, VersaoConfiguracao)
    SELECT v.Plano, @funcao, m.ModeloId, v.Parametros,
        COALESCE((SELECT MAX(p.VersaoConfiguracao) FROM ia.ConfiguracoesPlano p
            WHERE p.CodigoPlano = v.Plano AND p.FuncaoId = @funcao), 0) + 1
    FROM (VALUES
        ('A', N'gpt-4.1-nano', N'{"creditosPorResposta":1,"maxTokensSaida":512}'),
        ('B', N'gpt-4.1-mini', N'{"creditosPorResposta":2,"maxTokensSaida":1024}'),
        ('C', N'gpt-4.1-mini', N'{"creditosPorResposta":3,"maxTokensSaida":1536,"modeloComplexo":"gpt-4.1","limiarCaracteres":3000}')
    ) v(Plano, Modelo, Parametros)
    JOIN ia.Modelos m ON m.ProvedorId = @provedor AND m.CodigoModelo = v.Modelo
    WHERE NOT EXISTS (SELECT 1 FROM ia.ConfiguracoesPlano p WITH (UPDLOCK,HOLDLOCK)
        WHERE p.CodigoPlano = v.Plano AND p.FuncaoId = @funcao);

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
