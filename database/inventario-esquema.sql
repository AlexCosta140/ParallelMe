/*
  ParallelMe — inventário somente leitura para SQL Server 2022/2025.
  Selecione ParallelMe_Dev no SSMS antes de executar.
  Os resultados contêm metadados do esquema, sem registros da aplicação.
  Para gerar a atualização, prefira compartilhar também os scripts 001–030
  ou o .sql de esquema gerado pelo SSMS (opção "Somente esquema").
*/
SET NOCOUNT ON;

IF DB_NAME() <> N'ParallelMe_Dev' AND DB_NAME() <> N'ParallelMe_Test'
    THROW 50000, 'Selecione ParallelMe_Dev ou ParallelMe_Test antes de executar.', 1;

DECLARE @Schemas table (Nome sysname PRIMARY KEY);
INSERT INTO @Schemas (Nome) VALUES
    (N'usuarios'), (N'seguranca'), (N'privacidade'), (N'vidas'),
    (N'memorias'), (N'ia'), (N'assinaturas'), (N'pagamentos'),
    (N'armazenamento'), (N'notificacoes'), (N'suporte'), (N'admin');

SELECT DB_NAME() AS Banco, d.compatibility_level AS NivelCompatibilidade
FROM sys.databases AS d
WHERE d.database_id = DB_ID();

SELECT e.Nome AS [Schema], CAST(CASE WHEN s.schema_id IS NULL THEN 0 ELSE 1 END AS bit) AS Presente
FROM @Schemas AS e
LEFT JOIN sys.schemas AS s ON s.name = e.Nome
ORDER BY e.Nome;

SELECT s.name AS [Schema], t.name AS Tabela, c.column_id AS Ordem, c.name AS Coluna,
       TYPE_NAME(c.user_type_id) AS Tipo, c.max_length AS ComprimentoBytes,
       c.precision AS Precisao, c.scale AS Escala, c.is_nullable AS AceitaNulo,
       c.is_identity AS Identidade, dc.definition AS ValorPadrao, cc.definition AS ColunaCalculada
FROM sys.tables AS t
JOIN sys.schemas AS s ON s.schema_id = t.schema_id
JOIN @Schemas AS e ON e.Nome = s.name
JOIN sys.columns AS c ON c.object_id = t.object_id
LEFT JOIN sys.default_constraints AS dc ON dc.object_id = c.default_object_id
LEFT JOIN sys.computed_columns AS cc ON cc.object_id = c.object_id AND cc.column_id = c.column_id
ORDER BY s.name, t.name, c.column_id;

SELECT s.name AS [Schema], t.name AS Tabela, i.name AS Indice, i.type_desc AS Tipo,
       i.is_primary_key AS ChavePrimaria, i.is_unique AS [Unico], i.filter_definition AS Filtro,
       c.name AS Coluna, ic.key_ordinal AS OrdemChave, ic.is_included_column AS Incluida,
       ic.is_descending_key AS Descendente
FROM sys.tables AS t
JOIN sys.schemas AS s ON s.schema_id = t.schema_id
JOIN @Schemas AS e ON e.Nome = s.name
JOIN sys.indexes AS i ON i.object_id = t.object_id AND i.index_id > 0
JOIN sys.index_columns AS ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
JOIN sys.columns AS c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
ORDER BY s.name, t.name, i.name, ic.index_column_id;

SELECT s.name AS [Schema], t.name AS Tabela, fk.name AS ChaveEstrangeira,
       fkc.constraint_column_id AS Ordem, c.name AS Coluna, sr.name AS SchemaReferencia,
       tr.name AS TabelaReferencia, cr.name AS ColunaReferencia,
       fk.delete_referential_action_desc AS AoExcluir, fk.update_referential_action_desc AS AoAlterar,
       fk.is_disabled AS Desabilitada, fk.is_not_trusted AS NaoValidada
FROM sys.foreign_keys AS fk
JOIN sys.foreign_key_columns AS fkc ON fkc.constraint_object_id = fk.object_id
JOIN sys.tables AS t ON t.object_id = fkc.parent_object_id
JOIN sys.schemas AS s ON s.schema_id = t.schema_id
JOIN @Schemas AS e ON e.Nome = s.name
JOIN sys.columns AS c ON c.object_id = t.object_id AND c.column_id = fkc.parent_column_id
JOIN sys.tables AS tr ON tr.object_id = fkc.referenced_object_id
JOIN sys.schemas AS sr ON sr.schema_id = tr.schema_id
JOIN sys.columns AS cr ON cr.object_id = tr.object_id AND cr.column_id = fkc.referenced_column_id
ORDER BY s.name, t.name, fk.name, fkc.constraint_column_id;

SELECT s.name AS [Schema], t.name AS Tabela, cc.name AS Restricao,
       cc.definition AS Definicao, cc.is_disabled AS Desabilitada, cc.is_not_trusted AS NaoValidada
FROM sys.check_constraints AS cc
JOIN sys.tables AS t ON t.object_id = cc.parent_object_id
JOIN sys.schemas AS s ON s.schema_id = t.schema_id
JOIN @Schemas AS e ON e.Nome = s.name
ORDER BY s.name, t.name, cc.name;
