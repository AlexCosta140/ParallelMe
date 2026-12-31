SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'ia.ConfiguracoesPersonalidadeEscopo', N'U') IS NULL
    THROW 51002, N'Execute os scripts 018 e 020 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF COL_LENGTH(N'ia.ConfiguracoesPersonalidade', N'EstiloPersonalizado') IS NULL
        ALTER TABLE ia.ConfiguracoesPersonalidade ADD EstiloPersonalizado nvarchar(1000) NULL;
    IF COL_LENGTH(N'ia.ConfiguracoesPersonalidadeEscopo', N'EstiloPersonalizado') IS NULL
        ALTER TABLE ia.ConfiguracoesPersonalidadeEscopo ADD EstiloPersonalizado nvarchar(1000) NULL;

    INSERT ia.Personalidades (Codigo, Nome, InstrucoesEstilo, OrdemExibicao)
    SELECT v.Codigo, v.Nome, v.Estilo, v.Ordem
    FROM (VALUES
        (N'AMIGAVEL', N'Amigável', N'Use um tom acolhedor, cordial e informal.', 2),
        (N'PROFISSIONAL', N'Profissional', N'Use um tom formal, direto e respeitoso.', 3),
        (N'CRIATIVA', N'Criativa', N'Use uma linguagem imaginativa e exemplos originais quando forem pertinentes.', 4),
        (N'ANALITICA', N'Analítica', N'Organize o raciocínio, explicite critérios e apresente incertezas relevantes.', 5),
        (N'PERSONALIZADA', N'Personalizada', N'Adapte o tom conforme a preferência de estilo informada.', 6)
    ) v(Codigo, Nome, Estilo, Ordem)
    WHERE NOT EXISTS (SELECT 1 FROM ia.Personalidades p WHERE p.Codigo = v.Codigo);

    EXEC(N'CREATE OR ALTER FUNCTION ia.PersonalidadeEfetiva(
        @UsuarioId uniqueidentifier, @VidaId uniqueidentifier, @ConversaId uniqueidentifier)
    RETURNS TABLE AS RETURN
    (
        SELECT TOP (1) p.PersonalidadeId, p.Codigo, p.Nome, candidatos.Escopo,
            LEFT(p.InstrucoesEstilo, 2000) AS InstrucoesEstilo, candidatos.EstiloPersonalizado
        FROM (
            SELECT c.PersonalidadeId, c.EstiloPersonalizado,
                CASE WHEN c.ConversaId IS NOT NULL THEN 4 ELSE 3 END AS Escopo
            FROM ia.ConfiguracoesPersonalidadeEscopo c
            WHERE c.Ativa = 1 AND (c.ConversaId = @ConversaId OR c.VidaId = @VidaId)
            UNION ALL
            SELECT c.PersonalidadeId, c.EstiloPersonalizado, c.Escopo
            FROM ia.ConfiguracoesPersonalidade c
            WHERE c.Ativa = 1 AND (c.Escopo = 1 OR c.UsuarioId = @UsuarioId)
        ) candidatos
        JOIN ia.Personalidades p ON p.PersonalidadeId = candidatos.PersonalidadeId AND p.Ativa = 1
        ORDER BY candidatos.Escopo DESC
    )');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
