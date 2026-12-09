/*
================================================================================
ParallelMe - Script 013
Modulo: Central de Ajuda e Suporte
Banco-alvo: ParallelMe_Dev
Compatibilidade: SQL Server 2022 (160) / SQL Server 2025

Tabelas:
  suporte.Categorias
  suporte.Artigos
  suporte.HistoricoArtigos
  suporte.StatusChamado
  suporte.Chamados
  suporte.MensagensChamado
  suporte.AnexosChamado
  suporte.HistoricoChamado

Regras contempladas:
  - Artigos de ajuda e tutoriais administrados pelo painel.
  - Conteudo com rascunho, publicacao e arquivamento.
  - Historico de revisoes dos artigos.
  - Chamados com protocolo numerico unico.
  - Status: ABERTO, EM_ATENDIMENTO, AGUARDANDO_USUARIO, RESOLVIDO e ENCERRADO.
  - Mensagens e historico de atendimento.
  - Anexos de imagem/documento com metadados; arquivos ficam no armazenamento.
  - Notas internas de suporte separadas das mensagens visiveis ao solicitante.

IMPORTANTE:
  - Execute SOMENTE em ParallelMe_Dev. Nunca execute em producao.
  - O script e idempotente para tabelas, indices e dados iniciais.
  - A API devera validar permissoes, visibilidade de notas internas,
    transicoes de status, limites de anexos e acesso aos arquivos.
  - Avaliacao de chamados/CSAT fica fora da versao 1.0.
================================================================================
*/
USE [ParallelMe_Dev];
GO
SET NOCOUNT ON;
SET XACT_ABORT ON;
GO

IF DB_NAME() <> N'ParallelMe_Dev'
    THROW 50013, 'Execucao cancelada: o banco atual nao e ParallelMe_Dev.', 1;
GO

IF SCHEMA_ID(N'suporte') IS NULL
    EXEC(N'CREATE SCHEMA [suporte] AUTHORIZATION [dbo];');
GO

