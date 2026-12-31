SELECT
    DB_NAME() AS Banco,
    OBJECT_ID(N'suporte.Categorias', N'U') AS Categorias,
    OBJECT_ID(N'suporte.MetasAtendimento', N'U') AS MetasAtendimento,
    OBJECT_ID(N'suporte.PrazosChamados', N'V') AS PrazosChamados;