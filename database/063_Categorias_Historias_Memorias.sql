SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'vidas.CategoriasHistoria', N'U') IS NULL OR OBJECT_ID(N'memorias.Categorias', N'U') IS NULL
    THROW 51002, N'Execute primeiro os scripts dos módulos de histórias e memórias.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    DECLARE @padrao TABLE (Nome nvarchar(100) NOT NULL, Ordem int NOT NULL);
    INSERT @padrao VALUES (N'Família', 1), (N'Pessoal', 2), (N'Profissional', 3), (N'Estudos', 4),
        (N'Projetos', 5), (N'Ficção', 6), (N'Outros', 7);

    INSERT vidas.CategoriasHistoria (Nome, OrdemExibicao, CategoriaSistema)
    SELECT p.Nome, p.Ordem, 1 FROM @padrao p
    WHERE NOT EXISTS (SELECT 1 FROM vidas.CategoriasHistoria c WITH (UPDLOCK,HOLDLOCK)
        WHERE c.VidaId IS NULL AND c.Nome = p.Nome);

    INSERT memorias.Categorias (Nome, OrdemExibicao, CategoriaSistema)
    SELECT p.Nome, p.Ordem, 1 FROM @padrao p
    WHERE NOT EXISTS (SELECT 1 FROM memorias.Categorias c WITH (UPDLOCK,HOLDLOCK)
        WHERE c.VidaId IS NULL AND c.Nome = p.Nome);

    EXEC(N'CREATE OR ALTER VIEW vidas.CategoriasConteudo AS
        SELECT CategoriaHistoriaId AS CategoriaId, VidaId, Nome, Descricao, Icone, Cor, OrdemExibicao,
            CategoriaSistema, Ativa, CAST(1 AS tinyint) AS Tipo
        FROM vidas.CategoriasHistoria
        UNION ALL
        SELECT CategoriaId, VidaId, Nome, Descricao, Icone, Cor, OrdemExibicao,
            CategoriaSistema, Ativa, CAST(2 AS tinyint) AS Tipo
        FROM memorias.Categorias');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