BEGIN TRY
    BEGIN TRANSACTION;

    /* 1. Categorias dos artigos e chamados. */
    IF OBJECT_ID(N'suporte.Categorias', N'U') IS NULL
    BEGIN
        CREATE TABLE suporte.Categorias
        (
            CategoriaSuporteId SMALLINT IDENTITY(1,1) NOT NULL,
            Codigo              VARCHAR(40) NOT NULL,
            Nome                NVARCHAR(120) NOT NULL,
            Descricao           NVARCHAR(400) NULL,
            Ativa               BIT NOT NULL
                CONSTRAINT DF_SuporteCategorias_Ativa DEFAULT (1),
            OrdemExibicao       SMALLINT NOT NULL
                CONSTRAINT DF_SuporteCategorias_Ordem DEFAULT (0),
            DataCriacao         DATETIME2(3) NOT NULL
                CONSTRAINT DF_SuporteCategorias_Criacao DEFAULT SYSUTCDATETIME(),

            CONSTRAINT PK_SuporteCategorias PRIMARY KEY (CategoriaSuporteId),
            CONSTRAINT UQ_SuporteCategorias_Codigo UNIQUE (Codigo),
            CONSTRAINT CK_SuporteCategorias_Codigo
                CHECK (LEN(LTRIM(RTRIM(Codigo))) > 0)
        );
    END;

    /* 2. Artigos e tutoriais publicados na Central de Ajuda. */
    IF OBJECT_ID(N'suporte.Artigos', N'U') IS NULL
    BEGIN
        CREATE TABLE suporte.Artigos
        (
            ArtigoId             UNIQUEIDENTIFIER NOT NULL
                CONSTRAINT DF_SuporteArtigos_Id DEFAULT NEWSEQUENTIALID(),
            CategoriaSuporteId   SMALLINT NULL,
            TipoConteudo         VARCHAR(15) NOT NULL,
            Slug                 VARCHAR(180) NOT NULL,
            Titulo               NVARCHAR(200) NOT NULL,
            Resumo               NVARCHAR(500) NULL,
            Conteudo             NVARCHAR(MAX) NOT NULL,
            StatusPublicacao     VARCHAR(15) NOT NULL
                CONSTRAINT DF_SuporteArtigos_Status DEFAULT ('RASCUNHO'),
            OrdemExibicao        SMALLINT NOT NULL
                CONSTRAINT DF_SuporteArtigos_Ordem DEFAULT (0),
            AutorUsuarioId       UNIQUEIDENTIFIER NOT NULL,
            PublicadoPorUsuarioId UNIQUEIDENTIFIER NULL,
            VersaoAtual          INT NOT NULL
                CONSTRAINT DF_SuporteArtigos_Versao DEFAULT (1),
            DataCriacao          DATETIME2(3) NOT NULL
                CONSTRAINT DF_SuporteArtigos_Criacao DEFAULT SYSUTCDATETIME(),
            DataAlteracao        DATETIME2(3) NULL,
            DataPublicacao       DATETIME2(3) NULL,

            CONSTRAINT PK_SuporteArtigos PRIMARY KEY (ArtigoId),
            CONSTRAINT UQ_SuporteArtigos_Slug UNIQUE (Slug),
            CONSTRAINT FK_SuporteArtigos_Categoria FOREIGN KEY (CategoriaSuporteId)
                REFERENCES suporte.Categorias(CategoriaSuporteId),
            CONSTRAINT FK_SuporteArtigos_Autor FOREIGN KEY (AutorUsuarioId)
                REFERENCES usuarios.Usuarios(UsuarioId),
            CONSTRAINT FK_SuporteArtigos_Publicador FOREIGN KEY (PublicadoPorUsuarioId)
                REFERENCES usuarios.Usuarios(UsuarioId),
            CONSTRAINT CK_SuporteArtigos_Tipo
                CHECK (TipoConteudo IN ('ARTIGO','TUTORIAL')),
            CONSTRAINT CK_SuporteArtigos_Status
                CHECK (StatusPublicacao IN ('RASCUNHO','PUBLICADO','ARQUIVADO')),
            CONSTRAINT CK_SuporteArtigos_Versao CHECK (VersaoAtual >= 1),
            CONSTRAINT CK_SuporteArtigos_Conteudo
                CHECK (LEN(LTRIM(RTRIM(Conteudo))) > 0)
        );
    END;

    /* 3. Revisoes: preserva o conteudo anterior a cada alteracao editorial. */
    IF OBJECT_ID(N'suporte.HistoricoArtigos', N'U') IS NULL
    BEGIN
        CREATE TABLE suporte.HistoricoArtigos
        (
            HistoricoArtigoId   BIGINT IDENTITY(1,1) NOT NULL,
            ArtigoId            UNIQUEIDENTIFIER NOT NULL,
            NumeroVersao        INT NOT NULL,
            CategoriaSuporteId  SMALLINT NULL,
            TipoConteudo        VARCHAR(15) NOT NULL,
            Titulo              NVARCHAR(200) NOT NULL,
            Resumo              NVARCHAR(500) NULL,
            Conteudo            NVARCHAR(MAX) NOT NULL,
            StatusPublicacao    VARCHAR(15) NOT NULL,
            AlteradoPorUsuarioId UNIQUEIDENTIFIER NOT NULL,
            MotivoAlteracao     NVARCHAR(500) NULL,
            DataRegistro        DATETIME2(3) NOT NULL
                CONSTRAINT DF_HistoricoArtigos_Data DEFAULT SYSUTCDATETIME(),

            CONSTRAINT PK_SuporteHistoricoArtigos PRIMARY KEY (HistoricoArtigoId),
            CONSTRAINT UQ_SuporteHistoricoArtigos_Versao UNIQUE (ArtigoId, NumeroVersao),
            CONSTRAINT FK_SuporteHistoricoArtigos_Artigo FOREIGN KEY (ArtigoId)
                REFERENCES suporte.Artigos(ArtigoId),
            CONSTRAINT FK_SuporteHistoricoArtigos_Categoria FOREIGN KEY (CategoriaSuporteId)
                REFERENCES suporte.Categorias(CategoriaSuporteId),
            CONSTRAINT FK_SuporteHistoricoArtigos_Usuario FOREIGN KEY (AlteradoPorUsuarioId)
                REFERENCES usuarios.Usuarios(UsuarioId),
            CONSTRAINT CK_SuporteHistoricoArtigos_Versao CHECK (NumeroVersao >= 1),
            CONSTRAINT CK_SuporteHistoricoArtigos_Tipo
                CHECK (TipoConteudo IN ('ARTIGO','TUTORIAL')),
            CONSTRAINT CK_SuporteHistoricoArtigos_Status
                CHECK (StatusPublicacao IN ('RASCUNHO','PUBLICADO','ARQUIVADO'))
        );
    END;

    /* 4. Catalogo de status dos chamados. */
    IF OBJECT_ID(N'suporte.StatusChamado', N'U') IS NULL
    BEGIN
        CREATE TABLE suporte.StatusChamado
        (
            StatusChamadoId TINYINT IDENTITY(1,1) NOT NULL,
            Codigo          VARCHAR(30) NOT NULL,
            Nome            NVARCHAR(80) NOT NULL,
            OrdemFluxo      TINYINT NOT NULL,
            Finalizador     BIT NOT NULL
                CONSTRAINT DF_StatusChamado_Finalizador DEFAULT (0),
            Ativo           BIT NOT NULL
                CONSTRAINT DF_StatusChamado_Ativo DEFAULT (1),

            CONSTRAINT PK_SuporteStatusChamado PRIMARY KEY (StatusChamadoId),
            CONSTRAINT UQ_SuporteStatusChamado_Codigo UNIQUE (Codigo)
        );
    END;

    IF NOT EXISTS (SELECT 1 FROM suporte.StatusChamado WHERE Codigo = 'ABERTO')
        INSERT suporte.StatusChamado (Codigo, Nome, OrdemFluxo, Finalizador)
        VALUES ('ABERTO', N'Aberto', 1, 0);

    IF NOT EXISTS (SELECT 1 FROM suporte.StatusChamado WHERE Codigo = 'EM_ATENDIMENTO')
        INSERT suporte.StatusChamado (Codigo, Nome, OrdemFluxo, Finalizador)
        VALUES ('EM_ATENDIMENTO', N'Em atendimento', 2, 0);

    IF NOT EXISTS (SELECT 1 FROM suporte.StatusChamado WHERE Codigo = 'AGUARDANDO_USUARIO')
        INSERT suporte.StatusChamado (Codigo, Nome, OrdemFluxo, Finalizador)
        VALUES ('AGUARDANDO_USUARIO', N'Aguardando usuário', 3, 0);

    IF NOT EXISTS (SELECT 1 FROM suporte.StatusChamado WHERE Codigo = 'RESOLVIDO')
        INSERT suporte.StatusChamado (Codigo, Nome, OrdemFluxo, Finalizador)
        VALUES ('RESOLVIDO', N'Resolvido', 4, 1);

    IF NOT EXISTS (SELECT 1 FROM suporte.StatusChamado WHERE Codigo = 'ENCERRADO')
        INSERT suporte.StatusChamado (Codigo, Nome, OrdemFluxo, Finalizador)
        VALUES ('ENCERRADO', N'Encerrado', 5, 1);

    /* Categorias iniciais; a Administracao podera incluir outras. */
    IF NOT EXISTS (SELECT 1 FROM suporte.Categorias WHERE Codigo = 'CONTA_ACESSO')
        INSERT suporte.Categorias (Codigo, Nome, Descricao, OrdemExibicao)
        VALUES ('CONTA_ACESSO', N'Conta e acesso', N'Registro, login, senha e seguranca da conta.', 1);

    IF NOT EXISTS (SELECT 1 FROM suporte.Categorias WHERE Codigo = 'VIDAS_CONTEUDO')
        INSERT suporte.Categorias (Codigo, Nome, Descricao, OrdemExibicao)
        VALUES ('VIDAS_CONTEUDO', N'Vidas, histórias e memórias', N'Criacao, organizacao, compartilhamento e conteudo das vidas.', 2);

    IF NOT EXISTS (SELECT 1 FROM suporte.Categorias WHERE Codigo = 'INTELIGENCIA_ARTIFICIAL')
        INSERT suporte.Categorias (Codigo, Nome, Descricao, OrdemExibicao)
        VALUES ('INTELIGENCIA_ARTIFICIAL', N'Inteligencia artificial', N'Conversas, modelos, limites e creditos de IA.', 3);

    IF NOT EXISTS (SELECT 1 FROM suporte.Categorias WHERE Codigo = 'ASSINATURAS_PAGAMENTOS')
        INSERT suporte.Categorias (Codigo, Nome, Descricao, OrdemExibicao)
        VALUES ('ASSINATURAS_PAGAMENTOS', N'Assinaturas e pagamentos', N'Planos, cobrancas, compras e reembolsos.', 4);

    IF NOT EXISTS (SELECT 1 FROM suporte.Categorias WHERE Codigo = 'ARMAZENAMENTO_ARQUIVOS')
        INSERT suporte.Categorias (Codigo, Nome, Descricao, OrdemExibicao)
        VALUES ('ARMAZENAMENTO_ARQUIVOS', N'Armazenamento e arquivos', N'Anexos, espaco e recuperacao de arquivos.', 5);

    IF NOT EXISTS (SELECT 1 FROM suporte.Categorias WHERE Codigo = 'BUG_PROBLEMA_TECNICO')
        INSERT suporte.Categorias (Codigo, Nome, Descricao, OrdemExibicao)
        VALUES ('BUG_PROBLEMA_TECNICO', N'Problema tecnico', N'Falhas, erros e comportamento inesperado.', 6);

    IF NOT EXISTS (SELECT 1 FROM suporte.Categorias WHERE Codigo = 'SUGESTAO_OUTROS')
        INSERT suporte.Categorias (Codigo, Nome, Descricao, OrdemExibicao)
        VALUES ('SUGESTAO_OUTROS', N'Sugestoes e outros assuntos', N'Sugestoes e solicitacoes gerais.', 7);

    /* 5. Chamados: NumeroProtocolo e gerado automaticamente pelo SQL Server.
       A interface pode exibi-lo como PM-00000100, por exemplo. */
    IF OBJECT_ID(N'suporte.Chamados', N'U') IS NULL
    BEGIN
        CREATE TABLE suporte.Chamados
        (
            ChamadoId          UNIQUEIDENTIFIER NOT NULL
                CONSTRAINT DF_SuporteChamados_Id DEFAULT NEWSEQUENTIALID(),
            NumeroProtocolo    BIGINT IDENTITY(100000,1) NOT NULL,
            UsuarioSolicitanteId UNIQUEIDENTIFIER NOT NULL,
            CategoriaSuporteId SMALLINT NOT NULL,
            StatusChamadoId    TINYINT NOT NULL,
            Assunto            NVARCHAR(200) NOT NULL,
            DescricaoInicial   NVARCHAR(4000) NOT NULL,
            Prioridade         VARCHAR(15) NOT NULL
                CONSTRAINT DF_SuporteChamados_Prioridade DEFAULT ('NORMAL'),
            Origem             VARCHAR(10) NOT NULL
                CONSTRAINT DF_SuporteChamados_Origem DEFAULT ('APP'),
            ResponsavelUsuarioId UNIQUEIDENTIFIER NULL,
            DataCriacao        DATETIME2(3) NOT NULL
                CONSTRAINT DF_SuporteChamados_Criacao DEFAULT SYSUTCDATETIME(),
            DataAtualizacao    DATETIME2(3) NOT NULL
                CONSTRAINT DF_SuporteChamados_Atualizacao DEFAULT SYSUTCDATETIME(),
            DataResolucao      DATETIME2(3) NULL,
            DataEncerramento   DATETIME2(3) NULL,

            CONSTRAINT PK_SuporteChamados PRIMARY KEY (ChamadoId),
            CONSTRAINT UQ_SuporteChamados_Protocolo UNIQUE (NumeroProtocolo),
            CONSTRAINT FK_SuporteChamados_Solicitante FOREIGN KEY (UsuarioSolicitanteId)
                REFERENCES usuarios.Usuarios(UsuarioId),
            CONSTRAINT FK_SuporteChamados_Categoria FOREIGN KEY (CategoriaSuporteId)
                REFERENCES suporte.Categorias(CategoriaSuporteId),
            CONSTRAINT FK_SuporteChamados_Status FOREIGN KEY (StatusChamadoId)
                REFERENCES suporte.StatusChamado(StatusChamadoId),
            CONSTRAINT FK_SuporteChamados_Responsavel FOREIGN KEY (ResponsavelUsuarioId)
                REFERENCES usuarios.Usuarios(UsuarioId),
            CONSTRAINT CK_SuporteChamados_Prioridade
                CHECK (Prioridade IN ('BAIXA','NORMAL','ALTA','CRITICA')),
            CONSTRAINT CK_SuporteChamados_Origem CHECK (Origem IN ('APP','WEB')),
            CONSTRAINT CK_SuporteChamados_Assunto
                CHECK (LEN(LTRIM(RTRIM(Assunto))) > 0),
            CONSTRAINT CK_SuporteChamados_Descricao
                CHECK (LEN(LTRIM(RTRIM(DescricaoInicial))) > 0)
        );
    END;

    /* 6. Mensagens publicas e notas internas da equipe de suporte. */
    IF OBJECT_ID(N'suporte.MensagensChamado', N'U') IS NULL
    BEGIN
        CREATE TABLE suporte.MensagensChamado
        (
            MensagemChamadoId UNIQUEIDENTIFIER NOT NULL
                CONSTRAINT DF_SuporteMensagens_Id DEFAULT NEWSEQUENTIALID(),
            ChamadoId         UNIQUEIDENTIFIER NOT NULL,
            AutorUsuarioId    UNIQUEIDENTIFIER NOT NULL,
            TipoAutor         VARCHAR(15) NOT NULL,
            Mensagem          NVARCHAR(MAX) NOT NULL,
            NotaInterna       BIT NOT NULL
                CONSTRAINT DF_SuporteMensagens_NotaInterna DEFAULT (0),
            DataCriacao       DATETIME2(3) NOT NULL
                CONSTRAINT DF_SuporteMensagens_Criacao DEFAULT SYSUTCDATETIME(),

            CONSTRAINT PK_SuporteMensagensChamado PRIMARY KEY (MensagemChamadoId),
            CONSTRAINT FK_SuporteMensagens_Chamado FOREIGN KEY (ChamadoId)
                REFERENCES suporte.Chamados(ChamadoId),
            CONSTRAINT FK_SuporteMensagens_Autor FOREIGN KEY (AutorUsuarioId)
                REFERENCES usuarios.Usuarios(UsuarioId),
            CONSTRAINT CK_SuporteMensagens_TipoAutor
                CHECK (TipoAutor IN ('USUARIO','SUPORTE')),
            CONSTRAINT CK_SuporteMensagens_Texto
                CHECK (LEN(LTRIM(RTRIM(Mensagem))) > 0 AND DATALENGTH(Mensagem) <= 12000)
        );
    END;

    /* 7. Metadados dos anexos. O binario fica no servico de armazenamento. */
    IF OBJECT_ID(N'suporte.AnexosChamado', N'U') IS NULL
    BEGIN
        CREATE TABLE suporte.AnexosChamado
        (
            AnexoChamadoId    UNIQUEIDENTIFIER NOT NULL
                CONSTRAINT DF_SuporteAnexos_Id DEFAULT NEWSEQUENTIALID(),
            ChamadoId         UNIQUEIDENTIFIER NOT NULL,
            MensagemChamadoId UNIQUEIDENTIFIER NULL,
            EnviadoPorUsuarioId UNIQUEIDENTIFIER NOT NULL,
            NomeArquivo       NVARCHAR(260) NOT NULL,
            NomeArmazenado    NVARCHAR(260) NOT NULL,
            ChaveArmazenamento NVARCHAR(700) NOT NULL,
            TipoMime          VARCHAR(150) NOT NULL,
            TamanhoBytes      BIGINT NOT NULL,
            HashSHA256        CHAR(64) NULL,
            DataEnvio         DATETIME2(3) NOT NULL
                CONSTRAINT DF_SuporteAnexos_Data DEFAULT SYSUTCDATETIME(),
            Excluido           BIT NOT NULL
                CONSTRAINT DF_SuporteAnexos_Excluido DEFAULT (0),
            DataExclusao      DATETIME2(3) NULL,

            CONSTRAINT PK_SuporteAnexosChamado PRIMARY KEY (AnexoChamadoId),
            CONSTRAINT FK_SuporteAnexos_Chamado FOREIGN KEY (ChamadoId)
                REFERENCES suporte.Chamados(ChamadoId),
            CONSTRAINT FK_SuporteAnexos_Mensagem FOREIGN KEY (MensagemChamadoId)
                REFERENCES suporte.MensagensChamado(MensagemChamadoId),
            CONSTRAINT FK_SuporteAnexos_Usuario FOREIGN KEY (EnviadoPorUsuarioId)
                REFERENCES usuarios.Usuarios(UsuarioId),
            CONSTRAINT CK_SuporteAnexos_Tamanho CHECK (TamanhoBytes > 0),
            CONSTRAINT CK_SuporteAnexos_Hash
                CHECK (HashSHA256 IS NULL OR LEN(HashSHA256) = 64)
        );
    END;

    /* 8. Trilha de auditoria do atendimento e das mudancas do chamado. */
    IF OBJECT_ID(N'suporte.HistoricoChamado', N'U') IS NULL
    BEGIN
        CREATE TABLE suporte.HistoricoChamado
        (
            HistoricoChamadoId BIGINT IDENTITY(1,1) NOT NULL,
            ChamadoId          UNIQUEIDENTIFIER NOT NULL,
            UsuarioResponsavelId UNIQUEIDENTIFIER NULL,
            TipoEvento         VARCHAR(30) NOT NULL,
            StatusAnteriorId   TINYINT NULL,
            StatusNovoId       TINYINT NULL,
            Descricao          NVARCHAR(1000) NULL,
            DadosAdicionaisJson NVARCHAR(MAX) NULL,
            DataEvento         DATETIME2(3) NOT NULL
                CONSTRAINT DF_SuporteHistorico_Data DEFAULT SYSUTCDATETIME(),

            CONSTRAINT PK_SuporteHistoricoChamado PRIMARY KEY (HistoricoChamadoId),
            CONSTRAINT FK_SuporteHistorico_Chamado FOREIGN KEY (ChamadoId)
                REFERENCES suporte.Chamados(ChamadoId),
            CONSTRAINT FK_SuporteHistorico_Usuario FOREIGN KEY (UsuarioResponsavelId)
                REFERENCES usuarios.Usuarios(UsuarioId),
            CONSTRAINT FK_SuporteHistorico_StatusAnterior FOREIGN KEY (StatusAnteriorId)
                REFERENCES suporte.StatusChamado(StatusChamadoId),
            CONSTRAINT FK_SuporteHistorico_StatusNovo FOREIGN KEY (StatusNovoId)
                REFERENCES suporte.StatusChamado(StatusChamadoId),
            CONSTRAINT CK_SuporteHistorico_TipoEvento
                CHECK (TipoEvento IN
                    ('CRIACAO','MENSAGEM','ALTERACAO_STATUS','ATRIBUICAO',
                     'ANEXO','ALTERACAO_PRIORIDADE','REABERTURA','ENCERRAMENTO')),
            CONSTRAINT CK_SuporteHistorico_Json
                CHECK (DadosAdicionaisJson IS NULL OR ISJSON(DadosAdicionaisJson) = 1)
        );
    END;

    /* Indices para consultas frequentes da Central de Ajuda e do painel. */
    IF NOT EXISTS (SELECT 1 FROM sys.indexes
        WHERE object_id = OBJECT_ID(N'suporte.Artigos')
          AND name = N'IX_SuporteArtigos_Publicacao_Categoria')
        CREATE INDEX IX_SuporteArtigos_Publicacao_Categoria
            ON suporte.Artigos(StatusPublicacao, CategoriaSuporteId, OrdemExibicao)
            INCLUDE (TipoConteudo, Titulo, Resumo, DataPublicacao);

    IF NOT EXISTS (SELECT 1 FROM sys.indexes
        WHERE object_id = OBJECT_ID(N'suporte.HistoricoArtigos')
          AND name = N'IX_SuporteHistoricoArtigos_Artigo_Versao')
        CREATE INDEX IX_SuporteHistoricoArtigos_Artigo_Versao
            ON suporte.HistoricoArtigos(ArtigoId, NumeroVersao DESC);

    IF NOT EXISTS (SELECT 1 FROM sys.indexes
        WHERE object_id = OBJECT_ID(N'suporte.Chamados')
          AND name = N'IX_SuporteChamados_Usuario_Data')
        CREATE INDEX IX_SuporteChamados_Usuario_Data
            ON suporte.Chamados(UsuarioSolicitanteId, DataCriacao DESC)
            INCLUDE (NumeroProtocolo, StatusChamadoId, CategoriaSuporteId, Assunto);

    IF NOT EXISTS (SELECT 1 FROM sys.indexes
        WHERE object_id = OBJECT_ID(N'suporte.Chamados')
          AND name = N'IX_SuporteChamados_Status_Atualizacao')
        CREATE INDEX IX_SuporteChamados_Status_Atualizacao
            ON suporte.Chamados(StatusChamadoId, DataAtualizacao DESC)
            INCLUDE (NumeroProtocolo, CategoriaSuporteId, ResponsavelUsuarioId, Prioridade);

    IF NOT EXISTS (SELECT 1 FROM sys.indexes
        WHERE object_id = OBJECT_ID(N'suporte.MensagensChamado')
          AND name = N'IX_SuporteMensagens_Chamado_Data')
        CREATE INDEX IX_SuporteMensagens_Chamado_Data
            ON suporte.MensagensChamado(ChamadoId, DataCriacao);

    IF NOT EXISTS (SELECT 1 FROM sys.indexes
        WHERE object_id = OBJECT_ID(N'suporte.AnexosChamado')
          AND name = N'IX_SuporteAnexos_Chamado_Data')
        CREATE INDEX IX_SuporteAnexos_Chamado_Data
            ON suporte.AnexosChamado(ChamadoId, DataEnvio)
            INCLUDE (MensagemChamadoId, Excluido);

    IF NOT EXISTS (SELECT 1 FROM sys.indexes
        WHERE object_id = OBJECT_ID(N'suporte.HistoricoChamado')
          AND name = N'IX_SuporteHistorico_Chamado_Data')
        CREATE INDEX IX_SuporteHistorico_Chamado_Data
            ON suporte.HistoricoChamado(ChamadoId, DataEvento DESC)
            INCLUDE (TipoEvento, StatusAnteriorId, StatusNovoId);

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

/* Conferencia das tabelas do modulo. */
SELECT
    s.name AS SchemaName,
    t.name AS Tabela
FROM sys.tables AS t
INNER JOIN sys.schemas AS s ON s.schema_id = t.schema_id
WHERE s.name = N'suporte'
ORDER BY t.name;

SELECT COUNT(*) AS TotalTabelasModuloSuporte
FROM sys.tables AS t
INNER JOIN sys.schemas AS s ON s.schema_id = t.schema_id
WHERE s.name = N'suporte';

SELECT Codigo, Nome, OrdemFluxo, Finalizador
FROM suporte.StatusChamado
ORDER BY OrdemFluxo;

SELECT Codigo, Nome, Ativa, OrdemExibicao
FROM suporte.Categorias
ORDER BY OrdemExibicao;
