:ON ERROR EXIT
SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test')
    THROW 51000, N'Selecione ParallelMe_Dev ou ParallelMe_Test antes de executar.', 1;
IF (SELECT compatibility_level FROM sys.databases WHERE database_id = DB_ID()) < 160
    THROW 51001, N'Confirme se o banco usa nível de compatibilidade 160 ou superior.', 1;
IF OBJECT_ID(N'admin.ParametrosSistema', N'U') IS NULL
    OR OBJECT_ID(N'vidas.Historias', N'U') IS NULL
    OR COL_LENGTH(N'vidas.Vidas', N'VersaoRegistro') IS NULL
    THROW 51002, N'Faltam objetos da base anterior às migrações deste pacote.', 1;
GO
IF NOT EXISTS (SELECT 1 FROM admin.ParametrosSistema
    WHERE Chave = N'VIDAS.TRANSFERENCIA.VALIDADE_DIAS')
    THROW 51003, N'Confirme se o script 042 foi aplicado neste banco.', 1;
GO

PRINT N'Aplicando 043_Classificacao_E_Concorrencia_Das_Historias.sql';
GO

-- Executar no banco do ParallelMe após o script 005.
-- A classificação de registros anteriores permanece desconhecida até revisão.
SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe antes de executar.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'vidas.Historias', N'U') IS NULL OR OBJECT_ID(N'vidas.HistoriasHistorico', N'U') IS NULL
    THROW 51002, N'As tabelas de histórias do script 005 são obrigatórias.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF COL_LENGTH(N'vidas.Historias', N'Classificacao') IS NULL
        ALTER TABLE vidas.Historias ADD Classificacao tinyint NULL;

    IF COL_LENGTH(N'vidas.HistoriasHistorico', N'Classificacao') IS NULL
        ALTER TABLE vidas.HistoriasHistorico ADD Classificacao tinyint NULL;

    IF COL_LENGTH(N'vidas.Historias', N'VersaoRegistro') IS NULL
        ALTER TABLE vidas.Historias ADD VersaoRegistro rowversion NOT NULL;

    -- 1 fato informado, 2 decisão simulada, 3 consequência hipotética,
    -- 4 possibilidade estimada, 5 acontecimento fictício.
    IF OBJECT_ID(N'vidas.CK_Historias_Classificacao', N'C') IS NULL
        EXEC(N'ALTER TABLE vidas.Historias WITH CHECK
            ADD CONSTRAINT CK_Historias_Classificacao CHECK (Classificacao BETWEEN 1 AND 5)');

    IF OBJECT_ID(N'vidas.CK_HistoriasHistorico_Classificacao', N'C') IS NULL
        EXEC(N'ALTER TABLE vidas.HistoriasHistorico WITH CHECK
            ADD CONSTRAINT CK_HistoriasHistorico_Classificacao CHECK (Classificacao BETWEEN 1 AND 5)');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 044_Parametros_Confirmacao_Email.sql';
GO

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
GO

PRINT N'Aplicando 045_Classificacao_E_Concorrencia_Das_Memorias.sql';
GO

-- Executar no banco do ParallelMe após o script 006.
-- A classificação de registros anteriores permanece desconhecida até revisão.
SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe antes de executar.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'memorias.Memorias', N'U') IS NULL OR OBJECT_ID(N'memorias.MemoriaHistorico', N'U') IS NULL
    THROW 51002, N'As tabelas de memórias do script 006 são obrigatórias.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF COL_LENGTH(N'memorias.Memorias', N'Classificacao') IS NULL
        ALTER TABLE memorias.Memorias ADD Classificacao tinyint NULL;

    IF COL_LENGTH(N'memorias.MemoriaHistorico', N'Classificacao') IS NULL
        ALTER TABLE memorias.MemoriaHistorico ADD Classificacao tinyint NULL;

    IF COL_LENGTH(N'memorias.Memorias', N'VersaoRegistro') IS NULL
        ALTER TABLE memorias.Memorias ADD VersaoRegistro rowversion NOT NULL;

    -- 1 fato informado, 2 decisão simulada, 3 consequência hipotética,
    -- 4 possibilidade estimada, 5 acontecimento fictício.
    IF OBJECT_ID(N'memorias.CK_Memorias_Classificacao', N'C') IS NULL
        EXEC(N'ALTER TABLE memorias.Memorias WITH CHECK
            ADD CONSTRAINT CK_Memorias_Classificacao CHECK (Classificacao BETWEEN 1 AND 5)');

    IF OBJECT_ID(N'memorias.CK_MemoriaHistorico_Classificacao', N'C') IS NULL
        EXEC(N'ALTER TABLE memorias.MemoriaHistorico WITH CHECK
            ADD CONSTRAINT CK_MemoriaHistorico_Classificacao CHECK (Classificacao BETWEEN 1 AND 5)');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 046_Pesquisa_E_Copias_De_Conversas.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'ia.ConversaCompartilhamentos', N'U') IS NULL
    THROW 51002, N'Execute o script 007 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF COL_LENGTH(N'ia.ConversaCompartilhamentos', N'TituloSnapshot') IS NULL
        ALTER TABLE ia.ConversaCompartilhamentos ADD TituloSnapshot nvarchar(200) NULL;

    IF OBJECT_ID(N'ia.CK_ConversaCompartilhamentos_TituloSnapshot', N'C') IS NULL
        EXEC(N'ALTER TABLE ia.ConversaCompartilhamentos WITH CHECK
            ADD CONSTRAINT CK_ConversaCompartilhamentos_TituloSnapshot
            CHECK (TipoCompartilhamento = 2 OR TituloSnapshot IS NULL)');

    -- Chamadores também devem verificar elegibilidade da conta e participação ativa na vida.
    EXEC(N'CREATE OR ALTER FUNCTION ia.ConversasAcessiveis(@UsuarioId uniqueidentifier, @VidaId uniqueidentifier)
    RETURNS TABLE AS RETURN
    (
        SELECT c.ConversaId, CAST(NULL AS uniqueidentifier) AS CompartilhamentoId,
               c.Titulo, c.IniciadaPorUsuarioId, CAST(0 AS tinyint) AS Modo,
               c.StatusConversa, c.DataUltimaAtividade AS DataReferencia
        FROM ia.Conversas c
        WHERE c.VidaId = @VidaId AND c.IniciadaPorUsuarioId = @UsuarioId AND c.StatusConversa IN (1,2)

        UNION ALL

        SELECT c.ConversaId, s.CompartilhamentoId,
               CASE WHEN s.TipoCompartilhamento = 2
                    THEN COALESCE(s.TituloSnapshot, N''Cópia de conversa'') ELSE c.Titulo END,
               c.IniciadaPorUsuarioId, s.TipoCompartilhamento,
               c.StatusConversa,
               CASE WHEN s.TipoCompartilhamento = 2 THEN s.DataCompartilhamento ELSE c.DataUltimaAtividade END
        FROM ia.Conversas c
        JOIN ia.ConversaCompartilhamentos s ON s.ConversaId = c.ConversaId
        WHERE c.VidaId = @VidaId AND c.StatusConversa IN (1,2) AND s.StatusCompartilhamento = 1
            AND (s.CompartilhadoPorUsuarioId = @UsuarioId OR s.EscopoCompartilhamento = 1
                OR EXISTS (SELECT 1 FROM ia.ConversaCompartilhamentoDestinatarios d
                    WHERE d.CompartilhamentoId = s.CompartilhamentoId
                      AND d.UsuarioDestinatarioId = @UsuarioId AND d.DataRemocao IS NULL))
    );');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 047_Permissao_Atendimento_Suporte.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'admin.Permissoes', N'U') IS NULL
    THROW 51002, N'Execute o script 015 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF NOT EXISTS (SELECT 1 FROM admin.Permissoes WITH (UPDLOCK, HOLDLOCK)
        WHERE Codigo = 'SUPORTE.ATENDER')
        INSERT admin.Permissoes (Codigo, Nome, Modulo, Descricao)
        VALUES ('SUPORTE.ATENDER', N'Atender chamados', 'SUPORTE',
            N'Consultar chamados, responder e alterar o status de atendimento.');

    EXEC(N'CREATE OR ALTER FUNCTION admin.PermissaoAtiva
        (@UsuarioId uniqueidentifier, @Codigo varchar(100))
    RETURNS TABLE AS RETURN
    (
        SELECT 1 AS Permitido
        WHERE EXISTS (
            SELECT 1 FROM admin.Administradores a
            JOIN admin.AdministradorPerfis ap ON ap.AdministradorId = a.AdministradorId
            JOIN admin.PerfisAcesso p ON p.PerfilAcessoId = ap.PerfilAcessoId
            JOIN admin.PerfilPermissoes pp ON pp.PerfilAcessoId = p.PerfilAcessoId
            JOIN admin.Permissoes perm ON perm.PermissaoId = pp.PermissaoId
            WHERE a.UsuarioId = @UsuarioId AND a.Ativo = 1 AND a.DataRevogacao IS NULL
                AND p.Ativo = 1 AND perm.Ativa = 1 AND perm.Codigo = @Codigo
        )
    );');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 048_Bifurcacoes_E_Missoes_Reais.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'vidas.Vidas', N'U') IS NULL OR OBJECT_ID(N'usuarios.Usuarios', N'U') IS NULL
    THROW 51002, N'Execute os scripts de usuários e vidas antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'vidas.Bifurcacoes', N'U') IS NULL
    BEGIN
        CREATE TABLE vidas.Bifurcacoes (
            BifurcacaoId uniqueidentifier NOT NULL,
            VidaId uniqueidentifier NOT NULL,
            UsuarioId uniqueidentifier NOT NULL,
            Titulo nvarchar(200) NOT NULL,
            Decisao nvarchar(4000) NOT NULL,
            Classificacao tinyint NOT NULL CONSTRAINT DF_Bifurcacoes_Classificacao DEFAULT (2),
            DataCriacao datetime2(3) NOT NULL CONSTRAINT DF_Bifurcacoes_Data DEFAULT SYSUTCDATETIME(),
            CONSTRAINT PK_Bifurcacoes PRIMARY KEY (BifurcacaoId),
            CONSTRAINT UQ_Bifurcacoes_Autor UNIQUE (BifurcacaoId, UsuarioId),
            CONSTRAINT FK_Bifurcacoes_Vida FOREIGN KEY (VidaId) REFERENCES vidas.Vidas(VidaId),
            CONSTRAINT FK_Bifurcacoes_Usuario FOREIGN KEY (UsuarioId) REFERENCES usuarios.Usuarios(UsuarioId),
            CONSTRAINT CK_Bifurcacoes_Conceito CHECK (Classificacao = 2),
            CONSTRAINT CK_Bifurcacoes_Texto CHECK (LEN(TRIM(Titulo)) > 0 AND LEN(TRIM(Decisao)) > 0)
        );
        CREATE INDEX IX_Bifurcacoes_Autor_Vida_Data ON vidas.Bifurcacoes (UsuarioId, VidaId, DataCriacao DESC);
    END;

    IF OBJECT_ID(N'vidas.AlternativasBifurcacao', N'U') IS NULL
    BEGIN
        CREATE TABLE vidas.AlternativasBifurcacao (
            AlternativaId uniqueidentifier NOT NULL,
            BifurcacaoId uniqueidentifier NOT NULL,
            UsuarioId uniqueidentifier NOT NULL,
            Titulo nvarchar(200) NOT NULL,
            Consequencia nvarchar(4000) NOT NULL,
            Classificacao tinyint NOT NULL,
            DataCriacao datetime2(3) NOT NULL CONSTRAINT DF_AlternativasBifurcacao_Data DEFAULT SYSUTCDATETIME(),
            CONSTRAINT PK_AlternativasBifurcacao PRIMARY KEY (AlternativaId),
            CONSTRAINT UQ_AlternativasBifurcacao_Autor UNIQUE (AlternativaId, UsuarioId),
            CONSTRAINT FK_AlternativasBifurcacao_Bifurcacao FOREIGN KEY (BifurcacaoId, UsuarioId)
                REFERENCES vidas.Bifurcacoes(BifurcacaoId, UsuarioId),
            CONSTRAINT CK_AlternativasBifurcacao_Conceito CHECK (Classificacao IN (3, 4, 5)),
            CONSTRAINT CK_AlternativasBifurcacao_Texto CHECK (LEN(TRIM(Titulo)) > 0 AND LEN(TRIM(Consequencia)) > 0)
        );
        CREATE INDEX IX_AlternativasBifurcacao_Ordem
            ON vidas.AlternativasBifurcacao (BifurcacaoId, UsuarioId, DataCriacao, AlternativaId);
    END;

    IF OBJECT_ID(N'usuarios.MissoesReais', N'U') IS NULL
    BEGIN
        CREATE TABLE usuarios.MissoesReais (
            MissaoId uniqueidentifier NOT NULL,
            UsuarioId uniqueidentifier NOT NULL,
            AlternativaOrigemId uniqueidentifier NULL,
            Titulo nvarchar(200) NOT NULL,
            AcaoPlanejada nvarchar(4000) NOT NULL,
            Prazo date NULL,
            StatusMissao tinyint NOT NULL CONSTRAINT DF_MissoesReais_Status DEFAULT (1),
            DataCriacao datetime2(3) NOT NULL CONSTRAINT DF_MissoesReais_Data DEFAULT SYSUTCDATETIME(),
            DataAlteracao datetime2(3) NULL,
            DataConclusao datetime2(3) NULL,
            VersaoRegistro rowversion NOT NULL,
            CONSTRAINT PK_MissoesReais PRIMARY KEY (MissaoId),
            CONSTRAINT FK_MissoesReais_Usuario FOREIGN KEY (UsuarioId) REFERENCES usuarios.Usuarios(UsuarioId),
            CONSTRAINT FK_MissoesReais_Origem FOREIGN KEY (AlternativaOrigemId, UsuarioId)
                REFERENCES vidas.AlternativasBifurcacao(AlternativaId, UsuarioId),
            CONSTRAINT CK_MissoesReais_Status CHECK (StatusMissao IN (1, 2, 3, 4)),
            CONSTRAINT CK_MissoesReais_Texto CHECK (LEN(TRIM(Titulo)) > 0 AND LEN(TRIM(AcaoPlanejada)) > 0),
            CONSTRAINT CK_MissoesReais_Conclusao CHECK (
                (StatusMissao = 3 AND DataConclusao IS NOT NULL) OR
                (StatusMissao <> 3 AND DataConclusao IS NULL))
        );
        CREATE INDEX IX_MissoesReais_Usuario_Data ON usuarios.MissoesReais (UsuarioId, DataCriacao DESC);
    END;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 049_Mercado_Pago_E_Estornos.sql';
GO

-- Infraestrutura de checkout Web Mercado Pago.
-- Ative o provedor no ambiente desejado após configurar as credenciais da API.
SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF OBJECT_ID(N'pagamentos.Transacoes', N'U') IS NULL
        OR OBJECT_ID(N'ia.SaldosCreditosAdicionais', N'U') IS NULL
        OR OBJECT_ID(N'admin.PermissaoAtiva', N'IF') IS NULL
        THROW 51002, N'Execute os scripts 009, 011 e 047 antes desta atualização.', 1;

    IF OBJECT_ID(N'ia.CK_SaldosCreditosAdicionais_Saldo', N'C') IS NOT NULL
        ALTER TABLE ia.SaldosCreditosAdicionais DROP CONSTRAINT CK_SaldosCreditosAdicionais_Saldo;

    IF OBJECT_ID(N'ia.CK_MovimentacoesCreditos_SaldoComDebito', N'C') IS NULL
    BEGIN
        IF OBJECT_ID(N'ia.CK_MovimentacoesCreditos_Saldo', N'C') IS NOT NULL
            ALTER TABLE ia.MovimentacoesCreditos DROP CONSTRAINT CK_MovimentacoesCreditos_Saldo;
        ALTER TABLE ia.MovimentacoesCreditos WITH CHECK ADD CONSTRAINT CK_MovimentacoesCreditos_SaldoComDebito
            CHECK (OrigemSaldo = 'ADICIONAL' OR SaldoAposMovimentacao IS NULL OR SaldoAposMovimentacao >= 0);
    END;

    IF NOT EXISTS (SELECT 1 FROM pagamentos.Provedores WITH (UPDLOCK, HOLDLOCK)
        WHERE Codigo = 'MERCADO_PAGO' AND Ambiente = 'TESTE')
        INSERT pagamentos.Provedores (Codigo, Nome, Ambiente)
        VALUES ('MERCADO_PAGO', N'Mercado Pago', 'TESTE');
    IF NOT EXISTS (SELECT 1 FROM pagamentos.Provedores WITH (UPDLOCK, HOLDLOCK)
        WHERE Codigo = 'MERCADO_PAGO' AND Ambiente = 'PRODUCAO')
        INSERT pagamentos.Provedores (Codigo, Nome, Ambiente)
        VALUES ('MERCADO_PAGO', N'Mercado Pago', 'PRODUCAO');

    IF NOT EXISTS (SELECT 1 FROM admin.Permissoes WITH (UPDLOCK, HOLDLOCK) WHERE Codigo = 'FINANCEIRO.ESTORNAR')
        INSERT admin.Permissoes (Codigo, Nome, Modulo)
        VALUES ('FINANCEIRO.ESTORNAR', N'Processar estornos', 'FINANCEIRO');


    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 050_Indice_Encerramento_Assinaturas.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ANSI_NULLS ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET QUOTED_IDENTIFIER ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET ARITHABORT ON;
SET NUMERIC_ROUNDABORT OFF;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'assinaturas.Assinaturas', N'U') IS NULL
    THROW 51002, N'Execute o script 010 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF NOT EXISTS (SELECT 1 FROM sys.indexes
        WHERE object_id = OBJECT_ID(N'assinaturas.Assinaturas')
          AND name = N'IX_Assinaturas_PrePagas_Encerramento')
        CREATE INDEX IX_Assinaturas_PrePagas_Encerramento
            ON assinaturas.Assinaturas (DataFimPeriodoAtual, AssinaturaId)
            INCLUDE (UsuarioId, ProvedorPagamento)
            WHERE StatusAssinatura = 'ATIVA' AND RenovacaoAutomatica = 0;
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 051_Gestao_Editorial_Central_Ajuda.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'suporte.Artigos', N'U') IS NULL
    OR OBJECT_ID(N'suporte.HistoricoArtigos', N'U') IS NULL
    OR OBJECT_ID(N'admin.PermissaoAtiva', N'IF') IS NULL
    THROW 51002, N'Execute os scripts 013 e 047 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'suporte.CK_SuporteArtigos_TipoComFaq', N'C') IS NULL
    BEGIN
        IF OBJECT_ID(N'suporte.CK_SuporteArtigos_Tipo', N'C') IS NOT NULL
            ALTER TABLE suporte.Artigos DROP CONSTRAINT CK_SuporteArtigos_Tipo;
        ALTER TABLE suporte.Artigos WITH CHECK ADD CONSTRAINT CK_SuporteArtigos_TipoComFaq
            CHECK (TipoConteudo IN ('ARTIGO','TUTORIAL','FAQ'));
    END;

    IF OBJECT_ID(N'suporte.CK_SuporteHistoricoArtigos_TipoComFaq', N'C') IS NULL
    BEGIN
        IF OBJECT_ID(N'suporte.CK_SuporteHistoricoArtigos_Tipo', N'C') IS NOT NULL
            ALTER TABLE suporte.HistoricoArtigos DROP CONSTRAINT CK_SuporteHistoricoArtigos_Tipo;
        ALTER TABLE suporte.HistoricoArtigos WITH CHECK ADD CONSTRAINT CK_SuporteHistoricoArtigos_TipoComFaq
            CHECK (TipoConteudo IN ('ARTIGO','TUTORIAL','FAQ'));
    END;

    IF COL_LENGTH(N'suporte.HistoricoArtigos', N'OrdemExibicao') IS NULL
        ALTER TABLE suporte.HistoricoArtigos ADD OrdemExibicao smallint NULL;

    IF NOT EXISTS (SELECT 1 FROM admin.Permissoes WITH (UPDLOCK,HOLDLOCK)
        WHERE Codigo = 'SUPORTE.GERIR_CONTEUDO')
        INSERT admin.Permissoes (Codigo, Nome, Modulo, Descricao)
        VALUES ('SUPORTE.GERIR_CONTEUDO', N'Gerir conteúdo da central de ajuda', 'SUPORTE',
            N'Criar, editar, publicar e arquivar artigos, tutoriais e perguntas frequentes.');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 052_Visibilidade_Memorias_Utilizadas.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'ia.MemoriasUtilizadasMensagem', N'U') IS NULL
    OR OBJECT_ID(N'ia.MemoriasExcluidasConversa', N'U') IS NULL
    THROW 51002, N'Execute o script 023 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF COL_LENGTH(N'ia.MemoriasUtilizadasMensagem', N'VisibilidadeUtilizada') IS NULL
        ALTER TABLE ia.MemoriasUtilizadasMensagem ADD VisibilidadeUtilizada tinyint NULL;

    IF OBJECT_ID(N'ia.CK_MemoriasUtilizadasMensagem_Visibilidade', N'C') IS NULL
        EXEC(N'ALTER TABLE ia.MemoriasUtilizadasMensagem WITH CHECK
            ADD CONSTRAINT CK_MemoriasUtilizadasMensagem_Visibilidade
            CHECK (VisibilidadeUtilizada IN (1, 2))');

    -- Um vínculo com a versão histórica da própria memória permite recuperar a visibilidade original.
    -- Nos outros casos, a visibilidade histórica continua desconhecida.
    EXEC(N'UPDATE u SET VisibilidadeUtilizada = h.Visibilidade
        FROM ia.MemoriasUtilizadasMensagem u
        JOIN memorias.MemoriaHistorico h ON h.MemoriaHistoricoId = u.MemoriaHistoricoId
            AND h.MemoriaId = u.MemoriaId
            AND (u.VersaoMemoriaUtilizada IS NULL OR u.VersaoMemoriaUtilizada = h.Versao)
        WHERE u.VisibilidadeUtilizada IS NULL');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 053_Geracao_Conversas_IA.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ANSI_NULLS ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET QUOTED_IDENTIFIER ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET ARITHABORT ON;
SET NUMERIC_ROUNDABORT OFF;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'ia.Consumo', N'U') IS NULL
    OR COL_LENGTH(N'ia.MemoriasUtilizadasMensagem', N'VisibilidadeUtilizada') IS NULL
    THROW 51002, N'Execute os scripts 049 e 052 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'ia.Mensagens')
        AND name = N'UX_Mensagens_Resposta_EmProcessamento')
        CREATE UNIQUE INDEX UX_Mensagens_Resposta_EmProcessamento ON ia.Mensagens (ConversaId)
            INCLUDE (CodigoOperacao, DataInicioProcessamento) WHERE Papel = 3 AND StatusMensagem = 2;

    -- Contabiliza apenas uma vez e conserva o débito registrado na reserva bem-sucedida.

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 054_Interrupcao_Geracao_IA.sql';
GO

-- A finalização dos créditos de IA é executada pela API.
-- Este arquivo é mantido para as instalações que executam os scripts por ordem numérica.
GO

PRINT N'Aplicando 055_Regeneracao_Respostas_IA.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF COL_LENGTH(N'ia.Mensagens', N'DataInicioProcessamento') IS NULL
    THROW 51002, N'Execute o script 053 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF COL_LENGTH(N'ia.Mensagens', N'RespostaOriginalId') IS NULL
        ALTER TABLE ia.Mensagens ADD RespostaOriginalId uniqueidentifier NULL;

    IF COL_LENGTH(N'ia.ConversaCompartilhamentoMensagens', N'RespostaOriginalId') IS NULL
        ALTER TABLE ia.ConversaCompartilhamentoMensagens ADD RespostaOriginalId uniqueidentifier NULL;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 056_Favoritos_Conversas.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'ia.ConversasAcessiveis', N'IF') IS NULL
    THROW 51002, N'Execute o script 046 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'ia.ConversaFavoritos', N'U') IS NULL
        CREATE TABLE ia.ConversaFavoritos
        (
            UsuarioId uniqueidentifier NOT NULL,
            ConversaId uniqueidentifier NOT NULL,
            CompartilhamentoId uniqueidentifier NULL,

            CONSTRAINT UQ_ConversaFavoritos_Usuario_Conversa UNIQUE CLUSTERED (UsuarioId, ConversaId, CompartilhamentoId),
            CONSTRAINT FK_ConversaFavoritos_Usuario FOREIGN KEY (UsuarioId) REFERENCES usuarios.Usuarios(UsuarioId) ON DELETE CASCADE,
            CONSTRAINT FK_ConversaFavoritos_Conversa FOREIGN KEY (ConversaId) REFERENCES ia.Conversas(ConversaId) ON DELETE CASCADE,
            CONSTRAINT FK_ConversaFavoritos_Compartilhamento FOREIGN KEY (CompartilhamentoId)
                REFERENCES ia.ConversaCompartilhamentos(CompartilhamentoId) ON DELETE CASCADE
        );

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 057_Pastas_Conversas.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'ia.ConversaFavoritos', N'U') IS NULL
    THROW 51002, N'Execute o script 056 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'ia.PastasConversas', N'U') IS NULL
        CREATE TABLE ia.PastasConversas
        (
            PastaId uniqueidentifier NOT NULL CONSTRAINT PK_PastasConversas PRIMARY KEY,
            VidaId uniqueidentifier NOT NULL,
            UsuarioId uniqueidentifier NOT NULL,
            Nome nvarchar(100) NOT NULL,
            CONSTRAINT CK_PastasConversas_Nome CHECK (LEN(LTRIM(RTRIM(Nome))) > 0),
            CONSTRAINT UQ_PastasConversas_Nome UNIQUE (VidaId, UsuarioId, Nome),
            CONSTRAINT UQ_PastasConversas_Proprietario UNIQUE (PastaId, UsuarioId),
            CONSTRAINT FK_PastasConversas_Vida FOREIGN KEY (VidaId) REFERENCES vidas.Vidas(VidaId) ON DELETE CASCADE,
            CONSTRAINT FK_PastasConversas_Usuario FOREIGN KEY (UsuarioId) REFERENCES usuarios.Usuarios(UsuarioId) ON DELETE CASCADE
        );

    IF OBJECT_ID(N'ia.ConversasEmPastas', N'U') IS NULL
        CREATE TABLE ia.ConversasEmPastas
        (
            PastaId uniqueidentifier NOT NULL,
            UsuarioId uniqueidentifier NOT NULL,
            ConversaId uniqueidentifier NOT NULL,
            CompartilhamentoId uniqueidentifier NULL,
            CONSTRAINT UQ_ConversasEmPastas UNIQUE CLUSTERED (UsuarioId, ConversaId, CompartilhamentoId),
            CONSTRAINT FK_ConversasEmPastas_Pasta FOREIGN KEY (PastaId, UsuarioId)
                REFERENCES ia.PastasConversas (PastaId, UsuarioId) ON DELETE CASCADE,
            CONSTRAINT FK_ConversasEmPastas_Conversa FOREIGN KEY (ConversaId) REFERENCES ia.Conversas(ConversaId) ON DELETE CASCADE,
            CONSTRAINT FK_ConversasEmPastas_Compartilhamento FOREIGN KEY (CompartilhamentoId)
                REFERENCES ia.ConversaCompartilhamentos(CompartilhamentoId) ON DELETE CASCADE
        );

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 058_Titulos_Sugeridos_Conversas.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'ia.PastasConversas', N'U') IS NULL
    THROW 51002, N'Execute o script 057 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF COL_LENGTH(N'ia.Conversas', N'TituloSugerido') IS NULL
        ALTER TABLE ia.Conversas ADD TituloSugerido nvarchar(200) NULL;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 059_Personalidades_Conversas_IA.sql';
GO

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
GO

PRINT N'Aplicando 060_Alertas_Armazenamento.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'armazenamento.CiclosArmazenamento', N'U') IS NULL
    OR OBJECT_ID(N'notificacoes.ConfiguracoesEventos', N'U') IS NULL
    THROW 51002, N'Execute os scripts dos módulos de notificações e armazenamento primeiro.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF NOT EXISTS (SELECT 1 FROM notificacoes.Categorias WHERE Codigo = 'ARMAZENAMENTO')
        INSERT notificacoes.Categorias (Codigo, Nome, OrdemExibicao)
        VALUES ('ARMAZENAMENTO', N'Armazenamento', 9);

    INSERT notificacoes.Tipos (CategoriaNotificacaoId, Codigo, Nome, PrioridadePadrao)
    SELECT c.CategoriaNotificacaoId, v.Codigo, v.Nome, v.Prioridade
    FROM notificacoes.Categorias c
    CROSS JOIN (VALUES
        ('ARMAZENAMENTO_70', N'Armazenamento em 70%', 'NORMAL'),
        ('ARMAZENAMENTO_85', N'Armazenamento em 85%', 'NORMAL'),
        ('ARMAZENAMENTO_95', N'Armazenamento em 95%', 'ALTA'),
        ('ARMAZENAMENTO_100', N'Limite de armazenamento atingido', 'ALTA')
    ) v(Codigo, Nome, Prioridade)
    WHERE c.Codigo = 'ARMAZENAMENTO'
        AND NOT EXISTS (SELECT 1 FROM notificacoes.Tipos t WHERE t.Codigo = v.Codigo);

    INSERT notificacoes.ConfiguracoesEventos (TipoNotificacaoId, CanalNotificacaoId)
    SELECT t.TipoNotificacaoId, c.CanalNotificacaoId
    FROM notificacoes.Tipos t CROSS JOIN notificacoes.Canais c
    WHERE t.Codigo IN ('ARMAZENAMENTO_70','ARMAZENAMENTO_85','ARMAZENAMENTO_95','ARMAZENAMENTO_100')
        AND c.Codigo = 'APP'
        AND NOT EXISTS (SELECT 1 FROM notificacoes.ConfiguracoesEventos e
            WHERE e.TipoNotificacaoId = t.TipoNotificacaoId AND e.CanalNotificacaoId = c.CanalNotificacaoId);

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 061_Conteudo_Anexos_Historias.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'armazenamento.VinculosArquivos', N'U') IS NULL
    THROW 51002, N'Execute o script do módulo de armazenamento primeiro.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'armazenamento.ConteudosArquivos', N'U') IS NULL
        CREATE TABLE armazenamento.ConteudosArquivos
        (
            ArquivoId uniqueidentifier NOT NULL CONSTRAINT PK_ConteudosArquivos PRIMARY KEY,
            Conteudo varbinary(max) NOT NULL,
            CONSTRAINT FK_ConteudosArquivos_Arquivo FOREIGN KEY (ArquivoId)
                REFERENCES armazenamento.Arquivos(ArquivoId) ON DELETE CASCADE,
            CONSTRAINT CK_ConteudosArquivos_Tamanho CHECK (DATALENGTH(Conteudo) BETWEEN 1 AND 10485760)
        );

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 062_Lixeira_Anexos_Historias.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'armazenamento.ConteudosArquivos', N'U') IS NULL
    THROW 51002, N'Execute o script 061 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF COL_LENGTH(N'armazenamento.Lixeira', N'StatusItem') < 30
    BEGIN
        DROP INDEX IF EXISTS UX_Lixeira_Arquivo_NA_LIXEIRA ON armazenamento.Lixeira;
        DROP INDEX IF EXISTS IX_Lixeira_Usuario_Status_Prazo ON armazenamento.Lixeira;
        ALTER TABLE armazenamento.Lixeira ALTER COLUMN StatusItem varchar(30) NOT NULL;

        CREATE UNIQUE INDEX UX_Lixeira_Arquivo_NA_LIXEIRA ON armazenamento.Lixeira (ArquivoId)
            WHERE StatusItem = 'NA_LIXEIRA';
        CREATE INDEX IX_Lixeira_Usuario_Status_Prazo
            ON armazenamento.Lixeira (UsuarioId, StatusItem, DataLimiteRestauracao);
    END;

    IF NOT EXISTS (SELECT 1 FROM sys.indexes
        WHERE object_id = OBJECT_ID(N'armazenamento.Lixeira') AND name = N'IX_Lixeira_Expurgo_Pendente')
        CREATE INDEX IX_Lixeira_Expurgo_Pendente ON armazenamento.Lixeira (DataLimiteRestauracao, ItemLixeiraId)
            INCLUDE (ArquivoId) WHERE StatusItem = 'NA_LIXEIRA';

    IF NOT EXISTS (SELECT 1 FROM admin.ParametrosSistema WITH (UPDLOCK, HOLDLOCK)
        WHERE Chave = 'ARMAZENAMENTO.LIXEIRA.PRAZO_RECUPERACAO_DIAS')
        INSERT admin.ParametrosSistema (Chave, Nome, Descricao, Valor, TipoValor, Grupo, Editavel, Ativo)
        VALUES ('ARMAZENAMENTO.LIXEIRA.PRAZO_RECUPERACAO_DIAS', N'Prazo de recuperação de anexos',
            N'Dias para restaurar arquivos enviados à lixeira.', N'30', 'INTEIRO', 'ARMAZENAMENTO', 1, 1);

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 063_Categorias_Historias_Memorias.sql';
GO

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
GO

PRINT N'Aplicando 064_Configuracao_Planos_IA.sql';
GO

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
GO

PRINT N'Aplicando 065_Categoria_Conversas.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF COL_LENGTH(N'ia.Conversas', N'CategoriaHistoriaId') IS NULL
        ALTER TABLE ia.Conversas ADD CategoriaHistoriaId uniqueidentifier NULL
            CONSTRAINT FK_Conversas_CategoriaHistoria REFERENCES vidas.CategoriasHistoria(CategoriaHistoriaId);
    IF COL_LENGTH(N'ia.ConversaCompartilhamentos', N'CategoriaSnapshotId') IS NULL
        ALTER TABLE ia.ConversaCompartilhamentos ADD CategoriaSnapshotId uniqueidentifier NULL
            CONSTRAINT FK_ConversaCompartilhamentos_CategoriaSnapshot REFERENCES vidas.CategoriasHistoria(CategoriaHistoriaId);
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 066_Permissao_Consulta_Configuracao_IA.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'admin.PermissaoAtiva', N'IF') IS NULL
    THROW 51002, N'Execute o script 047 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF NOT EXISTS (SELECT 1 FROM admin.Permissoes WITH (UPDLOCK,HOLDLOCK)
        WHERE Codigo = 'IA.CONSULTAR_CONFIGURACOES')
        INSERT admin.Permissoes (Codigo, Nome, Modulo, Descricao)
        VALUES ('IA.CONSULTAR_CONFIGURACOES', N'Consultar configurações de IA', 'IA',
            N'Consultar modelos e parâmetros operacionais por plano e função.');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 067_Permissao_Gestao_Configuracao_IA.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'admin.PermissaoAtiva', N'IF') IS NULL
    THROW 51002, N'Execute o script 047 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF NOT EXISTS (SELECT 1 FROM admin.Permissoes WITH (UPDLOCK,HOLDLOCK)
        WHERE Codigo = 'IA.GERIR_CONFIGURACOES')
        INSERT admin.Permissoes (Codigo, Nome, Modulo, Descricao)
        VALUES ('IA.GERIR_CONFIGURACOES', N'Gerir configurações de IA', 'IA',
            N'Alterar modelos e parâmetros por plano e função com histórico.');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 068_Gestao_Parametros_Sistema.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'admin.PermissaoAtiva', N'IF') IS NULL
    THROW 51002, N'Execute o script 047 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF COL_LENGTH(N'admin.ParametrosSistema', N'VersaoRegistro') IS NULL
        ALTER TABLE admin.ParametrosSistema ADD VersaoRegistro rowversion NOT NULL;

    INSERT admin.Permissoes (Codigo, Nome, Modulo, Descricao)
    SELECT p.Codigo, p.Nome, 'SISTEMA', p.Descricao
    FROM (VALUES
        ('SISTEMA.CONSULTAR_PARAMETROS', N'Consultar parâmetros do sistema', N'Consultar valores dos parâmetros administrativos.'),
        ('SISTEMA.GERIR_PARAMETROS', N'Gerir parâmetros do sistema', N'Alterar os valores dos parâmetros administrativos editáveis.')
    ) p(Codigo, Nome, Descricao)
    WHERE NOT EXISTS (SELECT 1 FROM admin.Permissoes atual WITH (UPDLOCK,HOLDLOCK) WHERE atual.Codigo = p.Codigo);

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 069_Permissao_Consulta_Perfis_Admin.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'admin.PermissaoAtiva', N'IF') IS NULL
    THROW 51002, N'Execute o script 047 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF NOT EXISTS (SELECT 1 FROM admin.Permissoes WITH (UPDLOCK,HOLDLOCK)
        WHERE Codigo = 'SISTEMA.CONSULTAR_PERFIS')
        INSERT admin.Permissoes (Codigo, Nome, Modulo, Descricao)
        VALUES ('SISTEMA.CONSULTAR_PERFIS', N'Consultar perfis administrativos', 'SISTEMA',
            N'Consultar os perfis administrativos e as permissões vinculadas.');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 070_Permissoes_Consultas_Administrativas.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'admin.PermissaoAtiva', N'IF') IS NULL
    THROW 51002, N'Execute o script 047 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    INSERT admin.Permissoes (Codigo, Nome, Modulo, Descricao)
    SELECT v.Codigo, v.Nome, 'SISTEMA', v.Descricao
    FROM (VALUES
        ('SISTEMA.CONSULTAR_PERMISSOES', N'Consultar catálogo de permissões', N'Consultar as permissões cadastradas por módulo.'),
        ('SISTEMA.CONSULTAR_ADMINISTRADORES', N'Consultar administradores', N'Consultar administradores e perfis atribuídos.'),
        ('SISTEMA.CONSULTAR_AUDITORIA', N'Consultar auditoria administrativa', N'Consultar metadados de eventos administrativos.')
    ) v(Codigo, Nome, Descricao)
    WHERE NOT EXISTS (SELECT 1 FROM admin.Permissoes p WITH (UPDLOCK,HOLDLOCK) WHERE p.Codigo = v.Codigo);

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 071_Gestao_Perfis_E_Administradores.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'admin.PermissaoAtiva', N'IF') IS NULL
    THROW 51002, N'Execute o script 047 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    INSERT admin.Permissoes (Codigo, Nome, Modulo, Descricao)
    SELECT v.Codigo, v.Nome, 'SISTEMA', v.Descricao
    FROM (VALUES
        ('SISTEMA.GERIR_PERFIS', N'Gerir perfis de acesso', N'Criar e alterar perfis personalizados e suas permissões.'),
        ('SISTEMA.GERIR_ADMINISTRADORES', N'Gerir administradores', N'Conceder e revogar acesso administrativo e alterar seus perfis.')
    ) v(Codigo, Nome, Descricao)
    WHERE NOT EXISTS (SELECT 1 FROM admin.Permissoes p WITH (UPDLOCK,HOLDLOCK) WHERE p.Codigo = v.Codigo);


    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 072_Gestao_Catalogo_Comercial.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'admin.PermissaoAtiva', N'IF') IS NULL
    THROW 51002, N'Execute o script 047 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF COL_LENGTH(N'assinaturas.Planos', N'VersaoCatalogo') IS NULL
        ALTER TABLE assinaturas.Planos ADD VersaoCatalogo rowversion NOT NULL;
    IF COL_LENGTH(N'ia.PacotesCreditos', N'VersaoCatalogo') IS NULL
        ALTER TABLE ia.PacotesCreditos ADD VersaoCatalogo rowversion NOT NULL;
    IF COL_LENGTH(N'armazenamento.PacotesEspaco', N'VersaoCatalogo') IS NULL
        ALTER TABLE armazenamento.PacotesEspaco ADD VersaoCatalogo rowversion NOT NULL;

    INSERT admin.Permissoes (Codigo, Nome, Modulo, Descricao)
    SELECT v.Codigo, v.Nome, 'COMERCIAL', v.Descricao
    FROM (VALUES
        ('COMERCIAL.CONSULTAR_CATALOGO', N'Consultar catálogo comercial', N'Consultar planos e pacotes no painel administrativo.'),
        ('COMERCIAL.GERIR_CATALOGO', N'Gerir catálogo comercial', N'Editar planos e gerenciar ofertas de créditos e armazenamento.')
    ) v(Codigo, Nome, Descricao)
    WHERE NOT EXISTS (SELECT 1 FROM admin.Permissoes p WITH (UPDLOCK,HOLDLOCK) WHERE p.Codigo = v.Codigo);

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 073_Anexos_Suporte_E_Categorias_Padrao.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'admin.PermissaoAtiva', N'IF') IS NULL OR OBJECT_ID(N'suporte.AnexosChamado', N'U') IS NULL
    THROW 51002, N'Instale as estruturas de suporte e permissões antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'suporte.ConteudosAnexosChamado', N'U') IS NULL
        CREATE TABLE suporte.ConteudosAnexosChamado
        (
            AnexoChamadoId uniqueidentifier NOT NULL CONSTRAINT PK_ConteudosAnexosChamado PRIMARY KEY,
            Conteudo varbinary(max) NOT NULL,
            ContextoEnvio varchar(7) NOT NULL,
            CONSTRAINT FK_ConteudosAnexosChamado_Anexo FOREIGN KEY (AnexoChamadoId)
                REFERENCES suporte.AnexosChamado (AnexoChamadoId),
            CONSTRAINT CK_ConteudosAnexosChamado_Tamanho CHECK (DATALENGTH(Conteudo) BETWEEN 1 AND 5242880),
            CONSTRAINT CK_ConteudosAnexosChamado_Contexto CHECK (ContextoEnvio IN ('USUARIO','SUPORTE'))
        );

    IF COL_LENGTH(N'vidas.CategoriasVida', N'VersaoGestao') IS NULL
        ALTER TABLE vidas.CategoriasVida ADD VersaoGestao rowversion NOT NULL;

    INSERT admin.Permissoes (Codigo, Nome, Modulo, Descricao)
    SELECT 'VIDAS.GERIR_CATEGORIAS_PADRAO', N'Gerir categorias padrão de vidas', 'VIDAS',
        N'Consultar e alterar categorias oferecidas a todas as contas.'
    WHERE NOT EXISTS (SELECT 1 FROM admin.Permissoes WITH (UPDLOCK,HOLDLOCK)
        WHERE Codigo = 'VIDAS.GERIR_CATEGORIAS_PADRAO');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 074_Atendimento_LGPD_E_Foto_Perfil.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'privacidade.HistoricoSolicitacoesPrivacidade', N'U') IS NULL
    OR OBJECT_ID(N'admin.PermissaoAtiva', N'IF') IS NULL
    THROW 51002, N'Instale as estruturas de privacidade e permissões antes deste script.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'usuarios.FotosPerfil', N'U') IS NULL
        CREATE TABLE usuarios.FotosPerfil
        (
            UsuarioId uniqueidentifier NOT NULL CONSTRAINT PK_FotosPerfil PRIMARY KEY,
            TipoMime varchar(10) NOT NULL,
            Conteudo varbinary(max) NOT NULL,
            CONSTRAINT FK_FotosPerfil_Usuario FOREIGN KEY (UsuarioId) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT CK_FotosPerfil_Tipo CHECK (TipoMime IN ('image/png', 'image/jpeg')),
            CONSTRAINT CK_FotosPerfil_Tamanho CHECK (DATALENGTH(Conteudo) BETWEEN 1 AND 2097152)
        );

    IF COL_LENGTH(N'privacidade.SolicitacoesPrivacidade', N'VersaoAtendimento') IS NULL
        ALTER TABLE privacidade.SolicitacoesPrivacidade ADD VersaoAtendimento rowversion NOT NULL;

    INSERT admin.Permissoes (Codigo, Nome, Modulo, Descricao)
    SELECT 'PRIVACIDADE.ATENDER_SOLICITACOES', N'Atender solicitações de privacidade', 'PRIVACIDADE',
        N'Consultar, acompanhar e registrar decisões sobre pedidos de titulares.'
    WHERE NOT EXISTS (SELECT 1 FROM admin.Permissoes WITH (UPDLOCK,HOLDLOCK)
        WHERE Codigo = 'PRIVACIDADE.ATENDER_SOLICITACOES');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 075_Gestao_Politicas_E_Aceites.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'privacidade.AceitesPoliticas', N'U') IS NULL OR OBJECT_ID(N'admin.PermissaoAtiva', N'IF') IS NULL
    THROW 51002, N'Instale as estruturas de privacidade e permissões antes deste script.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF COL_LENGTH(N'privacidade.PoliticasPrivacidade', N'VersaoGestao') IS NULL
        ALTER TABLE privacidade.PoliticasPrivacidade ADD VersaoGestao rowversion NOT NULL;
    IF NOT EXISTS (SELECT 1 FROM sys.indexes
        WHERE object_id = OBJECT_ID(N'privacidade.AceitesPoliticas') AND name = N'IX_AceitesPoliticas_Documento')
        CREATE INDEX IX_AceitesPoliticas_Documento ON privacidade.AceitesPoliticas (PoliticaPrivacidadeId);

    INSERT admin.Permissoes (Codigo, Nome, Modulo, Descricao)
    SELECT 'PRIVACIDADE.GERIR_POLITICAS', N'Gerir termos e políticas', 'PRIVACIDADE',
        N'Consultar, revisar, publicar e retirar documentos de privacidade.'
    WHERE NOT EXISTS (SELECT 1 FROM admin.Permissoes WITH (UPDLOCK,HOLDLOCK)
        WHERE Codigo = 'PRIVACIDADE.GERIR_POLITICAS');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 076_Permissao_Configuracoes_Operacionais.sql';
GO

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

    INSERT admin.Permissoes (Codigo, Nome, Modulo, Descricao)
    SELECT 'SEGURANCA.GERIR_PARAMETROS_OPERACIONAIS', N'Gerir parâmetros de confirmação e recuperação',
        'SEGURANCA', N'Autoriza alterações e restaurações nas regras de confirmação de e-mail e recuperação de senha.'
    WHERE NOT EXISTS (SELECT 1 FROM admin.Permissoes WITH (UPDLOCK,HOLDLOCK)
        WHERE Codigo = 'SEGURANCA.GERIR_PARAMETROS_OPERACIONAIS');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 077_Parametros_Politica_Autenticacao.sql';
GO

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
GO

PRINT N'Aplicando 078_Classificacao_Midia_E_Extrato_Armazenamento.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'armazenamento.ConteudosArquivos', N'U') IS NULL
    THROW 51002, N'Execute o script 061 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    EXEC(N'CREATE OR ALTER FUNCTION armazenamento.ClassificarMidia (@Prefixo varbinary(16))
    RETURNS TABLE AS RETURN
    (
        SELECT CONVERT(varchar(150), CASE
            WHEN SUBSTRING(@Prefixo, 1, 8) = 0x89504E470D0A1A0A AND SUBSTRING(@Prefixo, 13, 4) = 0x49484452 THEN ''image/png''
            WHEN SUBSTRING(@Prefixo, 1, 3) = 0xFFD8FF THEN ''image/jpeg''
            WHEN SUBSTRING(@Prefixo, 1, 6) IN (0x474946383761, 0x474946383961) THEN ''image/gif''
            WHEN SUBSTRING(@Prefixo, 1, 4) = 0x52494646 AND SUBSTRING(@Prefixo, 9, 4) = 0x57454250
                AND SUBSTRING(@Prefixo, 13, 4) IN (0x56503820, 0x5650384C, 0x56503858) THEN ''image/webp''
            WHEN SUBSTRING(@Prefixo, 1, 4) = 0x52494646 AND SUBSTRING(@Prefixo, 9, 4) = 0x57415645 THEN ''audio/wav''
            WHEN SUBSTRING(@Prefixo, 1, 3) = 0x494433 THEN ''audio/mpeg''
            WHEN SUBSTRING(@Prefixo, 5, 4) = 0x66747970 AND SUBSTRING(@Prefixo, 9, 4) = 0x4D344120 THEN ''audio/mp4''
            WHEN SUBSTRING(@Prefixo, 5, 4) = 0x66747970
                AND SUBSTRING(@Prefixo, 9, 4) IN (0x69736F6D, 0x6D703431, 0x6D703432, 0x61766331) THEN ''video/mp4''
            WHEN SUBSTRING(@Prefixo, 1, 5) = 0x255044462D THEN ''application/pdf''
            ELSE ''application/octet-stream''
        END) AS TipoMime
    );');

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'armazenamento.CiclosArmazenamento')
        AND name = N'IX_CiclosArmazenamento_Usuario_Inicio')
        CREATE INDEX IX_CiclosArmazenamento_Usuario_Inicio
            ON armazenamento.CiclosArmazenamento (UsuarioId, InicioCiclo DESC, CicloArmazenamentoId DESC);

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 079_Alertas_Cota_Email_E_Consulta_Outbox.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'notificacoes.EmailOutbox', N'U') IS NULL OR OBJECT_ID(N'admin.PermissaoAtiva', N'IF') IS NULL
    THROW 51002, N'Instale as estruturas de notificações e de permissões antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    INSERT notificacoes.ConfiguracoesEventos (TipoNotificacaoId, CanalNotificacaoId, Habilitado, Obrigatorio)
    SELECT t.TipoNotificacaoId, c.CanalNotificacaoId, 1, 0
    FROM notificacoes.Tipos t CROSS JOIN notificacoes.Canais c
    WHERE t.Codigo IN ('ARMAZENAMENTO_70','ARMAZENAMENTO_85','ARMAZENAMENTO_95','ARMAZENAMENTO_100')
        AND c.Codigo = 'EMAIL'
        AND NOT EXISTS (SELECT 1 FROM notificacoes.ConfiguracoesEventos e WITH (UPDLOCK,HOLDLOCK)
            WHERE e.TipoNotificacaoId = t.TipoNotificacaoId AND e.CanalNotificacaoId = c.CanalNotificacaoId);

    EXEC(N'CREATE OR ALTER VIEW notificacoes.EventosCotaEmail AS
    SELECT t.TipoNotificacaoId, c.CanalNotificacaoId, t.Codigo, e.Habilitado
    FROM notificacoes.Tipos t
    JOIN notificacoes.ConfiguracoesEventos e ON e.TipoNotificacaoId = t.TipoNotificacaoId
    JOIN notificacoes.Canais c ON c.CanalNotificacaoId = e.CanalNotificacaoId
    WHERE t.Codigo IN (''ARMAZENAMENTO_70'',''ARMAZENAMENTO_85'',''ARMAZENAMENTO_95'',''ARMAZENAMENTO_100'')
        AND c.Codigo = ''EMAIL'' AND c.Ativo = 1 AND t.Ativo = 1;');

    EXEC(N'CREATE OR ALTER VIEW notificacoes.DestinosAlertasCotaEmail AS
    SELECT n.NotificacaoId, n.UsuarioId, u.Email, n.Titulo, n.Mensagem, n.DataCriacao,
        CASE WHEN n.DataExpiracao < DATEADD(hour, 24, n.DataCriacao) THEN n.DataExpiracao
            ELSE DATEADD(hour, 24, n.DataCriacao) END AS DataExpiracao
    FROM notificacoes.Notificacoes n
    JOIN notificacoes.EventosCotaEmail e ON e.TipoNotificacaoId = n.TipoNotificacaoId AND e.Habilitado = 1
    JOIN notificacoes.PreferenciasUsuario p ON p.UsuarioId = n.UsuarioId AND p.TipoNotificacaoId = e.TipoNotificacaoId
        AND p.CanalNotificacaoId = e.CanalNotificacaoId AND p.Habilitada = 1 AND p.DataAlteracao <= n.DataCriacao
    JOIN usuarios.Usuarios u ON u.UsuarioId = n.UsuarioId AND u.StatusConta = 2 AND u.EmailConfirmado = 1
    WHERE n.EntidadeTipo = ''ARMAZENAMENTO'';');

    INSERT admin.Permissoes (Codigo, Nome, Modulo, Descricao)
    SELECT 'NOTIFICACOES.CONSULTAR_ENTREGAS_EMAIL', N'Consultar entregas de e-mail', 'NOTIFICACOES',
        N'Acesso aos estados e às tentativas da fila transacional de e-mails.'
    WHERE NOT EXISTS (SELECT 1 FROM admin.Permissoes WITH (UPDLOCK,HOLDLOCK)
        WHERE Codigo = 'NOTIFICACOES.CONSULTAR_ENTREGAS_EMAIL');

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'notificacoes.EmailOutbox')
        AND name = N'IX_EmailOutbox_Monitoramento')
        CREATE INDEX IX_EmailOutbox_Monitoramento ON notificacoes.EmailOutbox (DataCriacao DESC, EmailOutboxId DESC)
            INCLUDE (TipoMensagem, StatusProcessamento, QuantidadeTentativas, DataAgendada, DataProximaTentativa, DataEnvio, DataFalha);

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 080_Autorizacoes_Exportacao_Dados_Pessoais.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF SCHEMA_ID(N'privacidade') IS NULL OR OBJECT_ID(N'seguranca.Sessoes', N'U') IS NULL
    THROW 51002, N'Instale os módulos de privacidade e sessões antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'privacidade.ExportacoesDadosPessoais', N'U') IS NULL
    BEGIN
        CREATE TABLE privacidade.ExportacoesDadosPessoais
        (
            ExportacaoId uniqueidentifier NOT NULL CONSTRAINT PK_ExportacoesDadosPessoais PRIMARY KEY,
            UsuarioId uniqueidentifier NOT NULL,
            SessaoId uniqueidentifier NOT NULL,
            CriadaEm datetime2(3) NOT NULL,
            ExpiraEm datetime2(3) NOT NULL,
            RevogadaEm datetime2(3) NULL,
            CONSTRAINT FK_ExportacoesDadosPessoais_Usuario FOREIGN KEY (UsuarioId) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT FK_ExportacoesDadosPessoais_Sessao FOREIGN KEY (SessaoId) REFERENCES seguranca.Sessoes (SessaoId),
            CONSTRAINT CK_ExportacoesDadosPessoais_Datas CHECK
                (ExpiraEm > CriadaEm AND (RevogadaEm IS NULL OR RevogadaEm >= CriadaEm))
        );

        CREATE INDEX IX_ExportacoesDadosPessoais_Usuario_Data
            ON privacidade.ExportacoesDadosPessoais (UsuarioId, CriadaEm DESC, ExportacaoId DESC)
            INCLUDE (SessaoId, ExpiraEm, RevogadaEm);
    END;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 081_Encerramento_Conta.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'privacidade.ExportacoesDadosPessoais', N'U') IS NULL
    THROW 51002, N'Execute o script 080 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'privacidade.EncerramentosConta', N'U') IS NULL
    BEGIN
        CREATE TABLE privacidade.EncerramentosConta
        (
            EncerramentoId uniqueidentifier NOT NULL CONSTRAINT PK_EncerramentosConta PRIMARY KEY,
            UsuarioId uniqueidentifier NOT NULL,
            Status varchar(12) NOT NULL,
            CriadoEm datetime2(3) NOT NULL CONSTRAINT DF_EncerramentosConta_CriadoEm DEFAULT SYSUTCDATETIME(),
            FinalizadoEm datetime2(3) NULL,
            CONSTRAINT FK_EncerramentosConta_Usuario FOREIGN KEY (UsuarioId) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT CK_EncerramentosConta_Estado CHECK (
                (Status = 'PENDENTE' AND FinalizadoEm IS NULL) OR
                (Status IN ('CANCELADO','CONCLUIDO') AND FinalizadoEm IS NOT NULL AND FinalizadoEm >= CriadoEm))
        );

        CREATE UNIQUE INDEX UX_EncerramentosConta_Pendente
            ON privacidade.EncerramentosConta (UsuarioId) WHERE Status = 'PENDENTE';
        CREATE INDEX IX_EncerramentosConta_Usuario_Data
            ON privacidade.EncerramentosConta (UsuarioId, CriadoEm DESC, EncerramentoId DESC);
    END;

    IF OBJECT_ID(N'privacidade.EventosEncerramentoConta', N'U') IS NULL
    BEGIN
        CREATE TABLE privacidade.EventosEncerramentoConta
        (
            EventoId bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_EventosEncerramentoConta PRIMARY KEY,
            EncerramentoId uniqueidentifier NOT NULL,
            Acao varchar(20) NOT NULL,
            DataEvento datetime2(3) NOT NULL CONSTRAINT DF_EventosEncerramentoConta_Data DEFAULT SYSUTCDATETIME(),
            CONSTRAINT FK_EventosEncerramentoConta_Encerramento FOREIGN KEY (EncerramentoId)
                REFERENCES privacidade.EncerramentosConta (EncerramentoId),
            CONSTRAINT CK_EventosEncerramentoConta_Acao CHECK (Acao IN ('SOLICITADO','CANCELADO','CONCLUIDO'))
        );
        CREATE INDEX IX_EventosEncerramentoConta_Encerramento
            ON privacidade.EventosEncerramentoConta (EncerramentoId, EventoId);
    END;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 082_Desidentificacao_Contas.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'privacidade.EncerramentosConta', N'U') IS NULL
    THROW 51002, N'Execute o script 081 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'privacidade.DesidentificacoesConta', N'U') IS NULL
    BEGIN
        CREATE TABLE privacidade.DesidentificacoesConta
        (
            PedidoId uniqueidentifier NOT NULL CONSTRAINT PK_DesidentificacoesConta PRIMARY KEY,
            UsuarioId uniqueidentifier NOT NULL,
            SolicitadoPor uniqueidentifier NOT NULL,
            AprovadoPor uniqueidentifier NULL,
            Status varchar(12) NOT NULL,
            CriadoEm datetime2(3) NOT NULL CONSTRAINT DF_DesidentificacoesConta_Criado DEFAULT SYSUTCDATETIME(),
            FinalizadoEm datetime2(3) NULL,
            CONSTRAINT FK_DesidentificacoesConta_Titular FOREIGN KEY (UsuarioId) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT FK_DesidentificacoesConta_Solicitante FOREIGN KEY (SolicitadoPor) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT FK_DesidentificacoesConta_Aprovador FOREIGN KEY (AprovadoPor) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT CK_DesidentificacoesConta_Aprovacao CHECK
                (AprovadoPor IS NULL OR (AprovadoPor <> SolicitadoPor AND AprovadoPor <> UsuarioId)),
            CONSTRAINT CK_DesidentificacoesConta_Solicitacao CHECK (SolicitadoPor <> UsuarioId),
            CONSTRAINT CK_DesidentificacoesConta_Status CHECK (
                (Status IN ('PENDENTE','APROVADO') AND FinalizadoEm IS NULL) OR
                (Status IN ('CANCELADO','REJEITADO','APLICADO') AND FinalizadoEm IS NOT NULL AND FinalizadoEm >= CriadoEm)),
            CONSTRAINT CK_DesidentificacoesConta_Revisao CHECK
                (Status NOT IN ('APROVADO','APLICADO') OR AprovadoPor IS NOT NULL)
        );
    END;

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'privacidade.DesidentificacoesConta')
        AND name = N'UX_DesidentificacoesConta_Aberto')
        CREATE UNIQUE INDEX UX_DesidentificacoesConta_Aberto ON privacidade.DesidentificacoesConta (UsuarioId)
            WHERE Status IN ('PENDENTE','APROVADO','APLICADO');

    IF OBJECT_ID(N'privacidade.EventosDesidentificacaoConta', N'U') IS NULL
    BEGIN
        CREATE TABLE privacidade.EventosDesidentificacaoConta
        (
            EventoId bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_EventosDesidentificacaoConta PRIMARY KEY,
            PedidoId uniqueidentifier NOT NULL,
            OperadorId uniqueidentifier NOT NULL,
            Acao varchar(12) NOT NULL,
            Motivo nvarchar(500) NOT NULL,
            DataEvento datetime2(3) NOT NULL CONSTRAINT DF_EventosDesidentificacaoConta_Data DEFAULT SYSUTCDATETIME(),
            CONSTRAINT FK_EventosDesidentificacaoConta_Pedido FOREIGN KEY (PedidoId)
                REFERENCES privacidade.DesidentificacoesConta (PedidoId),
            CONSTRAINT FK_EventosDesidentificacaoConta_Operador FOREIGN KEY (OperadorId) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT CK_EventosDesidentificacaoConta_Acao CHECK (Acao IN ('PENDENTE','APROVADO','CANCELADO','REJEITADO','APLICADO'))
        );
        CREATE INDEX IX_EventosDesidentificacaoConta_Pedido
            ON privacidade.EventosDesidentificacaoConta (PedidoId, EventoId);
    END;

    INSERT admin.Permissoes (Codigo, Nome, Modulo, Descricao)
    SELECT v.Codigo, v.Nome, 'PRIVACIDADE', v.Descricao
    FROM (VALUES
        ('PRIVACIDADE.PREPARAR_DESIDENTIFICACAO', N'Preparar desidentificação de conta', N'Abre um pedido para conta encerrada.'),
        ('PRIVACIDADE.REVISAR_DESIDENTIFICACAO', N'Revisar desidentificação de conta', N'Revisa e aplica pedidos preparados por outro operador.')
    ) v(Codigo, Nome, Descricao)
    WHERE NOT EXISTS (SELECT 1 FROM admin.Permissoes p WITH (UPDLOCK,HOLDLOCK) WHERE p.Codigo = v.Codigo);

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 083_Conteudos_Em_Nuvem.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'privacidade.DesidentificacoesConta', N'U') IS NULL
    THROW 51002, N'Execute o script 082 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'armazenamento.ExclusoesNuvem', N'U') IS NULL
        CREATE TABLE armazenamento.ExclusoesNuvem
        (
            ChaveNuvem uniqueidentifier NOT NULL CONSTRAINT PK_ExclusoesNuvem PRIMARY KEY,
            EnfileiradaEm datetime2(3) NOT NULL CONSTRAINT DF_ExclusoesNuvem_Data DEFAULT SYSUTCDATETIME()
        );

    IF COL_LENGTH(N'armazenamento.ConteudosArquivos', N'ChaveNuvem') IS NULL
    BEGIN
        ALTER TABLE armazenamento.ConteudosArquivos ALTER COLUMN Conteudo varbinary(max) NULL;
        ALTER TABLE armazenamento.ConteudosArquivos ADD ChaveNuvem uniqueidentifier NULL, HashNuvem binary(32) NULL,
            PrefixoMidia varbinary(16) NULL;
        EXEC(N'ALTER TABLE armazenamento.ConteudosArquivos ADD CONSTRAINT CK_ConteudosArquivos_Origem
            CHECK (Conteudo IS NOT NULL OR (ChaveNuvem IS NOT NULL AND HashNuvem IS NOT NULL AND PrefixoMidia IS NOT NULL))');
    END;

    IF COL_LENGTH(N'suporte.ConteudosAnexosChamado', N'ChaveNuvem') IS NULL
    BEGIN
        ALTER TABLE suporte.ConteudosAnexosChamado ALTER COLUMN Conteudo varbinary(max) NULL;
        ALTER TABLE suporte.ConteudosAnexosChamado ADD ChaveNuvem uniqueidentifier NULL, HashNuvem binary(32) NULL;
        EXEC(N'ALTER TABLE suporte.ConteudosAnexosChamado ADD CONSTRAINT CK_ConteudosAnexosChamado_Origem
            CHECK (Conteudo IS NOT NULL OR (ChaveNuvem IS NOT NULL AND HashNuvem IS NOT NULL))');
    END;

    IF COL_LENGTH(N'usuarios.FotosPerfil', N'ChaveNuvem') IS NULL
    BEGIN
        ALTER TABLE usuarios.FotosPerfil ALTER COLUMN Conteudo varbinary(max) NULL;
        ALTER TABLE usuarios.FotosPerfil ADD ChaveNuvem uniqueidentifier NULL, HashNuvem binary(32) NULL;
        EXEC(N'ALTER TABLE usuarios.FotosPerfil ADD CONSTRAINT CK_FotosPerfil_Origem
            CHECK (Conteudo IS NOT NULL OR (ChaveNuvem IS NOT NULL AND HashNuvem IS NOT NULL))');
    END;

    EXEC(N'CREATE OR ALTER TRIGGER armazenamento.TR_ConteudosArquivos_ExclusaoNuvem
    ON armazenamento.ConteudosArquivos AFTER DELETE, UPDATE AS
    BEGIN
        SET NOCOUNT ON;
        INSERT armazenamento.ExclusoesNuvem (ChaveNuvem)
        SELECT d.ChaveNuvem FROM deleted d
        WHERE d.ChaveNuvem IS NOT NULL AND NOT EXISTS (SELECT 1 FROM inserted i
            WHERE i.ArquivoId = d.ArquivoId AND i.ChaveNuvem = d.ChaveNuvem);
    END;');

    EXEC(N'CREATE OR ALTER TRIGGER suporte.TR_ConteudosAnexosChamado_ExclusaoNuvem
    ON suporte.ConteudosAnexosChamado AFTER DELETE, UPDATE AS
    BEGIN
        SET NOCOUNT ON;
        INSERT armazenamento.ExclusoesNuvem (ChaveNuvem)
        SELECT d.ChaveNuvem FROM deleted d
        WHERE d.ChaveNuvem IS NOT NULL AND NOT EXISTS (SELECT 1 FROM inserted i
            WHERE i.AnexoChamadoId = d.AnexoChamadoId AND i.ChaveNuvem = d.ChaveNuvem);
    END;');

    EXEC(N'CREATE OR ALTER TRIGGER usuarios.TR_FotosPerfil_ExclusaoNuvem
    ON usuarios.FotosPerfil AFTER DELETE, UPDATE AS
    BEGIN
        SET NOCOUNT ON;
        INSERT armazenamento.ExclusoesNuvem (ChaveNuvem)
        SELECT d.ChaveNuvem FROM deleted d
        WHERE d.ChaveNuvem IS NOT NULL AND NOT EXISTS (SELECT 1 FROM inserted i
            WHERE i.UsuarioId = d.UsuarioId AND i.ChaveNuvem = d.ChaveNuvem);
    END;');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 084_Entrega_Push.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'armazenamento.ExclusoesNuvem', N'U') IS NULL
    THROW 51002, N'Execute o script 083 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'notificacoes.DispositivosPush', N'U') IS NULL
    BEGIN
        CREATE TABLE notificacoes.DispositivosPush
        (
            DispositivoPushId uniqueidentifier NOT NULL CONSTRAINT PK_DispositivosPush PRIMARY KEY,
            UsuarioId uniqueidentifier NOT NULL,
            SessaoId uniqueidentifier NOT NULL,
            HashToken binary(32) NOT NULL CONSTRAINT UQ_DispositivosPush_Hash UNIQUE,
            TokenCifrado varbinary(2048) NOT NULL,
            RegistradoEm datetime2(3) NOT NULL,
            CONSTRAINT FK_DispositivosPush_Usuario FOREIGN KEY (UsuarioId) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT FK_DispositivosPush_Sessao FOREIGN KEY (SessaoId) REFERENCES seguranca.Sessoes (SessaoId)
        );
        CREATE INDEX IX_DispositivosPush_Usuario ON notificacoes.DispositivosPush (UsuarioId, SessaoId);
    END;

    IF OBJECT_ID(N'notificacoes.FilaPush', N'U') IS NULL
    BEGIN
        CREATE TABLE notificacoes.FilaPush
        (
            NotificacaoId uniqueidentifier NOT NULL,
            DispositivoPushId uniqueidentifier NOT NULL,
            Estado varchar(12) NOT NULL,
            Tentativas tinyint NOT NULL CONSTRAINT DF_FilaPush_Tentativas DEFAULT 0,
            TentarEm datetime2(3) NOT NULL,
            ExpiraEm datetime2(3) NOT NULL,
            CONSTRAINT PK_FilaPush PRIMARY KEY (NotificacaoId, DispositivoPushId),
            CONSTRAINT FK_FilaPush_Notificacao FOREIGN KEY (NotificacaoId) REFERENCES notificacoes.Notificacoes (NotificacaoId) ON DELETE CASCADE,
            CONSTRAINT FK_FilaPush_Dispositivo FOREIGN KEY (DispositivoPushId) REFERENCES notificacoes.DispositivosPush (DispositivoPushId) ON DELETE CASCADE,
            CONSTRAINT CK_FilaPush_Estado CHECK (Estado IN ('PENDENTE','PROCESSANDO','ENVIADO','FALHOU','CANCELADO'))
        );
        CREATE INDEX IX_FilaPush_Estado_Data ON notificacoes.FilaPush (Estado, TentarEm);
    END;

    INSERT notificacoes.ConfiguracoesEventos (TipoNotificacaoId, CanalNotificacaoId, Habilitado, Obrigatorio)
    SELECT t.TipoNotificacaoId, c.CanalNotificacaoId, 1, 0
    FROM notificacoes.Tipos t CROSS JOIN notificacoes.Canais c
    WHERE c.Codigo = 'PUSH' AND t.Codigo IN ('ARMAZENAMENTO_70','ARMAZENAMENTO_85','ARMAZENAMENTO_95','ARMAZENAMENTO_100')
        AND NOT EXISTS (SELECT 1 FROM notificacoes.ConfiguracoesEventos e WITH (UPDLOCK,HOLDLOCK)
            WHERE e.TipoNotificacaoId = t.TipoNotificacaoId AND e.CanalNotificacaoId = c.CanalNotificacaoId);

    EXEC(N'CREATE OR ALTER VIEW notificacoes.DestinosPush AS
    SELECT n.NotificacaoId, d.DispositivoPushId, d.TokenCifrado, d.RegistradoEm,
        CASE WHEN n.DataExpiracao < DATEADD(hour, 24, n.DataCriacao) THEN n.DataExpiracao
            ELSE DATEADD(hour, 24, n.DataCriacao) END AS ExpiraEm
    FROM notificacoes.Notificacoes n
    JOIN notificacoes.Tipos t ON t.TipoNotificacaoId = n.TipoNotificacaoId AND t.Ativo = 1
    JOIN notificacoes.ConfiguracoesEventos e ON e.TipoNotificacaoId = n.TipoNotificacaoId AND e.Habilitado = 1
    JOIN notificacoes.Canais c ON c.CanalNotificacaoId = e.CanalNotificacaoId AND c.Codigo = ''PUSH'' AND c.Ativo = 1
    JOIN notificacoes.DispositivosPush d ON d.UsuarioId = n.UsuarioId AND n.DataCriacao >= d.RegistradoEm
    JOIN seguranca.Sessoes s ON s.SessaoId = d.SessaoId AND s.UsuarioId = d.UsuarioId
    JOIN usuarios.Usuarios u ON u.UsuarioId = d.UsuarioId
    LEFT JOIN notificacoes.PreferenciasUsuario p ON p.UsuarioId = n.UsuarioId AND p.TipoNotificacaoId = e.TipoNotificacaoId
        AND p.CanalNotificacaoId = e.CanalNotificacaoId
    WHERE n.Arquivada = 0 AND n.Lida = 0 AND n.DataCriacao > DATEADD(hour, -24, SYSUTCDATETIME())
        AND (n.DataExpiracao IS NULL OR n.DataExpiracao > SYSUTCDATETIME())
        AND u.StatusConta = 2 AND u.EmailConfirmado = 1 AND s.StatusSessao = ''ATIVA''
        AND s.DataExpiracao > SYSUTCDATETIME() AND COALESCE(p.Habilitada, 1) = 1;');

    EXEC(N'CREATE OR ALTER TRIGGER seguranca.TR_Sessoes_RemoverPush ON seguranca.Sessoes AFTER UPDATE AS
    BEGIN
        SET NOCOUNT ON;
        IF UPDATE(StatusSessao)
            DELETE d FROM notificacoes.DispositivosPush d
            JOIN inserted i ON i.SessaoId = d.SessaoId WHERE i.StatusSessao <> ''ATIVA'';
    END;');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 085_Revisoes_Retencao_LGPD.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'notificacoes.DispositivosPush', N'U') IS NULL
    THROW 51002, N'Execute o script 084 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF OBJECT_ID(N'privacidade.RevisoesRetencaoConta', N'U') IS NULL
    BEGIN
        CREATE TABLE privacidade.RevisoesRetencaoConta
        (
            RevisaoId bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_RevisoesRetencaoConta PRIMARY KEY,
            PedidoId uniqueidentifier NOT NULL,
            Escopo varchar(16) NOT NULL,
            Estado varchar(12) NOT NULL,
            RevisarEm date NULL,
            ReferenciaEvidencia varchar(64) NOT NULL,
            OperadorId uniqueidentifier NOT NULL,
            CriadoEm datetime2(3) NOT NULL CONSTRAINT DF_RevisoesRetencaoConta_Data DEFAULT SYSUTCDATETIME(),
            CONSTRAINT FK_RevisoesRetencaoConta_Pedido FOREIGN KEY (PedidoId) REFERENCES privacidade.DesidentificacoesConta (PedidoId),
            CONSTRAINT FK_RevisoesRetencaoConta_Operador FOREIGN KEY (OperadorId) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT CK_RevisoesRetencaoConta_Escopo CHECK (Escopo IN ('TEXTOS_LIVRES','BACKUPS','FORNECEDORES')),
            CONSTRAINT CK_RevisoesRetencaoConta_Estado CHECK (
                (Estado = 'TRATADO' AND RevisarEm IS NULL) OR (Estado = 'RETIDO' AND RevisarEm IS NOT NULL))
        );
        CREATE INDEX IX_RevisoesRetencaoConta_Pedido ON privacidade.RevisoesRetencaoConta (PedidoId, Escopo, RevisaoId DESC);
    END;
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 086_Avisos_Manutencao.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'privacidade.RevisoesRetencaoConta', N'U') IS NULL
    THROW 51002, N'Execute o script 085 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF OBJECT_ID(N'admin.AvisosManutencao', N'U') IS NULL
    BEGIN
        CREATE TABLE admin.AvisosManutencao
        (
            AvisoId uniqueidentifier NOT NULL CONSTRAINT PK_AvisosManutencao PRIMARY KEY,
            Titulo nvarchar(200) NOT NULL,
            Mensagem nvarchar(2000) NOT NULL,
            InicioEm datetime2(3) NOT NULL,
            FimEm datetime2(3) NOT NULL,
            Estado varchar(10) NOT NULL,
            AlteradoEm datetime2(3) NOT NULL CONSTRAINT DF_AvisosManutencao_AlteradoEm DEFAULT SYSUTCDATETIME(),
            VersaoRegistro rowversion NOT NULL,
            CONSTRAINT CK_AvisosManutencao_Periodo CHECK (FimEm > InicioEm),
            CONSTRAINT CK_AvisosManutencao_Estado CHECK (Estado IN ('RASCUNHO','PUBLICADO','CANCELADO'))
        );
        CREATE INDEX IX_AvisosManutencao_Estado_Fim ON admin.AvisosManutencao (Estado, FimEm);
    END;
    INSERT admin.Permissoes (Codigo, Nome, Modulo, Descricao)
    SELECT p.Codigo, p.Nome, 'SISTEMA', p.Descricao FROM (VALUES
        ('SISTEMA.CONSULTAR_MANUTENCOES', N'Consultar manutenções', N'Consulta avisos e rascunhos de manutenção.'),
        ('SISTEMA.GERIR_MANUTENCOES', N'Gerir manutenções', N'Cria, edita, publica e cancela avisos de manutenção.')
    ) p(Codigo, Nome, Descricao)
    WHERE NOT EXISTS (SELECT 1 FROM admin.Permissoes a WITH (UPDLOCK,HOLDLOCK) WHERE a.Codigo = p.Codigo);
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 087_Continuidade_Backups.sql';
GO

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
GO

PRINT N'Aplicando 088_Autenticacao_Totp.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'admin.ExecucoesBackup', N'U') IS NULL
    THROW 51002, N'Execute o script 087 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF COL_LENGTH(N'seguranca.MetodosAutenticacao', N'UltimoPassoTotp') IS NULL
        ALTER TABLE seguranca.MetodosAutenticacao ADD UltimoPassoTotp bigint NULL, SessaoCadastroId uniqueidentifier NULL;
    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'seguranca.MetodosAutenticacao')
        AND name = N'IX_MetodosAutenticacao_TotpCadastro')
        EXEC(N'CREATE INDEX IX_MetodosAutenticacao_TotpCadastro
            ON seguranca.MetodosAutenticacao (UsuarioId, TipoMetodo, Ativo, DataDesativacao, SessaoCadastroId)');
    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'seguranca.CodigosRecuperacao')
        AND name = N'IX_CodigosRecuperacao_UsuarioEstado')
        CREATE INDEX IX_CodigosRecuperacao_UsuarioEstado ON seguranca.CodigosRecuperacao (UsuarioId, DataUtilizacao, DataRevogacao);
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 089_Renovacao_Tolerancia.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF COL_LENGTH(N'seguranca.MetodosAutenticacao', N'UltimoPassoTotp') IS NULL
    THROW 51002, N'Execute o script 088 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF OBJECT_ID(N'assinaturas.PoliticaRenovacaoWeb', N'U') IS NULL
    BEGIN
        CREATE TABLE assinaturas.PoliticaRenovacaoWeb
        (
            PoliticaId tinyint NOT NULL CONSTRAINT PK_PoliticaRenovacaoWeb PRIMARY KEY,
            ToleranciaDias tinyint NOT NULL,
            VersaoRegistro rowversion NOT NULL,
            AlteradaEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            CONSTRAINT CK_PoliticaRenovacaoWeb_Unica CHECK (PoliticaId = 1),
            CONSTRAINT CK_PoliticaRenovacaoWeb_Dias CHECK (ToleranciaDias BETWEEN 0 AND 30)
        );
        INSERT assinaturas.PoliticaRenovacaoWeb (PoliticaId, ToleranciaDias) VALUES (1, 0);
    END;

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'assinaturas.Assinaturas')
        AND name = N'IX_Assinaturas_RenovacaoWeb')
        CREATE INDEX IX_Assinaturas_RenovacaoWeb ON assinaturas.Assinaturas
            (StatusAssinatura, RenovacaoAutomatica, ProvedorPagamento, DataFimToleranciaPagamento, DataFimPeriodoAtual);

    INSERT admin.Permissoes (Codigo, Nome, Modulo, Descricao)
    SELECT v.Codigo, v.Nome, 'COMERCIAL', v.Descricao FROM (VALUES
        ('COMERCIAL.CONSULTAR_RENOVACOES', N'Consultar renovações Web', N'Consulta a fila de assinaturas e a política de tolerância.'),
        ('COMERCIAL.GERIR_TOLERANCIA', N'Gerir tolerância Web', N'Altera o prazo para futuros vencimentos.'))
        v(Codigo, Nome, Descricao)
    WHERE NOT EXISTS (SELECT 1 FROM admin.Permissoes p WITH (UPDLOCK,HOLDLOCK) WHERE p.Codigo = v.Codigo);
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 090_Identidades_Externas.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'assinaturas.PoliticaRenovacaoWeb', N'U') IS NULL
    THROW 51002, N'Execute o script 089 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF OBJECT_ID(N'seguranca.DesafiosIdentidadeExterna', N'U') IS NULL
    BEGIN
        CREATE TABLE seguranca.DesafiosIdentidadeExterna
        (
            DesafioId uniqueidentifier NOT NULL CONSTRAINT PK_DesafiosIdentidadeExterna PRIMARY KEY,
            Provedor tinyint NOT NULL,
            HashNonce binary(32) NOT NULL,
            UsuarioId uniqueidentifier NULL,
            SessaoId uniqueidentifier NULL,
            ExpiraEm datetimeoffset(3) NOT NULL,
            UtilizadoEm datetimeoffset(3) NULL,
            CONSTRAINT CK_DesafiosIdentidadeExterna_Provedor CHECK (Provedor IN (1,2)),
            CONSTRAINT CK_DesafiosIdentidadeExterna_Vinculo CHECK
                ((UsuarioId IS NULL AND SessaoId IS NULL) OR (UsuarioId IS NOT NULL AND SessaoId IS NOT NULL))
        );
        CREATE INDEX IX_DesafiosIdentidadeExterna_ExpiraEm ON seguranca.DesafiosIdentidadeExterna (ExpiraEm);
        CREATE INDEX IX_DesafiosIdentidadeExterna_Usuario ON seguranca.DesafiosIdentidadeExterna (UsuarioId, SessaoId);
    END;
    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'usuarios.IdentidadesExternas')
        AND name = N'IX_IdentidadesExternas_UsuarioProvedor')
        CREATE INDEX IX_IdentidadesExternas_UsuarioProvedor ON usuarios.IdentidadesExternas (UsuarioId, Provedor, Ativa);
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 091_Expurgo_Vidas.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'seguranca.DesafiosIdentidadeExterna', N'U') IS NULL
    THROW 51002, N'Execute o script 090 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
IF OBJECT_ID(N'vidas.ExpurgosVida', N'U') IS NULL
BEGIN
    CREATE TABLE vidas.ExpurgosVida
    (
        VidaId uniqueidentifier NOT NULL CONSTRAINT PK_ExpurgosVida PRIMARY KEY,
        SolicitanteId uniqueidentifier NOT NULL,
        OperadorId uniqueidentifier NULL,
        Prazo datetime2(3) NOT NULL,
        ConcluidoEm datetime2(3) NOT NULL,
        Historias int NOT NULL,
        Memorias int NOT NULL,
        Conversas int NOT NULL,
        Arquivos int NOT NULL,
        CONSTRAINT FK_ExpurgosVida_Vida FOREIGN KEY (VidaId) REFERENCES vidas.Vidas (VidaId)
    );
    CREATE INDEX IX_ExpurgosVida_Solicitante ON vidas.ExpurgosVida (SolicitanteId, ConcluidoEm DESC);
END;

IF OBJECT_ID(N'vidas.ExpurgosVidaObjetos', N'U') IS NULL
    CREATE TABLE vidas.ExpurgosVidaObjetos
    (
        VidaId uniqueidentifier NOT NULL,
        ChaveNuvem uniqueidentifier NOT NULL,
        CONSTRAINT PK_ExpurgosVidaObjetos PRIMARY KEY (VidaId, ChaveNuvem),
        CONSTRAINT FK_ExpurgosVidaObjetos_Vida FOREIGN KEY (VidaId) REFERENCES vidas.ExpurgosVida (VidaId)
    );

INSERT admin.Permissoes (Codigo, Nome, Modulo, Descricao)
SELECT v.Codigo, v.Nome, 'PRIVACIDADE', v.Descricao FROM (VALUES
    ('PRIVACIDADE.CONSULTAR_EXPURGOS_VIDAS', N'Consultar expurgos de vidas', N'Consulta fila e comprovantes de expurgo.'),
    ('PRIVACIDADE.PROCESSAR_EXPURGOS_VIDAS', N'Processar expurgos de vidas', N'Processa exclusivamente solicitações vencidas e aptas.'))
    v(Codigo, Nome, Descricao)
WHERE NOT EXISTS (SELECT 1 FROM admin.Permissoes p WITH (UPDLOCK,HOLDLOCK) WHERE p.Codigo = v.Codigo);

    EXEC(N'CREATE OR ALTER VIEW vidas.FilaExpurgosVida AS
SELECT v.VidaId, v.ExclusaoSolicitadaPorUsuarioId AS SolicitanteId, v.SolicitacaoExclusaoEm AS SolicitadoEm,
    v.ExclusaoDefinitivaPrevistaEm AS Prazo,
    CASE WHEN v.ExclusaoDefinitivaPrevistaEm > SYSUTCDATETIME() THEN ''EM_RECUPERACAO''
        WHEN EXISTS (SELECT 1 FROM ia.Mensagens m JOIN ia.Conversas c ON c.ConversaId = m.ConversaId
            LEFT JOIN ia.Consumo g ON g.OperacaoId = m.CodigoOperacao
            WHERE c.VidaId = v.VidaId AND (m.StatusMensagem = 2 OR g.StatusConsumo = ''RESERVADO''))
            THEN ''GERACAO_EM_PROCESSAMENTO''
        WHEN EXISTS (SELECT 1 FROM armazenamento.VinculosArquivos l JOIN armazenamento.Arquivos a ON a.ArquivoId = l.ArquivoId
            WHERE l.VidaId = v.VidaId AND a.StatusArquivo <> ''EXCLUIDO''
                AND (a.StatusArquivo = ''PENDENTE'' OR a.ProvedorArmazenamento <> ''SQL_SERVER'')
                AND NOT EXISTS (SELECT 1 FROM armazenamento.VinculosArquivos outro
                    WHERE outro.ArquivoId = a.ArquivoId AND outro.VidaId <> v.VidaId AND outro.DataDesvinculo IS NULL))
            THEN ''ARQUIVO_REQUER_REVISAO''
        ELSE ''APTO'' END AS Estado
FROM vidas.Vidas v WHERE v.StatusVida = 3;');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 092_Downgrade_Web.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'vidas.ExpurgosVida', N'U') IS NULL
    THROW 51002, N'Execute o script 091 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF COL_LENGTH(N'assinaturas.AlteracoesAgendadas', N'CanalWeb') IS NULL
    BEGIN
        ALTER TABLE assinaturas.AlteracoesAgendadas ADD CanalWeb bit NOT NULL
            CONSTRAINT DF_AlteracoesAgendadas_CanalWeb DEFAULT (0);
        EXEC(N'CREATE UNIQUE INDEX UX_AlteracoesAgendadas_WebPendente ON assinaturas.AlteracoesAgendadas (AssinaturaId)
            WHERE CanalWeb = 1 AND StatusAlteracao = ''AGENDADA'';');
    END;
    IF COL_LENGTH(N'pagamentos.Transacoes', N'AlteracaoPlanoId') IS NULL
    BEGIN
        ALTER TABLE pagamentos.Transacoes ADD AlteracaoPlanoId uniqueidentifier NULL
            CONSTRAINT FK_Transacoes_AlteracaoPlano REFERENCES assinaturas.AlteracoesAgendadas (AlteracaoAgendadaId);
        EXEC(N'CREATE INDEX IX_Transacoes_AlteracaoPlano ON pagamentos.Transacoes (AlteracaoPlanoId, StatusTransacao)
            WHERE AlteracaoPlanoId IS NOT NULL;');
    END;

    INSERT admin.Permissoes (Codigo, Nome, Modulo, Descricao)
    SELECT 'COMERCIAL.CONSULTAR_MUDANCAS_PLANO', N'Consultar mudanças de plano', 'COMERCIAL',
        N'Consulta alterações Web e pagamentos relacionados.'
    WHERE NOT EXISTS (SELECT 1 FROM admin.Permissoes WITH (UPDLOCK,HOLDLOCK)
        WHERE Codigo = 'COMERCIAL.CONSULTAR_MUDANCAS_PLANO');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 093_Compras_Espaco_Web.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF COL_LENGTH(N'pagamentos.Transacoes', N'AlteracaoPlanoId') IS NULL
    THROW 51002, N'Execute o script 092 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF OBJECT_ID(N'armazenamento.ComprasEspacoWeb', N'U') IS NULL
    BEGIN
        ALTER TABLE pagamentos.Transacoes DROP CONSTRAINT CK_Transacoes_Origem;
        ALTER TABLE pagamentos.Transacoes WITH CHECK ADD CONSTRAINT CK_Transacoes_Origem CHECK (
            TipoOrigem IN ('ASSINATURA','VIDA_ADICIONAL','CREDITOS','OUTRA','ARMAZENAMENTO'));
        CREATE TABLE armazenamento.ComprasEspacoWeb
        (
            TransacaoId uniqueidentifier NOT NULL CONSTRAINT PK_ComprasEspacoWeb PRIMARY KEY,
            PacoteEspacoId int NOT NULL,
            CicloArmazenamentoId bigint NOT NULL,
            EspacoBytes bigint NOT NULL,
            ValidaAte datetime2(3) NOT NULL,
            Estado varchar(12) NOT NULL CONSTRAINT DF_ComprasEspacoWeb_Estado DEFAULT 'PENDENTE',
            ConfirmadaEm datetime2(3) NULL,
            EstornadaEm datetime2(3) NULL,
            CONSTRAINT FK_ComprasEspacoWeb_Transacao FOREIGN KEY (TransacaoId) REFERENCES pagamentos.Transacoes (TransacaoId),
            CONSTRAINT FK_ComprasEspacoWeb_Pacote FOREIGN KEY (PacoteEspacoId) REFERENCES armazenamento.PacotesEspaco (PacoteEspacoId),
            CONSTRAINT FK_ComprasEspacoWeb_Ciclo FOREIGN KEY (CicloArmazenamentoId) REFERENCES armazenamento.CiclosArmazenamento (CicloArmazenamentoId),
            CONSTRAINT CK_ComprasEspacoWeb_Espaco CHECK (EspacoBytes > 0),
            CONSTRAINT CK_ComprasEspacoWeb_Estado CHECK (
                (Estado = 'PENDENTE' AND ConfirmadaEm IS NULL AND EstornadaEm IS NULL) OR
                (Estado IN ('ATIVA','SEM_COTA') AND ConfirmadaEm IS NOT NULL AND EstornadaEm IS NULL) OR
                (Estado = 'ESTORNADA' AND ConfirmadaEm IS NOT NULL AND EstornadaEm IS NOT NULL))
        );
        CREATE INDEX IX_ComprasEspacoWeb_Fila ON armazenamento.ComprasEspacoWeb (Estado, ValidaAte, TransacaoId);
    END;
    INSERT admin.Permissoes (Codigo, Nome, Modulo, Descricao)
    SELECT 'COMERCIAL.CONSULTAR_COMPRAS_ESPACO', N'Consultar compras de espaço', 'COMERCIAL',
        N'Consulta compras Web e pagamentos sem concessão de cota.'
    WHERE NOT EXISTS (SELECT 1 FROM admin.Permissoes WITH (UPDLOCK,HOLDLOCK)
        WHERE Codigo = 'COMERCIAL.CONSULTAR_COMPRAS_ESPACO');
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 094_Vagas_Vidas_Web.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'armazenamento.ComprasEspacoWeb', N'U') IS NULL
    THROW 51002, N'Execute o script 093 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF OBJECT_ID(N'assinaturas.PrecosVagasWeb', N'U') IS NULL
        CREATE TABLE assinaturas.PrecosVagasWeb
        (
            PlanoId uniqueidentifier NOT NULL CONSTRAINT PK_PrecosVagasWeb PRIMARY KEY,
            ValorMensal decimal(9,2) NOT NULL,
            Habilitado bit NOT NULL,
            VersaoRegistro rowversion NOT NULL,
            CONSTRAINT CK_PrecosVagasWeb_Valor CHECK (ValorMensal > 0),
            CONSTRAINT FK_PrecosVagasWeb_Plano FOREIGN KEY (PlanoId) REFERENCES assinaturas.Planos (PlanoId)
        );

    IF OBJECT_ID(N'assinaturas.ComprasVagasWeb', N'U') IS NULL
    BEGIN
        CREATE TABLE assinaturas.ComprasVagasWeb
        (
            TransacaoId uniqueidentifier NOT NULL CONSTRAINT PK_ComprasVagasWeb PRIMARY KEY,
            CicloAssinaturaId uniqueidentifier NOT NULL,
            Vagas smallint NOT NULL,
            ValidaAte datetime2(3) NOT NULL,
            Estado varchar(12) NOT NULL DEFAULT 'PENDENTE',
            ConfirmadaEm datetime2(3) NULL,
            CONSTRAINT FK_ComprasVagasWeb_Transacao FOREIGN KEY (TransacaoId) REFERENCES pagamentos.Transacoes (TransacaoId),
            CONSTRAINT FK_ComprasVagasWeb_Ciclo FOREIGN KEY (CicloAssinaturaId) REFERENCES assinaturas.CiclosAssinatura (CicloAssinaturaId),
            CONSTRAINT CK_ComprasVagasWeb_Vagas CHECK (Vagas BETWEEN 1 AND 20),
            CONSTRAINT CK_ComprasVagasWeb_Estado CHECK (
                (Estado = 'PENDENTE' AND ConfirmadaEm IS NULL) OR
                (Estado IN ('ATIVA','SEM_VAGAS','EXPIRADA','ESTORNADA') AND ConfirmadaEm IS NOT NULL))
        );
        CREATE INDEX IX_ComprasVagasWeb_Validade ON assinaturas.ComprasVagasWeb (Estado, ValidaAte, TransacaoId);
        CREATE INDEX IX_ComprasVagasWeb_Ciclo ON assinaturas.ComprasVagasWeb (CicloAssinaturaId, Estado);
    END;

    INSERT admin.Permissoes (Codigo, Nome, Modulo, Descricao)
    SELECT v.Codigo, v.Nome, 'COMERCIAL', N'Operações com vagas de vida adicional compradas pela Web.'
    FROM (VALUES ('COMERCIAL.CONSULTAR_VAGAS_WEB', N'Consultar vagas Web'),
        ('COMERCIAL.GERIR_PRECO_VAGAS_WEB', N'Gerir preço de vagas Web')) v(Codigo, Nome)
    WHERE NOT EXISTS (SELECT 1 FROM admin.Permissoes p WITH (UPDLOCK,HOLDLOCK) WHERE p.Codigo = v.Codigo);
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 095_Conciliacao_Adicionais.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'assinaturas.ComprasVagasWeb', N'U') IS NULL
    THROW 51002, N'Execute o script 094 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'pagamentos.ConciliacoesAdicionais', N'U') IS NULL
    BEGIN
        CREATE TABLE pagamentos.ConciliacoesAdicionais
        (
            TransacaoId uniqueidentifier NOT NULL CONSTRAINT PK_ConciliacoesAdicionais PRIMARY KEY,
            AbertaEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            OperadorId uniqueidentifier NULL,
            VersaoRegistro rowversion NOT NULL,
            CONSTRAINT FK_ConciliacoesAdicionais_Transacao FOREIGN KEY (TransacaoId) REFERENCES pagamentos.Transacoes (TransacaoId),
            CONSTRAINT FK_ConciliacoesAdicionais_Operador FOREIGN KEY (OperadorId) REFERENCES usuarios.Usuarios (UsuarioId)
        );
        CREATE INDEX IX_ConciliacoesAdicionais_Data ON pagamentos.ConciliacoesAdicionais (AbertaEm, TransacaoId);
    END;

    IF OBJECT_ID(N'pagamentos.EventosConciliacaoAdicional', N'U') IS NULL
    BEGIN
        CREATE TABLE pagamentos.EventosConciliacaoAdicional
        (
            EventoId bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_EventosConciliacaoAdicional PRIMARY KEY,
            TransacaoId uniqueidentifier NOT NULL,
            OperadorId uniqueidentifier NOT NULL,
            Tipo varchar(12) NOT NULL,
            Anotacao nvarchar(500) NULL,
            ChaveAnotacao uniqueidentifier NULL,
            CriadoEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            CONSTRAINT FK_EventosConciliacaoAdicional_Caso FOREIGN KEY (TransacaoId)
                REFERENCES pagamentos.ConciliacoesAdicionais (TransacaoId),
            CONSTRAINT FK_EventosConciliacaoAdicional_Operador FOREIGN KEY (OperadorId) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT CK_EventosConciliacaoAdicional_Tipo CHECK (
                (Tipo IN ('ASSUMIU','LIBEROU') AND Anotacao IS NULL AND ChaveAnotacao IS NULL) OR
                (Tipo = 'ANOTACAO' AND Anotacao IS NOT NULL AND ChaveAnotacao IS NOT NULL))
        );
        CREATE INDEX IX_EventosConciliacaoAdicional_Caso ON pagamentos.EventosConciliacaoAdicional (TransacaoId, EventoId DESC);
    END;

    ;WITH existentes AS (
        SELECT TransacaoId, ConfirmadaEm FROM armazenamento.ComprasEspacoWeb WHERE Estado = 'SEM_COTA'
        UNION ALL
        SELECT TransacaoId, ConfirmadaEm FROM assinaturas.ComprasVagasWeb WHERE Estado = 'SEM_VAGAS'
    )
    INSERT pagamentos.ConciliacoesAdicionais (TransacaoId, AbertaEm)
    SELECT e.TransacaoId, COALESCE(e.ConfirmadaEm, SYSUTCDATETIME()) FROM existentes e
    WHERE NOT EXISTS (SELECT 1 FROM pagamentos.ConciliacoesAdicionais c WITH (UPDLOCK,HOLDLOCK) WHERE c.TransacaoId = e.TransacaoId);

    INSERT admin.Permissoes (Codigo, Nome, Modulo, Descricao)
    SELECT v.Codigo, v.Nome, 'FINANCEIRO', N'Conciliação de adicionais pagos sem benefício.'
    FROM (VALUES ('FINANCEIRO.CONSULTAR_CONCILIACAO_ADICIONAIS', N'Consultar conciliação de adicionais'),
        ('FINANCEIRO.GERIR_CONCILIACAO_ADICIONAIS', N'Gerir conciliação de adicionais')) v(Codigo, Nome)
    WHERE NOT EXISTS (SELECT 1 FROM admin.Permissoes p WITH (UPDLOCK,HOLDLOCK) WHERE p.Codigo = v.Codigo);

    EXEC(N'CREATE OR ALTER VIEW pagamentos.SituacaoConciliacoesAdicionais AS
        SELECT c.TransacaoId, t.UsuarioId, t.TipoOrigem, t.Valor, t.Moeda, c.AbertaEm, c.OperadorId, c.VersaoRegistro,
            CASE WHEN t.StatusTransacao = ''ESTORNADA'' THEN ''RESOLVIDA''
                WHEN r.StatusReembolso IN (''SOLICITADO'',''PROCESSANDO'') THEN ''EM_ESTORNO''
                WHEN r.StatusReembolso IN (''CANCELADO'',''RECUSADO'',''ERRO'') THEN ''ESTORNO_FALHOU''
                WHEN c.OperadorId IS NOT NULL THEN ''EM_ANALISE'' ELSE ''PENDENTE'' END AS Estado
        FROM pagamentos.ConciliacoesAdicionais c
        JOIN pagamentos.Transacoes t ON t.TransacaoId = c.TransacaoId
        OUTER APPLY (SELECT TOP (1) StatusReembolso FROM pagamentos.Reembolsos
            WHERE TransacaoId = c.TransacaoId
            ORDER BY CASE WHEN StatusReembolso IN (''SOLICITADO'',''PROCESSANDO'') THEN 0 ELSE 1 END,
                DataSolicitacao DESC, ReembolsoId DESC) r;');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 096_Triagem_E_Avaliacao_Suporte.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'suporte.Chamados', N'U') IS NULL OR OBJECT_ID(N'admin.PermissaoAtiva', N'IF') IS NULL
    THROW 51002, N'Aplique os scripts anteriores de suporte e administração.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'suporte.AtribuicoesChamado', N'U') IS NULL
    BEGIN
        CREATE TABLE suporte.AtribuicoesChamado
        (
            AtribuicaoId bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_AtribuicoesChamado PRIMARY KEY,
            ChamadoId uniqueidentifier NOT NULL,
            OperadorId uniqueidentifier NOT NULL,
            ResponsavelAnteriorId uniqueidentifier NULL,
            ResponsavelId uniqueidentifier NULL,
            DataEvento datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            CONSTRAINT FK_AtribuicoesChamado_Chamado FOREIGN KEY (ChamadoId)
                REFERENCES suporte.Chamados (ChamadoId) ON DELETE CASCADE,
            CONSTRAINT FK_AtribuicoesChamado_Operador FOREIGN KEY (OperadorId) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT FK_AtribuicoesChamado_Anterior FOREIGN KEY (ResponsavelAnteriorId) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT FK_AtribuicoesChamado_Responsavel FOREIGN KEY (ResponsavelId) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT CK_AtribuicoesChamado_Alteracao CHECK (
                (ResponsavelAnteriorId IS NULL AND ResponsavelId IS NOT NULL) OR
                (ResponsavelAnteriorId IS NOT NULL AND ResponsavelId IS NULL) OR
                (ResponsavelAnteriorId IS NOT NULL AND ResponsavelId IS NOT NULL AND ResponsavelAnteriorId <> ResponsavelId))
        );
        CREATE INDEX IX_AtribuicoesChamado_Historico ON suporte.AtribuicoesChamado (ChamadoId, AtribuicaoId DESC)
            INCLUDE (ResponsavelId);
    END;

    IF OBJECT_ID(N'suporte.AvaliacoesChamado', N'U') IS NULL
    BEGIN
        CREATE TABLE suporte.AvaliacoesChamado
        (
            ChamadoId uniqueidentifier NOT NULL CONSTRAINT PK_AvaliacoesChamado PRIMARY KEY,
            Estrelas int NOT NULL CONSTRAINT CK_AvaliacoesChamado_Estrelas CHECK (Estrelas BETWEEN 1 AND 5),
            AvaliadoEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            CONSTRAINT FK_AvaliacoesChamado_Chamado FOREIGN KEY (ChamadoId)
                REFERENCES suporte.Chamados (ChamadoId) ON DELETE CASCADE
        );
        CREATE INDEX IX_AvaliacoesChamado_Data ON suporte.AvaliacoesChamado (AvaliadoEm) INCLUDE (Estrelas);
    END;

    IF NOT EXISTS (SELECT 1 FROM admin.Permissoes WITH (UPDLOCK,HOLDLOCK) WHERE Codigo = 'SUPORTE.GERIR_FILA')
        INSERT admin.Permissoes (Codigo, Nome, Modulo, Descricao)
        VALUES ('SUPORTE.GERIR_FILA', N'Gerir fila de suporte', 'SUPORTE',
            N'Transferir e liberar chamados de outros atendentes e consultar avaliações agregadas.');

    EXEC(N'CREATE OR ALTER VIEW suporte.FilaAtendimento AS
        SELECT c.ChamadoId, c.NumeroProtocolo, c.UsuarioSolicitanteId, c.Assunto, c.DescricaoInicial,
            s.Codigo AS Status, c.DataAtualizacao, a.ResponsavelId,
            CASE WHEN a.ResponsavelId IS NULL OR p.Permitido IS NULL THEN CAST(1 AS bit) ELSE CAST(0 AS bit) END AS SemAtendente,
            COALESCE(a.AtribuicaoId, CONVERT(bigint, 0)) AS VersaoAtribuicao
        FROM suporte.Chamados c
        JOIN suporte.StatusChamado s ON s.StatusChamadoId = c.StatusChamadoId
        OUTER APPLY (
            SELECT TOP (1) AtribuicaoId, ResponsavelId FROM suporte.AtribuicoesChamado
            WHERE ChamadoId = c.ChamadoId ORDER BY AtribuicaoId DESC
        ) a
        OUTER APPLY admin.PermissaoAtiva(a.ResponsavelId, ''SUPORTE.ATENDER'') p;');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 097_Comentarios_Historias_E_Memorias.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'vidas.Historias', N'U') IS NULL OR OBJECT_ID(N'memorias.Memorias', N'U') IS NULL
    THROW 51002, N'Aplique os scripts dos módulos de histórias e memórias.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'vidas.ComentariosConteudo', N'U') IS NULL
    BEGIN
        CREATE TABLE vidas.ComentariosConteudo
        (
            ComentarioId uniqueidentifier NOT NULL CONSTRAINT PK_ComentariosConteudo PRIMARY KEY,
            HistoriaId uniqueidentifier NULL,
            MemoriaId uniqueidentifier NULL,
            PaiId uniqueidentifier NULL,
            AutorId uniqueidentifier NOT NULL,
            Chave uniqueidentifier NOT NULL,
            Texto nvarchar(2000) NULL,
            CriadoEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            EditadoEm datetime2(3) NULL,
            Oculto bit NOT NULL DEFAULT 0,
            Excluido bit NOT NULL DEFAULT 0,
            Fixado bit NOT NULL DEFAULT 0,
            VersaoRegistro rowversion NOT NULL,
            CONSTRAINT FK_ComentariosConteudo_Historia FOREIGN KEY (HistoriaId) REFERENCES vidas.Historias (HistoriaId) ON DELETE CASCADE,
            CONSTRAINT FK_ComentariosConteudo_Memoria FOREIGN KEY (MemoriaId) REFERENCES memorias.Memorias (MemoriaId) ON DELETE CASCADE,
            CONSTRAINT FK_ComentariosConteudo_Pai FOREIGN KEY (PaiId) REFERENCES vidas.ComentariosConteudo (ComentarioId),
            CONSTRAINT FK_ComentariosConteudo_Autor FOREIGN KEY (AutorId) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT CK_ComentariosConteudo_Alvo CHECK (
                (HistoriaId IS NOT NULL AND MemoriaId IS NULL) OR (HistoriaId IS NULL AND MemoriaId IS NOT NULL)),
            CONSTRAINT CK_ComentariosConteudo_Exclusao CHECK ((Excluido = 0 AND Texto IS NOT NULL) OR (Excluido = 1 AND Texto IS NULL)),
            CONSTRAINT CK_ComentariosConteudo_Fixado CHECK (Fixado = 0 OR (PaiId IS NULL AND Oculto = 0 AND Excluido = 0))
        );
        CREATE UNIQUE INDEX UX_ComentariosConteudo_Historia ON vidas.ComentariosConteudo (HistoriaId, AutorId, Chave) WHERE HistoriaId IS NOT NULL;
        CREATE UNIQUE INDEX UX_ComentariosConteudo_Memoria ON vidas.ComentariosConteudo (MemoriaId, AutorId, Chave) WHERE MemoriaId IS NOT NULL;
        CREATE INDEX IX_ComentariosConteudo_Pai ON vidas.ComentariosConteudo (PaiId, CriadoEm);
    END;

    IF OBJECT_ID(N'vidas.ModeracaoComentariosConteudo', N'U') IS NULL
    BEGIN
        CREATE TABLE vidas.ModeracaoComentariosConteudo
        (
            EventoId bigint IDENTITY PRIMARY KEY,
            ComentarioId uniqueidentifier NOT NULL,
            OperadorId uniqueidentifier NOT NULL,
            Acao varchar(16) NOT NULL,
            Motivo nvarchar(500) NULL,
            CriadoEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            CONSTRAINT FK_ModeracaoComentarios_Comentario FOREIGN KEY (ComentarioId)
                REFERENCES vidas.ComentariosConteudo (ComentarioId) ON DELETE CASCADE,
            CONSTRAINT FK_ModeracaoComentarios_Operador FOREIGN KEY (OperadorId) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT CK_ModeracaoComentarios_Acao CHECK (
                (Acao = 'OCULTO' AND Motivo IS NOT NULL) OR
                (Acao IN ('RESTAURADO', 'FIXADO', 'DESFIXADO') AND Motivo IS NULL))
        );
        CREATE INDEX IX_ModeracaoComentarios_Comentario ON vidas.ModeracaoComentariosConteudo (ComentarioId, EventoId DESC);
    END;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 098_Gestao_Compartilhamentos_Conversas.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'ia.ConversasAcessiveis', N'IF') IS NULL
    THROW 51002, N'Aplique os scripts de compartilhamento de conversas.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF COL_LENGTH(N'ia.ConversaCompartilhamentos', N'VersaoPublico') IS NULL
        ALTER TABLE ia.ConversaCompartilhamentos ADD VersaoPublico rowversion NOT NULL;

    IF OBJECT_ID(N'ia.ConversaCompartilhamentosRecebidosArquivados', N'U') IS NULL
    BEGIN
        CREATE TABLE ia.ConversaCompartilhamentosRecebidosArquivados
        (
            UsuarioId uniqueidentifier NOT NULL,
            CompartilhamentoId uniqueidentifier NOT NULL,
            ArquivadoEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            CONSTRAINT PK_CompartilhamentosRecebidosArquivados PRIMARY KEY (UsuarioId, CompartilhamentoId),
            CONSTRAINT FK_CompartilhamentosRecebidosArquivados_Usuario FOREIGN KEY (UsuarioId) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT FK_CompartilhamentosRecebidosArquivados_Compartilhamento FOREIGN KEY (CompartilhamentoId)
                REFERENCES ia.ConversaCompartilhamentos (CompartilhamentoId) ON DELETE CASCADE
        );
        CREATE INDEX IX_CompartilhamentosRecebidosArquivados_Compartilhamento
            ON ia.ConversaCompartilhamentosRecebidosArquivados (CompartilhamentoId);
    END;

    IF OBJECT_ID(N'ia.HistoricoPublicoCompartilhamento', N'U') IS NULL
    BEGIN
        CREATE TABLE ia.HistoricoPublicoCompartilhamento
        (
            EventoId bigint IDENTITY NOT NULL PRIMARY KEY,
            CompartilhamentoId uniqueidentifier NOT NULL,
            EscopoAnterior tinyint NOT NULL,
            EscopoNovo tinyint NOT NULL,
            Incluidos nvarchar(max) NOT NULL,
            Removidos nvarchar(max) NOT NULL,
            RegistradoEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            CONSTRAINT FK_HistoricoPublico_Compartilhamento FOREIGN KEY (CompartilhamentoId)
                REFERENCES ia.ConversaCompartilhamentos (CompartilhamentoId) ON DELETE CASCADE,
            CONSTRAINT CK_HistoricoPublico_Escopos CHECK (EscopoAnterior IN (1,2) AND EscopoNovo IN (1,2)),
            CONSTRAINT CK_HistoricoPublico_Destinatarios CHECK (ISJSON(Incluidos) = 1 AND ISJSON(Removidos) = 1)
        );
        CREATE INDEX IX_HistoricoPublico_Compartilhamento ON ia.HistoricoPublicoCompartilhamento (CompartilhamentoId, EventoId DESC);
    END;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 099_Preferencias_Canais_Notificacoes.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'notificacoes.DestinosPush', N'V') IS NULL OR OBJECT_ID(N'notificacoes.EventosCotaEmail', N'V') IS NULL
    THROW 51002, N'Aplique os scripts anteriores de e-mail e push.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'notificacoes.HistoricoPreferenciasUsuario', N'U') IS NULL
    BEGIN
        CREATE TABLE notificacoes.HistoricoPreferenciasUsuario
        (
            EventoId bigint IDENTITY NOT NULL PRIMARY KEY,
            UsuarioId uniqueidentifier NOT NULL,
            TipoNotificacaoId int NOT NULL,
            CanalNotificacaoId tinyint NOT NULL,
            Anterior bit NULL,
            Atual bit NULL,
            AlteradoEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            CONSTRAINT FK_HistoricoPreferencias_Usuario FOREIGN KEY (UsuarioId) REFERENCES usuarios.Usuarios (UsuarioId) ON DELETE CASCADE,
            CONSTRAINT FK_HistoricoPreferencias_Tipo FOREIGN KEY (TipoNotificacaoId) REFERENCES notificacoes.Tipos (TipoNotificacaoId) ON DELETE CASCADE,
            CONSTRAINT FK_HistoricoPreferencias_Canal FOREIGN KEY (CanalNotificacaoId) REFERENCES notificacoes.Canais (CanalNotificacaoId) ON DELETE CASCADE
        );
        CREATE INDEX IX_HistoricoPreferencias_UsuarioCanal ON notificacoes.HistoricoPreferenciasUsuario (UsuarioId, CanalNotificacaoId, EventoId DESC);
    END;

    EXEC(N'CREATE OR ALTER TRIGGER notificacoes.TR_PreferenciasUsuario_Historico ON notificacoes.PreferenciasUsuario
    AFTER INSERT, UPDATE, DELETE AS
    BEGIN
        SET NOCOUNT ON;
        INSERT notificacoes.HistoricoPreferenciasUsuario (UsuarioId, TipoNotificacaoId, CanalNotificacaoId, Anterior, Atual)
        SELECT COALESCE(i.UsuarioId, d.UsuarioId), COALESCE(i.TipoNotificacaoId, d.TipoNotificacaoId),
            COALESCE(i.CanalNotificacaoId, d.CanalNotificacaoId), d.Habilitada, i.Habilitada
        FROM inserted i FULL JOIN deleted d ON i.UsuarioId = d.UsuarioId AND i.TipoNotificacaoId = d.TipoNotificacaoId
            AND i.CanalNotificacaoId = d.CanalNotificacaoId
        WHERE i.Habilitada IS NULL OR d.Habilitada IS NULL OR i.Habilitada <> d.Habilitada;
    END;');

    EXEC(N'CREATE OR ALTER FUNCTION notificacoes.PreferenciasCanal(@Usuario uniqueidentifier, @Canal varchar(20))
    RETURNS TABLE AS RETURN (
        SELECT t.TipoNotificacaoId, c.CanalNotificacaoId, t.Codigo AS Tipo, t.Nome, g.Codigo AS Categoria,
            g.Nome AS NomeCategoria, g.OrdemExibicao, t.Descricao, e.Habilitado AS Disponivel,
            CONVERT(bit, CASE WHEN e.Obrigatorio = 1 OR t.Obrigatoria = 1 THEN 1 ELSE 0 END) AS Obrigatorio,
            p.Habilitada AS Preferencia,
            CONVERT(bit, CASE WHEN e.Habilitado = 0 THEN 0 WHEN e.Obrigatorio = 1 OR t.Obrigatoria = 1 THEN 1
                ELSE COALESCE(p.Habilitada, CASE WHEN c.Codigo = ''EMAIL'' THEN 0 ELSE 1 END) END) AS Efetiva
        FROM notificacoes.ConfiguracoesEventos e
        JOIN notificacoes.Canais c ON c.CanalNotificacaoId = e.CanalNotificacaoId AND c.Codigo = @Canal AND c.Ativo = 1
        JOIN notificacoes.Tipos t ON t.TipoNotificacaoId = e.TipoNotificacaoId AND t.Ativo = 1
        JOIN notificacoes.Categorias g ON g.CategoriaNotificacaoId = t.CategoriaNotificacaoId AND g.Ativa = 1
        LEFT JOIN notificacoes.PreferenciasUsuario p ON p.UsuarioId = @Usuario AND p.TipoNotificacaoId = e.TipoNotificacaoId
            AND p.CanalNotificacaoId = e.CanalNotificacaoId
        WHERE c.Codigo <> ''EMAIL'' OR EXISTS (
            SELECT 1 FROM notificacoes.EventosCotaEmail x WHERE x.TipoNotificacaoId = t.TipoNotificacaoId
                AND x.CanalNotificacaoId = c.CanalNotificacaoId)
    );');


    EXEC(N'CREATE OR ALTER VIEW notificacoes.DestinosPush AS
    SELECT n.NotificacaoId, d.DispositivoPushId, d.TokenCifrado, d.RegistradoEm,
        CASE WHEN n.DataExpiracao < DATEADD(hour, 24, n.DataCriacao) THEN n.DataExpiracao
            ELSE DATEADD(hour, 24, n.DataCriacao) END AS ExpiraEm
    FROM notificacoes.Notificacoes n
    JOIN notificacoes.Tipos t ON t.TipoNotificacaoId = n.TipoNotificacaoId AND t.Ativo = 1
    JOIN notificacoes.ConfiguracoesEventos e ON e.TipoNotificacaoId = n.TipoNotificacaoId AND e.Habilitado = 1
    JOIN notificacoes.Canais c ON c.CanalNotificacaoId = e.CanalNotificacaoId AND c.Codigo = ''PUSH'' AND c.Ativo = 1
    JOIN notificacoes.DispositivosPush d ON d.UsuarioId = n.UsuarioId AND n.DataCriacao >= d.RegistradoEm
    JOIN seguranca.Sessoes s ON s.SessaoId = d.SessaoId AND s.UsuarioId = d.UsuarioId
    JOIN usuarios.Usuarios u ON u.UsuarioId = d.UsuarioId
    LEFT JOIN notificacoes.PreferenciasUsuario p ON p.UsuarioId = n.UsuarioId AND p.TipoNotificacaoId = e.TipoNotificacaoId
        AND p.CanalNotificacaoId = e.CanalNotificacaoId
    WHERE n.Arquivada = 0 AND n.Lida = 0 AND n.DataCriacao > DATEADD(hour, -24, SYSUTCDATETIME())
        AND (n.DataExpiracao IS NULL OR n.DataExpiracao > SYSUTCDATETIME())
        AND u.StatusConta = 2 AND u.EmailConfirmado = 1 AND s.StatusSessao = ''ATIVA''
        AND s.DataExpiracao > SYSUTCDATETIME() AND (e.Obrigatorio = 1 OR t.Obrigatoria = 1 OR COALESCE(p.Habilitada, 1) = 1);');

    EXEC(N'CREATE OR ALTER VIEW notificacoes.DestinosAlertasCotaEmail AS
    SELECT n.NotificacaoId, n.UsuarioId, u.Email, n.Titulo, n.Mensagem, n.DataCriacao,
        CASE WHEN n.DataExpiracao < DATEADD(hour, 24, n.DataCriacao) THEN n.DataExpiracao
            ELSE DATEADD(hour, 24, n.DataCriacao) END AS DataExpiracao
    FROM notificacoes.Notificacoes n
    JOIN notificacoes.EventosCotaEmail e ON e.TipoNotificacaoId = n.TipoNotificacaoId AND e.Habilitado = 1
    JOIN notificacoes.Tipos t ON t.TipoNotificacaoId = e.TipoNotificacaoId
    JOIN notificacoes.ConfiguracoesEventos c ON c.TipoNotificacaoId = e.TipoNotificacaoId AND c.CanalNotificacaoId = e.CanalNotificacaoId
    LEFT JOIN notificacoes.PreferenciasUsuario p ON p.UsuarioId = n.UsuarioId AND p.TipoNotificacaoId = e.TipoNotificacaoId
        AND p.CanalNotificacaoId = e.CanalNotificacaoId AND p.Habilitada = 1 AND p.DataAlteracao <= n.DataCriacao
    JOIN usuarios.Usuarios u ON u.UsuarioId = n.UsuarioId AND u.StatusConta = 2 AND u.EmailConfirmado = 1
    WHERE n.EntidadeTipo = ''ARMAZENAMENTO'' AND (p.UsuarioId IS NOT NULL OR t.Obrigatoria = 1 OR c.Obrigatorio = 1);');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 100_Capa_Da_Vida.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'vidas.CapasVida', N'U') IS NULL
    BEGIN
        CREATE TABLE vidas.CapasVida
        (
            VidaId uniqueidentifier NOT NULL CONSTRAINT PK_CapasVida PRIMARY KEY,
            HistoriaId uniqueidentifier NOT NULL,
            ArquivoId uniqueidentifier NOT NULL,
            CONSTRAINT FK_CapasVida_Vida FOREIGN KEY (VidaId) REFERENCES vidas.Vidas (VidaId),
            CONSTRAINT FK_CapasVida_Historia FOREIGN KEY (HistoriaId) REFERENCES vidas.Historias (HistoriaId) ON DELETE CASCADE,
            CONSTRAINT FK_CapasVida_Arquivo FOREIGN KEY (ArquivoId) REFERENCES armazenamento.Arquivos (ArquivoId) ON DELETE CASCADE
        );
        CREATE INDEX IX_CapasVida_Historia ON vidas.CapasVida (HistoriaId);
        CREATE INDEX IX_CapasVida_Arquivo ON vidas.CapasVida (ArquivoId);
    END;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 101_Chats_Da_Vida.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'vidas.ExpurgosVida', N'U') IS NULL
    THROW 51002, N'Aplique os scripts anteriores de vidas.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'vidas.ChatsVida', N'U') IS NULL
    BEGIN
        CREATE TABLE vidas.ChatsVida
        (
            ChatId uniqueidentifier NOT NULL CONSTRAINT PK_ChatsVida PRIMARY KEY,
            VidaId uniqueidentifier NOT NULL,
            CriadoPor uniqueidentifier NOT NULL,
            Chave uniqueidentifier NOT NULL,
            HashPedido binary(32) NOT NULL,
            Tipo varchar(6) NOT NULL,
            Titulo nvarchar(120) NULL,
            CriadoEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            AtividadeEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            CONSTRAINT FK_ChatsVida_Vida FOREIGN KEY (VidaId) REFERENCES vidas.Vidas (VidaId) ON DELETE CASCADE,
            CONSTRAINT FK_ChatsVida_Autor FOREIGN KEY (CriadoPor) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT UQ_ChatsVida_Chave UNIQUE (VidaId, CriadoPor, Chave),
            CONSTRAINT CK_ChatsVida_Tipo CHECK ((Tipo = 'DIRETO' AND Titulo IS NULL) OR (Tipo = 'GRUPO' AND Titulo IS NOT NULL))
        );
        CREATE INDEX IX_ChatsVida_Atividade ON vidas.ChatsVida (VidaId, AtividadeEm DESC, ChatId);
    END;

    IF OBJECT_ID(N'vidas.MembrosChatVida', N'U') IS NULL
    BEGIN
        CREATE TABLE vidas.MembrosChatVida
        (
            MembroId bigint IDENTITY NOT NULL CONSTRAINT PK_MembrosChatVida PRIMARY KEY,
            ChatId uniqueidentifier NOT NULL,
            UsuarioId uniqueidentifier NOT NULL,
            EntradaNaVida datetime2(3) NOT NULL,
            AposMensagemId bigint NOT NULL,
            CONSTRAINT FK_MembrosChatVida_Chat FOREIGN KEY (ChatId) REFERENCES vidas.ChatsVida (ChatId) ON DELETE CASCADE,
            CONSTRAINT FK_MembrosChatVida_Usuario FOREIGN KEY (UsuarioId) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT UQ_MembrosChatVida_Usuario UNIQUE (ChatId, UsuarioId)
        );
        CREATE INDEX IX_MembrosChatVida_Usuario ON vidas.MembrosChatVida (UsuarioId, ChatId);
    END;

    IF OBJECT_ID(N'vidas.MensagensChatVida', N'U') IS NULL
    BEGIN
        CREATE TABLE vidas.MensagensChatVida
        (
            MensagemId bigint IDENTITY NOT NULL CONSTRAINT PK_MensagensChatVida PRIMARY KEY,
            ChatId uniqueidentifier NOT NULL,
            AutorId uniqueidentifier NOT NULL,
            Chave uniqueidentifier NOT NULL,
            Texto nvarchar(4000) NOT NULL,
            EnviadaEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            CONSTRAINT FK_MensagensChatVida_Chat FOREIGN KEY (ChatId) REFERENCES vidas.ChatsVida (ChatId) ON DELETE CASCADE,
            CONSTRAINT FK_MensagensChatVida_Autor FOREIGN KEY (AutorId) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT UQ_MensagensChatVida_Chave UNIQUE (ChatId, AutorId, Chave)
        );
        CREATE INDEX IX_MensagensChatVida_Chat ON vidas.MensagensChatVida (ChatId, MensagemId DESC);
    END;

    EXEC(N'CREATE OR ALTER VIEW vidas.MembrosChatVidaAtuais AS
        SELECT m.MembroId, m.ChatId, m.UsuarioId, m.AposMensagemId
        FROM vidas.MembrosChatVida m
        JOIN vidas.ChatsVida c ON c.ChatId = m.ChatId
        JOIN vidas.Participantes p ON p.VidaId = c.VidaId AND p.UsuarioId = m.UsuarioId
            AND p.DataEntrada = m.EntradaNaVida AND p.StatusParticipacao = 1
        JOIN usuarios.Usuarios u ON u.UsuarioId = m.UsuarioId AND u.StatusConta = 2 AND u.EmailConfirmado = 1;');

    EXEC(N'CREATE OR ALTER TRIGGER vidas.TR_Vidas_ExpurgarChats ON vidas.Vidas AFTER UPDATE AS
    BEGIN
        SET NOCOUNT ON;
        IF UPDATE(StatusVida)
            DELETE c FROM vidas.ChatsVida c
            JOIN inserted i ON i.VidaId = c.VidaId
            JOIN deleted d ON d.VidaId = i.VidaId
            WHERE i.StatusVida = 4 AND d.StatusVida <> 4;
    END;');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 102_Checkout_Upgrade_Web.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF OBJECT_ID(N'assinaturas.UpgradesWeb', N'U') IS NULL
    BEGIN
        CREATE TABLE assinaturas.UpgradesWeb
        (
            TransacaoId uniqueidentifier NOT NULL CONSTRAINT PK_UpgradesWeb PRIMARY KEY,
            PlanoAnteriorId uniqueidentifier NOT NULL,
            MensalidadeDestino decimal(18,2) NOT NULL,
            Estado varchar(20) NOT NULL DEFAULT 'AGUARDANDO',
            CotaAnteriorBytes bigint NULL,
            FranquiaAnteriorId uniqueidentifier NULL,
            BonusCreditos bigint NOT NULL DEFAULT 0,
            ConfirmadoEm datetime2(3) NULL,
            RevertidoEm datetime2(3) NULL,
            CONSTRAINT FK_UpgradesWeb_Transacao FOREIGN KEY (TransacaoId) REFERENCES pagamentos.Transacoes (TransacaoId) ON DELETE CASCADE,
            CONSTRAINT FK_UpgradesWeb_Plano FOREIGN KEY (PlanoAnteriorId) REFERENCES assinaturas.Planos (PlanoId),
            CONSTRAINT CK_UpgradesWeb_Valores CHECK (MensalidadeDestino > 0 AND BonusCreditos >= 0 AND
                (CotaAnteriorBytes IS NULL OR CotaAnteriorBytes >= 0)),
            CONSTRAINT CK_UpgradesWeb_Estado CHECK (
                (Estado = 'AGUARDANDO' AND ConfirmadoEm IS NULL AND RevertidoEm IS NULL) OR
                (Estado = 'APLICADO' AND ConfirmadoEm IS NOT NULL AND CotaAnteriorBytes IS NOT NULL) OR
                (Estado = 'SEM_APLICACAO' AND ConfirmadoEm IS NOT NULL AND RevertidoEm IS NULL))
        );
    END;
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 103_Sugestoes_Vida_IA.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'ia.Consumo', N'U') IS NULL
    THROW 51002, N'Instale as tabelas de consumo de créditos de IA.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF OBJECT_ID(N'ia.SugestoesVida', N'U') IS NULL
    BEGIN
        CREATE TABLE ia.SugestoesVida
        (
            OperacaoId uniqueidentifier NOT NULL CONSTRAINT PK_SugestoesVida PRIMARY KEY,
            UsuarioId uniqueidentifier NOT NULL,
            HashPedido binary(32) NOT NULL,
            Estado varchar(16) NOT NULL,
            Nome nvarchar(120) NULL,
            Descricao nvarchar(1000) NULL,
            CriadaEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            ExpiraEm datetime2(3) NOT NULL,
            FinalizadaEm datetime2(3) NULL,
            CONSTRAINT FK_SugestoesVida_Usuario FOREIGN KEY (UsuarioId) REFERENCES usuarios.Usuarios (UsuarioId) ON DELETE CASCADE,
            CONSTRAINT CK_SugestoesVida_Estado CHECK (
                (Estado = 'PROCESSANDO' AND FinalizadaEm IS NULL AND Nome IS NULL AND Descricao IS NULL) OR
                (Estado = 'DISPONIVEL' AND FinalizadaEm IS NOT NULL AND Nome IS NOT NULL AND Descricao IS NOT NULL) OR
                (Estado IN ('FALHOU','DESCARTADA') AND FinalizadaEm IS NOT NULL AND Nome IS NULL AND Descricao IS NULL))
        );
        CREATE INDEX IX_SugestoesVida_Expiracao ON ia.SugestoesVida (Estado, ExpiraEm, OperacaoId) INCLUDE (UsuarioId);
        CREATE INDEX IX_SugestoesVida_Usuario ON ia.SugestoesVida (UsuarioId, Estado);
    END;
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 104_Metas_Atendimento_Suporte.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'suporte.MetasAtendimento', N'U') IS NULL
    BEGIN
        CREATE TABLE suporte.MetasAtendimento
        (
            Versao bigint IDENTITY NOT NULL CONSTRAINT PK_MetasAtendimento PRIMARY KEY,
            CategoriaId smallint NOT NULL,
            OperadorId uniqueidentifier NOT NULL,
            VigenteEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            Ativa bit NOT NULL,
            MinutosResposta int NULL,
            MinutosResolucao int NULL,
            CONSTRAINT FK_MetasAtendimento_Categoria FOREIGN KEY (CategoriaId)
                REFERENCES suporte.Categorias (CategoriaSuporteId) ON DELETE CASCADE,
            CONSTRAINT FK_MetasAtendimento_Operador FOREIGN KEY (OperadorId) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT CK_MetasAtendimento_Prazos CHECK (
                (Ativa = 0 AND MinutosResposta IS NULL AND MinutosResolucao IS NULL) OR
                (Ativa = 1 AND MinutosResposta IS NOT NULL AND MinutosResolucao IS NOT NULL
                    AND MinutosResposta BETWEEN 1 AND 43200 AND MinutosResolucao BETWEEN MinutosResposta AND 43200))
        );
        CREATE INDEX IX_MetasAtendimento_Categoria_Vigencia ON suporte.MetasAtendimento (CategoriaId, VigenteEm DESC, Versao DESC)
            INCLUDE (Ativa, MinutosResposta, MinutosResolucao);
    END;

    EXEC(N'CREATE OR ALTER VIEW suporte.PrazosChamados AS
        SELECT c.ChamadoId, c.UsuarioSolicitanteId, c.NumeroProtocolo, c.CategoriaSuporteId AS CategoriaId,
            s.Codigo AS Status, c.DataCriacao, prazos.RespostaAte, prazos.ResolucaoAte, resposta.CriadaEm AS RespondidoEm,
            COALESCE(resolucao.ResolvidoEm, c.DataResolucao) AS ResolvidoEm
        FROM suporte.Chamados c
        JOIN suporte.StatusChamado s ON s.StatusChamadoId = c.StatusChamadoId
        OUTER APPLY (
            SELECT TOP (1) Ativa, MinutosResposta, MinutosResolucao
            FROM suporte.MetasAtendimento m WHERE m.CategoriaId = c.CategoriaSuporteId AND m.VigenteEm <= c.DataCriacao
            ORDER BY m.VigenteEm DESC, m.Versao DESC
        ) meta
        CROSS APPLY (VALUES (CASE WHEN meta.Ativa = 1 THEN DATEADD(minute, meta.MinutosResposta, c.DataCriacao) END,
            CASE WHEN meta.Ativa = 1 THEN DATEADD(minute, meta.MinutosResolucao, c.DataCriacao) END)) prazos(RespostaAte, ResolucaoAte)
        OUTER APPLY (
            SELECT MIN(m.DataCriacao) AS CriadaEm FROM suporte.MensagensChamado m
            WHERE m.ChamadoId = c.ChamadoId AND m.TipoAutor = ''SUPORTE'' AND m.NotaInterna = 0
        ) resposta
        OUTER APPLY (
            SELECT MIN(h.DataEvento) AS ResolvidoEm FROM suporte.HistoricoChamado h
            JOIN suporte.StatusChamado st ON st.StatusChamadoId = h.StatusNovoId AND st.Codigo = ''RESOLVIDO''
            WHERE h.ChamadoId = c.ChamadoId
        ) resolucao;');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 105_Incidentes_Publicos.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF OBJECT_ID(N'admin.IncidentesPublicos', N'U') IS NULL
    BEGIN
        CREATE TABLE admin.IncidentesPublicos
        (
            IncidenteId uniqueidentifier NOT NULL CONSTRAINT PK_IncidentesPublicos PRIMARY KEY,
            CriadoPor uniqueidentifier NOT NULL,
            Titulo nvarchar(160) NOT NULL,
            Impacto varchar(10) NOT NULL,
            Estado varchar(15) NOT NULL DEFAULT 'RASCUNHO',
            CriadoEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            AlteradoEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            PublicadoEm datetime2(3) NULL,
            ResolvidoEm datetime2(3) NULL,
            VersaoRegistro rowversion NOT NULL,
            CONSTRAINT FK_IncidentesPublicos_Autor FOREIGN KEY (CriadoPor) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT CK_IncidentesPublicos_Impacto CHECK (Impacto IN ('LEVE','PARCIAL','GRAVE')),
            CONSTRAINT CK_IncidentesPublicos_Estado CHECK (
                (Estado = 'RASCUNHO' AND PublicadoEm IS NULL AND ResolvidoEm IS NULL) OR
                (Estado IN ('INVESTIGANDO','IDENTIFICADO','MONITORANDO') AND PublicadoEm IS NOT NULL AND ResolvidoEm IS NULL) OR
                (Estado = 'RESOLVIDO' AND PublicadoEm IS NOT NULL AND ResolvidoEm IS NOT NULL))
        );
        CREATE INDEX IX_IncidentesPublicos_Estado ON admin.IncidentesPublicos (Estado, AlteradoEm DESC, IncidenteId);
    END;

    IF OBJECT_ID(N'admin.AtualizacoesIncidente', N'U') IS NULL
    BEGIN
        CREATE TABLE admin.AtualizacoesIncidente
        (
            AtualizacaoId bigint IDENTITY NOT NULL CONSTRAINT PK_AtualizacoesIncidente PRIMARY KEY,
            IncidenteId uniqueidentifier NOT NULL,
            OperadorId uniqueidentifier NOT NULL,
            Estado varchar(15) NOT NULL,
            Mensagem nvarchar(2000) NOT NULL,
            RegistradaEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            CONSTRAINT FK_AtualizacoesIncidente_Incidente FOREIGN KEY (IncidenteId) REFERENCES admin.IncidentesPublicos (IncidenteId) ON DELETE CASCADE,
            CONSTRAINT FK_AtualizacoesIncidente_Operador FOREIGN KEY (OperadorId) REFERENCES usuarios.Usuarios (UsuarioId),
            CONSTRAINT CK_AtualizacoesIncidente_Estado CHECK (Estado IN ('INVESTIGANDO','IDENTIFICADO','MONITORANDO','RESOLVIDO'))
        );
        CREATE INDEX IX_AtualizacoesIncidente_Incidente ON admin.AtualizacoesIncidente (IncidenteId, AtualizacaoId DESC);
    END;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 106_Etapas_Missoes_Reais.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'usuarios.MissoesReais', N'U') IS NULL
    THROW 51002, N'Aplique primeiro o script de missões reais.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'usuarios.EtapasMissao', N'U') IS NULL
    BEGIN
        CREATE TABLE usuarios.EtapasMissao
        (
            EtapaId uniqueidentifier NOT NULL CONSTRAINT PK_EtapasMissao PRIMARY KEY,
            MissaoId uniqueidentifier NOT NULL,
            Titulo nvarchar(200) NOT NULL,
            Ordem int NOT NULL,
            Prazo date NULL,
            CriadaEm datetime2(3) NOT NULL CONSTRAINT DF_EtapasMissao_Criada DEFAULT SYSUTCDATETIME(),
            ConcluidaEm datetime2(3) NULL,
            VersaoRegistro rowversion NOT NULL,
            CONSTRAINT FK_EtapasMissao_Missao FOREIGN KEY (MissaoId)
                REFERENCES usuarios.MissoesReais(MissaoId) ON DELETE CASCADE,
            CONSTRAINT CK_EtapasMissao_Titulo CHECK (LEN(TRIM(Titulo)) > 0),
            CONSTRAINT CK_EtapasMissao_Ordem CHECK (Ordem BETWEEN 0 AND 10000)
        );
        CREATE INDEX IX_EtapasMissao_Missao_Ordem ON usuarios.EtapasMissao(MissaoId, Ordem, EtapaId);
    END;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 107_Organizacao_Atendimento.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'suporte.Chamados', N'U') IS NULL
    THROW 51002, N'Aplique primeiro os scripts de suporte.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF OBJECT_ID(N'suporte.Etiquetas', N'U') IS NULL
    BEGIN
        CREATE TABLE suporte.Etiquetas
        (
            EtiquetaId uniqueidentifier NOT NULL CONSTRAINT PK_SuporteEtiquetas PRIMARY KEY,
            Nome nvarchar(80) NOT NULL CONSTRAINT UQ_SuporteEtiquetas_Nome UNIQUE,
            Descricao nvarchar(300) NULL,
            Ativa bit NOT NULL DEFAULT 1,
            VersaoRegistro rowversion NOT NULL,
            CONSTRAINT CK_SuporteEtiquetas_Nome CHECK (LEN(TRIM(Nome)) > 0)
        );
    END;
    IF OBJECT_ID(N'suporte.EtiquetasChamado', N'U') IS NULL
    BEGIN
        CREATE TABLE suporte.EtiquetasChamado
        (
            ChamadoId uniqueidentifier NOT NULL,
            EtiquetaId uniqueidentifier NOT NULL,
            VinculadaEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            CONSTRAINT PK_EtiquetasChamado PRIMARY KEY (ChamadoId, EtiquetaId),
            CONSTRAINT FK_EtiquetasChamado_Chamado FOREIGN KEY (ChamadoId)
                REFERENCES suporte.Chamados(ChamadoId) ON DELETE CASCADE,
            CONSTRAINT FK_EtiquetasChamado_Etiqueta FOREIGN KEY (EtiquetaId)
                REFERENCES suporte.Etiquetas(EtiquetaId)
        );
        CREATE INDEX IX_EtiquetasChamado_Etiqueta ON suporte.EtiquetasChamado(EtiquetaId, ChamadoId);
    END;
    IF OBJECT_ID(N'suporte.ModelosResposta', N'U') IS NULL
    BEGIN
        CREATE TABLE suporte.ModelosResposta
        (
            ModeloId uniqueidentifier NOT NULL CONSTRAINT PK_ModelosResposta PRIMARY KEY,
            Titulo nvarchar(100) NOT NULL CONSTRAINT UQ_ModelosResposta_Titulo UNIQUE,
            Texto nvarchar(4000) NOT NULL,
            Ativo bit NOT NULL DEFAULT 1,
            VersaoRegistro rowversion NOT NULL,
            CONSTRAINT CK_ModelosResposta_Texto CHECK (LEN(TRIM(Titulo)) > 0 AND LEN(TRIM(Texto)) > 0)
        );
    END;
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 108_Revisoes_Bifurcacoes.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'vidas.Bifurcacoes', N'U') IS NULL OR OBJECT_ID(N'vidas.AlternativasBifurcacao', N'U') IS NULL
    THROW 51002, N'Aplique primeiro o script de bifurcações e missões reais.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF COL_LENGTH(N'vidas.Bifurcacoes', N'VersaoRegistro') IS NULL
        ALTER TABLE vidas.Bifurcacoes ADD VersaoRegistro rowversion;
    IF COL_LENGTH(N'vidas.AlternativasBifurcacao', N'VersaoRegistro') IS NULL
        ALTER TABLE vidas.AlternativasBifurcacao ADD VersaoRegistro rowversion;

    IF OBJECT_ID(N'vidas.RevisoesBifurcacao', N'U') IS NULL
    BEGIN
        CREATE TABLE vidas.RevisoesBifurcacao
        (
            RevisaoId bigint IDENTITY NOT NULL CONSTRAINT PK_RevisoesBifurcacao PRIMARY KEY,
            BifurcacaoId uniqueidentifier NOT NULL,
            Titulo nvarchar(200) NOT NULL,
            Decisao nvarchar(4000) NOT NULL,
            AlteradaEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            CONSTRAINT FK_RevisoesBifurcacao_Bifurcacao FOREIGN KEY (BifurcacaoId)
                REFERENCES vidas.Bifurcacoes(BifurcacaoId) ON DELETE CASCADE
        );
        CREATE INDEX IX_RevisoesBifurcacao_Historico ON vidas.RevisoesBifurcacao(BifurcacaoId, RevisaoId DESC);
    END;
    IF OBJECT_ID(N'vidas.RevisoesAlternativa', N'U') IS NULL
    BEGIN
        CREATE TABLE vidas.RevisoesAlternativa
        (
            RevisaoId bigint IDENTITY NOT NULL CONSTRAINT PK_RevisoesAlternativa PRIMARY KEY,
            AlternativaId uniqueidentifier NOT NULL,
            Titulo nvarchar(200) NOT NULL,
            Consequencia nvarchar(4000) NOT NULL,
            Classificacao tinyint NOT NULL,
            AlteradaEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            CONSTRAINT FK_RevisoesAlternativa_Alternativa FOREIGN KEY (AlternativaId)
                REFERENCES vidas.AlternativasBifurcacao(AlternativaId) ON DELETE CASCADE
        );
        CREATE INDEX IX_RevisoesAlternativa_Historico ON vidas.RevisoesAlternativa(AlternativaId, RevisaoId DESC);
    END;
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 109_Componentes_Status.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
IF OBJECT_ID(N'admin.IncidentesPublicos', N'U') IS NULL
    THROW 51002, N'Aplique primeiro o script de incidentes públicos.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF OBJECT_ID(N'admin.ComponentesStatus', N'U') IS NULL
    BEGIN
        CREATE TABLE admin.ComponentesStatus
        (
            ComponenteId uniqueidentifier NOT NULL CONSTRAINT PK_ComponentesStatus PRIMARY KEY,
            Slug varchar(80) NOT NULL CONSTRAINT UQ_ComponentesStatus_Slug UNIQUE,
            Nome nvarchar(120) NOT NULL,
            Descricao nvarchar(300) NULL,
            Ordem int NOT NULL CONSTRAINT CK_ComponentesStatus_Ordem CHECK (Ordem BETWEEN 0 AND 10000),
            Ativo bit NOT NULL DEFAULT 1,
            VersaoRegistro rowversion NOT NULL,
            CONSTRAINT CK_ComponentesStatus_Nome CHECK (LEN(TRIM(Nome)) > 0)
        );
    END;
    IF OBJECT_ID(N'admin.ComponentesIncidente', N'U') IS NULL
    BEGIN
        CREATE TABLE admin.ComponentesIncidente
        (
            IncidenteId uniqueidentifier NOT NULL,
            ComponenteId uniqueidentifier NOT NULL,
            CONSTRAINT PK_ComponentesIncidente PRIMARY KEY (IncidenteId, ComponenteId),
            CONSTRAINT FK_ComponentesIncidente_Incidente FOREIGN KEY (IncidenteId)
                REFERENCES admin.IncidentesPublicos(IncidenteId) ON DELETE CASCADE,
            CONSTRAINT FK_ComponentesIncidente_Componente FOREIGN KEY (ComponenteId)
                REFERENCES admin.ComponentesStatus(ComponenteId)
        );
        CREATE INDEX IX_ComponentesIncidente_Componente ON admin.ComponentesIncidente(ComponenteId, IncidenteId);
    END;
    EXEC(N'CREATE OR ALTER VIEW admin.EstadoPublicoComponentes AS
        SELECT c.ComponenteId, c.Slug, c.Nome, c.Descricao, c.Ordem,
            COALESCE(MAX(CASE i.Impacto WHEN ''GRAVE'' THEN 3 WHEN ''PARCIAL'' THEN 2 WHEN ''LEVE'' THEN 1 END), 0) AS ImpactoAtual
        FROM admin.ComponentesStatus c
        LEFT JOIN admin.ComponentesIncidente v ON v.ComponenteId = c.ComponenteId
        LEFT JOIN admin.IncidentesPublicos i ON i.IncidenteId = v.IncidenteId
            AND i.PublicadoEm IS NOT NULL AND i.ResolvidoEm IS NULL
        WHERE c.Ativo = 1
        GROUP BY c.ComponenteId, c.Slug, c.Nome, c.Descricao, c.Ordem;');
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 110_Avatares_Privados.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF NOT EXISTS (SELECT 1 FROM ia.Funcoes WITH (UPDLOCK,HOLDLOCK) WHERE Codigo = N'AVATAR')
        INSERT ia.Funcoes (Codigo, Nome, Descricao)
        VALUES (N'AVATAR', N'Avatar privado', N'Geração de avatar a partir da foto do titular com autorização explícita.');

    INSERT ia.Modelos (ProvedorId, CodigoModelo, NomeExibicao, SuportaTexto, SuportaImagem)
    SELECT p.ProvedorId, N'gpt-image-1', N'GPT Image 1', 0, 1
    FROM ia.Provedores p WHERE p.Codigo = N'OPENAI'
        AND NOT EXISTS (SELECT 1 FROM ia.Modelos m WITH (UPDLOCK,HOLDLOCK)
            WHERE m.ProvedorId = p.ProvedorId AND m.CodigoModelo = N'gpt-image-1');

    IF OBJECT_ID(N'ia.AvataresPrivados', N'U') IS NULL
    BEGIN
        CREATE TABLE ia.AvataresPrivados
        (
            OperacaoId uniqueidentifier NOT NULL CONSTRAINT PK_AvataresPrivados PRIMARY KEY,
            UsuarioId uniqueidentifier NOT NULL,
            VidaId uniqueidentifier NOT NULL,
            Estilo varchar(16) NOT NULL,
            ConsentidoEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            Estado varchar(14) NOT NULL,
            Imagem varbinary(max) NULL,
            ExpiraEm datetime2(3) NOT NULL,
            CONSTRAINT FK_AvataresPrivados_Usuario FOREIGN KEY (UsuarioId) REFERENCES usuarios.Usuarios(UsuarioId) ON DELETE CASCADE,
            CONSTRAINT CK_AvataresPrivados_Estilo CHECK (Estilo IN ('ILUSTRACAO','AQUARELA','QUADRINHOS')),
            CONSTRAINT CK_AvataresPrivados_Estado CHECK (
                (Estado = 'DISPONIVEL' AND Imagem IS NOT NULL AND DATALENGTH(Imagem) BETWEEN 45 AND 2097152)
                OR (Estado IN ('PROCESSANDO','FALHOU','DESCARTADO') AND Imagem IS NULL))
        );
        CREATE INDEX IX_AvataresPrivados_Expiracao ON ia.AvataresPrivados(Estado, ExpiraEm) INCLUDE (UsuarioId, VidaId);
        CREATE UNIQUE INDEX UX_AvataresPrivados_Processando ON ia.AvataresPrivados(UsuarioId) WHERE Estado = 'PROCESSANDO';
        CREATE INDEX IX_AvataresPrivados_Titular ON ia.AvataresPrivados(UsuarioId, VidaId, ExpiraEm) INCLUDE (Estado);
    END;
    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'ia.AvataresPrivados')
        AND name = N'IX_AvataresPrivados_Consentimento')
        CREATE INDEX IX_AvataresPrivados_Consentimento ON ia.AvataresPrivados(UsuarioId, ConsentidoEm DESC, OperacaoId)
            INCLUDE (VidaId, Estilo, Estado, ExpiraEm);
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 111_Selecao_Adicionais_Renovacao.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF OBJECT_ID(N'assinaturas.SelecaoAdicionaisRenovacao', N'U') IS NULL
    BEGIN
        CREATE TABLE assinaturas.SelecaoAdicionaisRenovacao
        (
            AssinaturaId uniqueidentifier NOT NULL CONSTRAINT PK_SelecaoAdicionaisRenovacao PRIMARY KEY,
            Vagas int NOT NULL,
            PacoteEspacoId int NULL,
            AlteradaEm datetime2(3) NOT NULL CONSTRAINT DF_SelecaoAdicionaisRenovacao_Alterada DEFAULT SYSUTCDATETIME(),
            Versao rowversion NOT NULL,
            CONSTRAINT FK_SelecaoAdicionaisRenovacao_Assinatura FOREIGN KEY (AssinaturaId)
                REFERENCES assinaturas.Assinaturas(AssinaturaId) ON DELETE CASCADE,
            CONSTRAINT FK_SelecaoAdicionaisRenovacao_Pacote FOREIGN KEY (PacoteEspacoId)
                REFERENCES armazenamento.PacotesEspaco(PacoteEspacoId),
            CONSTRAINT CK_SelecaoAdicionaisRenovacao_Vagas CHECK (Vagas BETWEEN 0 AND 50)
        );
    END;
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 112_Adicionais_Pagos_Renovacao.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
BEGIN TRY
    BEGIN TRANSACTION;
    IF OBJECT_ID(N'assinaturas.AdicionaisPagosRenovacao', N'U') IS NULL
    BEGIN
        CREATE TABLE assinaturas.AdicionaisPagosRenovacao
        (
            TransacaoId uniqueidentifier NOT NULL CONSTRAINT PK_AdicionaisPagosRenovacao PRIMARY KEY,
            Vagas int NOT NULL,
            PacoteEspacoId int NULL,
            EspacoBytes bigint NOT NULL,
            ValorPlano decimal(12,2) NOT NULL,
            ValorVagas decimal(12,2) NOT NULL,
            ValorEspaco decimal(12,2) NOT NULL,
            VersaoSelecao binary(8) NOT NULL,
            CapacidadeReajustada bit NOT NULL DEFAULT 0,
            CONSTRAINT FK_AdicionaisPagosRenovacao_Transacao FOREIGN KEY (TransacaoId)
                REFERENCES pagamentos.Transacoes(TransacaoId) ON DELETE CASCADE,
            CONSTRAINT FK_AdicionaisPagosRenovacao_Pacote FOREIGN KEY (PacoteEspacoId)
                REFERENCES armazenamento.PacotesEspaco(PacoteEspacoId),
            CONSTRAINT CK_AdicionaisPagosRenovacao_Cobranca CHECK (Vagas BETWEEN 0 AND 50 AND EspacoBytes >= 0
                AND ValorPlano >= 0 AND ValorVagas >= 0 AND ValorEspaco >= 0
                AND ((Vagas = 0 AND ValorVagas = 0) OR (Vagas > 0 AND ValorVagas > 0))
                AND ((PacoteEspacoId IS NULL AND EspacoBytes = 0 AND ValorEspaco = 0)
                    OR (PacoteEspacoId IS NOT NULL AND EspacoBytes > 0 AND ValorEspaco > 0))
                AND (Vagas > 0 OR PacoteEspacoId IS NOT NULL))
        );
    END;
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 113_Catalogo_Lojas.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF OBJECT_ID(N'assinaturas.ProdutosLojas', N'U') IS NULL
    BEGIN
        CREATE TABLE assinaturas.ProdutosLojas
        (
            ProdutoLojaId uniqueidentifier NOT NULL CONSTRAINT PK_ProdutosLojas PRIMARY KEY,
            Loja varchar(16) NOT NULL,
            Aplicativo varchar(160) COLLATE Latin1_General_100_BIN2 NOT NULL,
            Produto varchar(160) COLLATE Latin1_General_100_BIN2 NOT NULL,
            PlanoBase varchar(64) COLLATE Latin1_General_100_BIN2 NOT NULL,
            PlanoId uniqueidentifier NOT NULL,
            Ativo bit NOT NULL,
            AlteradoEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            Versao rowversion NOT NULL,
            CONSTRAINT UQ_ProdutosLojas_Codigo UNIQUE (Loja, Aplicativo, Produto, PlanoBase),
            CONSTRAINT FK_ProdutosLojas_Plano FOREIGN KEY (PlanoId) REFERENCES assinaturas.Planos(PlanoId),
            CONSTRAINT CK_ProdutosLojas_Identidade CHECK (LEN(Aplicativo) > 0 AND LEN(Produto) > 0 AND
                ((Loja = 'GOOGLE_PLAY' AND LEN(PlanoBase) > 0) OR (Loja = 'APP_STORE' AND PlanoBase = '')))
        );
        CREATE INDEX IX_ProdutosLojas_Consulta ON assinaturas.ProdutosLojas (Loja, Aplicativo, Ativo, Produto, PlanoBase);
    END;
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 114_Assinaturas_App_Store.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF OBJECT_ID(N'assinaturas.VinculosAppStore', N'U') IS NULL
    BEGIN
        CREATE TABLE assinaturas.VinculosAppStore
        (
            ReferenciaOriginal binary(32) NOT NULL CONSTRAINT PK_VinculosAppStore PRIMARY KEY,
            AssinaturaId uniqueidentifier NOT NULL CONSTRAINT UQ_VinculosAppStore_Assinatura UNIQUE,
            Ambiente varchar(10) NOT NULL,
            CONSTRAINT CK_VinculosAppStore_Ambiente CHECK (Ambiente IN ('Sandbox','Production')),
            CONSTRAINT FK_VinculosAppStore_Assinatura FOREIGN KEY (AssinaturaId)
                REFERENCES assinaturas.Assinaturas(AssinaturaId)
        );
    END;
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 115_Pagamentos_Simulados.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
BEGIN TRY
    BEGIN TRANSACTION;
    IF NOT EXISTS (SELECT 1 FROM pagamentos.Provedores WITH (UPDLOCK,HOLDLOCK) WHERE Codigo = 'FAKE' AND Ambiente = 'TESTE')
        INSERT pagamentos.Provedores (Codigo, Nome, Ambiente, Ativo, DisponivelParaNovasTransacoes)
        VALUES ('FAKE', N'Simulador de pagamentos ParallelMe', 'TESTE', 1, 1);
    IF OBJECT_ID(N'pagamentos.ReferenciasSimuladas', N'SO') IS NULL
        CREATE SEQUENCE pagamentos.ReferenciasSimuladas AS bigint START WITH 1 INCREMENT BY 1;
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 116_Colecoes_Privadas_Vida.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
BEGIN TRY
    BEGIN TRANSACTION;
    IF OBJECT_ID(N'vidas.ColecoesPrivadas', N'U') IS NULL
    BEGIN
        CREATE TABLE vidas.ColecoesPrivadas
        (
            ColecaoId uniqueidentifier NOT NULL CONSTRAINT PK_ColecoesPrivadas PRIMARY KEY,
            VidaId uniqueidentifier NOT NULL,
            UsuarioId uniqueidentifier NOT NULL,
            Nome nvarchar(120) NOT NULL,
            Descricao nvarchar(500) NULL,
            AlteradaEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            Versao rowversion NOT NULL,
            CONSTRAINT UQ_ColecoesPrivadas_Nome UNIQUE (UsuarioId, VidaId, Nome),
            CONSTRAINT FK_ColecoesPrivadas_Vida FOREIGN KEY (VidaId) REFERENCES vidas.Vidas(VidaId) ON DELETE CASCADE,
            CONSTRAINT FK_ColecoesPrivadas_Usuario FOREIGN KEY (UsuarioId) REFERENCES usuarios.Usuarios(UsuarioId) ON DELETE CASCADE,
            CONSTRAINT CK_ColecoesPrivadas_Nome CHECK (LEN(TRIM(Nome)) > 0)
        );
    END;
    IF OBJECT_ID(N'vidas.ItensColecaoPrivada', N'U') IS NULL
    BEGIN
        CREATE TABLE vidas.ItensColecaoPrivada
        (
            ColecaoId uniqueidentifier NOT NULL,
            Tipo varchar(8) NOT NULL,
            ConteudoId uniqueidentifier NOT NULL,
            Ordem int NOT NULL,
            AdicionadoEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            CONSTRAINT PK_ItensColecaoPrivada PRIMARY KEY (ColecaoId, Tipo, ConteudoId),
            CONSTRAINT FK_ItensColecaoPrivada_Colecao FOREIGN KEY (ColecaoId) REFERENCES vidas.ColecoesPrivadas(ColecaoId) ON DELETE CASCADE,
            CONSTRAINT CK_ItensColecaoPrivada_Tipo CHECK (Tipo IN ('historia','memoria')),
            CONSTRAINT CK_ItensColecaoPrivada_Ordem CHECK (Ordem BETWEEN 0 AND 10000)
        );
    END;
    EXEC(N'CREATE OR ALTER VIEW vidas.ConteudosColecionaveis AS
        SELECT VidaId, HistoriaId AS ConteudoId, ''historia'' AS Tipo, Titulo, Visibilidade, CriadoPorUsuarioId
        FROM vidas.Historias WHERE StatusHistoria = 1
        UNION ALL
        SELECT VidaId, MemoriaId, ''memoria'', Titulo, Visibilidade, CriadoPorUsuarioId
        FROM memorias.Memorias WHERE StatusMemoria = 1;');
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 117_Categorias_Central_Ajuda.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
BEGIN TRY
    BEGIN TRANSACTION;
    IF COL_LENGTH(N'suporte.Categorias', N'VersaoRegistro') IS NULL
        ALTER TABLE suporte.Categorias ADD VersaoRegistro rowversion;
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 118_Prioridade_Acompanhamento_Suporte.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev',N'ParallelMe_Test',N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
BEGIN TRY
    BEGIN TRANSACTION;
    IF OBJECT_ID(N'suporte.HistoricoPrioridades', N'U') IS NULL
    BEGIN
        CREATE TABLE suporte.HistoricoPrioridades
        (
            Versao bigint IDENTITY NOT NULL CONSTRAINT PK_HistoricoPrioridades PRIMARY KEY,
            ChamadoId uniqueidentifier NOT NULL,
            OperadorId uniqueidentifier NOT NULL,
            Anterior varchar(15) NOT NULL,
            Nova varchar(15) NOT NULL,
            Motivo nvarchar(500) NOT NULL,
            AlteradaEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            CONSTRAINT FK_HistoricoPrioridades_Chamado FOREIGN KEY (ChamadoId) REFERENCES suporte.Chamados(ChamadoId) ON DELETE CASCADE,
            CONSTRAINT FK_HistoricoPrioridades_Operador FOREIGN KEY (OperadorId) REFERENCES usuarios.Usuarios(UsuarioId),
            CONSTRAINT CK_HistoricoPrioridades_Mudanca CHECK (Anterior IN ('BAIXA','NORMAL','ALTA','CRITICA')
                AND Nova IN ('BAIXA','NORMAL','ALTA','CRITICA') AND Anterior <> Nova AND LEN(TRIM(Motivo)) > 0)
        );
        CREATE INDEX IX_HistoricoPrioridades_Chamado ON suporte.HistoricoPrioridades(ChamadoId, Versao DESC);
    END;
    IF OBJECT_ID(N'suporte.ChamadosAcompanhados', N'U') IS NULL
    BEGIN
        CREATE TABLE suporte.ChamadosAcompanhados
        (
            OperadorId uniqueidentifier NOT NULL,
            ChamadoId uniqueidentifier NOT NULL,
            SeguidoEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            CONSTRAINT PK_ChamadosAcompanhados PRIMARY KEY (OperadorId, ChamadoId),
            CONSTRAINT FK_ChamadosAcompanhados_Operador FOREIGN KEY (OperadorId) REFERENCES usuarios.Usuarios(UsuarioId) ON DELETE CASCADE,
            CONSTRAINT FK_ChamadosAcompanhados_Chamado FOREIGN KEY (ChamadoId) REFERENCES suporte.Chamados(ChamadoId) ON DELETE CASCADE
        );
    END;
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 119_Linha_Tempo_Vida.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev',N'ParallelMe_Test',N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
BEGIN TRY
    BEGIN TRANSACTION;
    IF OBJECT_ID(N'vidas.MarcosPessoais', N'U') IS NULL
    BEGIN
        CREATE TABLE vidas.MarcosPessoais
        (
            MarcoId uniqueidentifier NOT NULL CONSTRAINT PK_MarcosPessoais PRIMARY KEY,
            VidaId uniqueidentifier NOT NULL,
            UsuarioId uniqueidentifier NOT NULL,
            Titulo nvarchar(200) NOT NULL,
            Descricao nvarchar(2000) NULL,
            DataMarco date NOT NULL,
            AlteradoEm datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
            Versao rowversion NOT NULL,
            CONSTRAINT FK_MarcosPessoais_Vida FOREIGN KEY (VidaId) REFERENCES vidas.Vidas(VidaId) ON DELETE CASCADE,
            CONSTRAINT FK_MarcosPessoais_Usuario FOREIGN KEY (UsuarioId) REFERENCES usuarios.Usuarios(UsuarioId) ON DELETE CASCADE,
            CONSTRAINT CK_MarcosPessoais_Titulo CHECK (LEN(TRIM(Titulo)) > 0)
        );
        CREATE INDEX IX_MarcosPessoais_Calendario ON vidas.MarcosPessoais(UsuarioId, VidaId, DataMarco, MarcoId);
    END;
    EXEC(N'CREATE OR ALTER VIEW vidas.ItensLinhaTempo AS
        SELECT h.VidaId, h.HistoriaId AS ItemId, ''historia'' AS Tipo, h.Titulo,
            COALESCE(h.DataAcontecimento, CONVERT(date, h.DataCriacao)) AS Dia,
            h.CriadoPorUsuarioId AS UsuarioId, h.Visibilidade
        FROM vidas.Historias h WHERE h.StatusHistoria = 1
        UNION ALL
        SELECT m.VidaId, m.MemoriaId, ''memoria'', m.Titulo, CONVERT(date, m.DataCriacao), m.CriadoPorUsuarioId, m.Visibilidade
        FROM memorias.Memorias m WHERE m.StatusMemoria = 1
        UNION ALL
        SELECT p.VidaId, p.MarcoId, ''marco'', p.Titulo, p.DataMarco, p.UsuarioId, CONVERT(tinyint, 2)
        FROM vidas.MarcosPessoais p;');
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 120_Lixeira_Historias_Memorias.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev',N'ParallelMe_Test',N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
BEGIN TRY
    BEGIN TRANSACTION;
    EXEC(N'CREATE OR ALTER VIEW vidas.ConteudosLixeira AS
        SELECT VidaId, CriadoPorUsuarioId AS UsuarioId, HistoriaId AS ConteudoId, ''historia'' AS Tipo,
            Titulo, DataExclusao, ExclusaoDefinitivaPrevistaEm AS RecuperavelAte, VersaoRegistro
        FROM vidas.Historias
        WHERE StatusHistoria = 2 AND DataExclusao IS NOT NULL AND ExclusaoDefinitivaPrevistaEm IS NOT NULL
        UNION ALL
        SELECT VidaId, CriadoPorUsuarioId, MemoriaId, ''memoria'', Titulo, DataExclusao,
            ExclusaoDefinitivaPrevistaEm, VersaoRegistro
        FROM memorias.Memorias
        WHERE StatusMemoria = 2 AND DataExclusao IS NOT NULL AND ExclusaoDefinitivaPrevistaEm IS NOT NULL;');
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 121_Lembretes_Missoes.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev',N'ParallelMe_Test',N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;
BEGIN TRY
    BEGIN TRANSACTION;
    IF OBJECT_ID(N'usuarios.LembretesMissoes', N'U') IS NULL
    BEGIN
        CREATE TABLE usuarios.LembretesMissoes
        (
            LembreteId uniqueidentifier NOT NULL CONSTRAINT PK_LembretesMissoes PRIMARY KEY,
            MissaoId uniqueidentifier NOT NULL,
            AgendadoEm datetime2(3) NOT NULL,
            Situacao varchar(12) NOT NULL DEFAULT 'PENDENTE',
            FinalizadoEm datetime2(3) NULL,
            Versao rowversion NOT NULL,
            CONSTRAINT FK_LembretesMissoes_Missao FOREIGN KEY (MissaoId) REFERENCES usuarios.MissoesReais(MissaoId) ON DELETE CASCADE,
            CONSTRAINT CK_LembretesMissoes_Situacao CHECK (
                (Situacao = 'PENDENTE' AND FinalizadoEm IS NULL)
                OR (Situacao IN ('ENTREGUE','CANCELADO','IGNORADO') AND FinalizadoEm IS NOT NULL))
        );
        CREATE INDEX IX_LembretesMissoes_Despacho ON usuarios.LembretesMissoes(Situacao, AgendadoEm, LembreteId) INCLUDE (MissaoId);
        CREATE INDEX IX_LembretesMissoes_Missao ON usuarios.LembretesMissoes(MissaoId, AgendadoEm, LembreteId);
    END;
    IF NOT EXISTS (SELECT 1 FROM notificacoes.Categorias WHERE Codigo = 'MISSOES')
        INSERT notificacoes.Categorias (Codigo, Nome, OrdemExibicao) VALUES ('MISSOES', N'Missões reais', 100);
    IF NOT EXISTS (SELECT 1 FROM notificacoes.Tipos WHERE Codigo = 'LEMBRETE_MISSAO')
        INSERT notificacoes.Tipos (CategoriaNotificacaoId, Codigo, Nome, PrioridadePadrao)
        SELECT CategoriaNotificacaoId, 'LEMBRETE_MISSAO', N'Lembrete de missão', 'NORMAL'
        FROM notificacoes.Categorias WHERE Codigo = 'MISSOES';
    INSERT notificacoes.ConfiguracoesEventos (TipoNotificacaoId, CanalNotificacaoId, Habilitado, Obrigatorio)
    SELECT t.TipoNotificacaoId, c.CanalNotificacaoId, 1, 0
    FROM notificacoes.Tipos t CROSS JOIN notificacoes.Canais c
    WHERE t.Codigo = 'LEMBRETE_MISSAO' AND c.Codigo = 'APP'
        AND NOT EXISTS (SELECT 1 FROM notificacoes.ConfiguracoesEventos e
            WHERE e.TipoNotificacaoId = t.TipoNotificacaoId AND e.CanalNotificacaoId = c.CanalNotificacaoId);
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 125_Origens_Alternativas_Realidades.sql';
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF OBJECT_ID(N'vidas.OrigensAlternativa', N'U') IS NULL
        CREATE TABLE vidas.OrigensAlternativa (
            VidaId uniqueidentifier NOT NULL CONSTRAINT PK_OrigensAlternativa PRIMARY KEY,
            VidaOrigemId uniqueidentifier NOT NULL,
            AlternativaId uniqueidentifier NOT NULL,
            OperacaoId uniqueidentifier NOT NULL CONSTRAINT UQ_OrigensAlternativa_Operacao UNIQUE,
            CONSTRAINT FK_OrigensAlternativa_Vida FOREIGN KEY (VidaId)
                REFERENCES vidas.Vidas(VidaId) ON DELETE CASCADE,
            CONSTRAINT CK_OrigensAlternativa_Vidas CHECK (VidaOrigemId <> VidaId)
        );
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Aplicando 126_Anexos_Privados_Conversas.sql';
GO

SET XACT_ABORT ON;
IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test', N'ParallelMe')
    THROW 51000, N'Selecione um banco do ParallelMe.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, N'Execute fora de uma transação existente.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF OBJECT_ID(N'ia.AnexosMensagem', N'U') IS NULL
        CREATE TABLE ia.AnexosMensagem (
            MensagemId uniqueidentifier NOT NULL CONSTRAINT PK_AnexosMensagem PRIMARY KEY,
            ArquivoId uniqueidentifier NOT NULL CONSTRAINT UQ_AnexosMensagem_Arquivo UNIQUE,
            CONSTRAINT FK_AnexosMensagem_Mensagem FOREIGN KEY (MensagemId)
                REFERENCES ia.Mensagens(MensagemId) ON DELETE CASCADE,
            CONSTRAINT FK_AnexosMensagem_Arquivo FOREIGN KEY (ArquivoId)
                REFERENCES armazenamento.Arquivos(ArquivoId)
        );
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

PRINT N'Migrações concluídas. Verificando o esquema para a API.';
GO

-- Diagnóstico de homologação. Executar conectado como a conta SQL usada pela API.
-- As verificações abaixo correspondem ao endpoint /health/ready.
SET NOCOUNT ON;

IF DB_NAME() NOT IN (N'ParallelMe_Dev', N'ParallelMe_Test')
    THROW 51000, N'Selecione o banco de homologação do ParallelMe.', 1;

DECLARE @Requisitos TABLE (
    Objeto sysname NOT NULL,
    TipoObjeto nvarchar(2) NULL,
    Coluna sysname NULL
);

INSERT INTO @Requisitos (Objeto, TipoObjeto, Coluna)
VALUES
    (N'pagamentos.Transacoes', NULL, N'AlteracaoPlanoId'),
    (N'assinaturas.AlteracoesAgendadas', NULL, N'CanalWeb'),
    (N'vidas.ExpurgosVida', N'U', NULL),
    (N'vidas.ExpurgosVidaObjetos', N'U', NULL),
    (N'armazenamento.ComprasEspacoWeb', N'U', NULL),
    (N'assinaturas.ComprasVagasWeb', N'U', NULL),
    (N'pagamentos.SituacaoConciliacoesAdicionais', N'V', NULL),
    (N'suporte.FilaAtendimento', N'V', NULL),
    (N'suporte.AvaliacoesChamado', N'U', NULL),
    (N'vidas.ComentariosConteudo', N'U', NULL),
    (N'vidas.ModeracaoComentariosConteudo', N'U', NULL),
    (N'ia.ConversaCompartilhamentos', NULL, N'VersaoPublico'),
    (N'ia.ConversaCompartilhamentosRecebidosArquivados', N'U', NULL),
    (N'ia.HistoricoPublicoCompartilhamento', N'U', NULL),
    (N'notificacoes.PreferenciasCanal', N'IF', NULL),
    (N'notificacoes.HistoricoPreferenciasUsuario', N'U', NULL),
    (N'vidas.CapasVida', N'U', NULL),
    (N'vidas.MembrosChatVidaAtuais', N'V', NULL),
    (N'vidas.MensagensChatVida', N'U', NULL),
    (N'assinaturas.UpgradesWeb', N'U', NULL),
    (N'ia.SugestoesVida', N'U', NULL),
    (N'ia.PersonalidadeEfetiva', N'IF', NULL),
    (N'ia.ConfiguracoesPersonalidade', NULL, N'EstiloPersonalizado'),
    (N'ia.ConfiguracoesPersonalidadeEscopo', NULL, N'EstiloPersonalizado'),
    (N'suporte.PrazosChamados', N'V', NULL),
    (N'admin.IncidentesPublicos', N'U', NULL),
    (N'admin.AtualizacoesIncidente', N'U', NULL),
    (N'usuarios.EtapasMissao', N'U', NULL),
    (N'suporte.Etiquetas', N'U', NULL),
    (N'suporte.EtiquetasChamado', N'U', NULL),
    (N'suporte.ModelosResposta', N'U', NULL),
    (N'vidas.RevisoesBifurcacao', N'U', NULL),
    (N'vidas.RevisoesAlternativa', N'U', NULL),
    (N'admin.EstadoPublicoComponentes', N'V', NULL),
    (N'ia.AvataresPrivados', N'U', NULL),
    (N'assinaturas.SelecaoAdicionaisRenovacao', N'U', NULL),
    (N'assinaturas.AdicionaisPagosRenovacao', N'U', NULL),
    (N'assinaturas.ProdutosLojas', N'U', NULL),
    (N'assinaturas.VinculosAppStore', N'U', NULL),
    (N'pagamentos.ReferenciasSimuladas', N'SO', NULL),
    (N'vidas.ConteudosColecionaveis', N'V', NULL),
    (N'suporte.Categorias', NULL, N'VersaoRegistro'),
    (N'suporte.HistoricoPrioridades', N'U', NULL),
    (N'suporte.ChamadosAcompanhados', N'U', NULL),
    (N'vidas.ItensLinhaTempo', N'V', NULL),
    (N'vidas.ConteudosLixeira', N'V', NULL),
    (N'usuarios.LembretesMissoes', N'U', NULL),
    (N'vidas.OrigensAlternativa', N'U', NULL),
    (N'ia.AnexosMensagem', N'U', NULL);

SELECT r.Objeto, r.TipoObjeto, r.Coluna
FROM @Requisitos AS r
WHERE (r.Coluna IS NULL AND OBJECT_ID(r.Objeto, r.TipoObjeto) IS NULL)
   OR (r.Coluna IS NOT NULL AND COL_LENGTH(r.Objeto, r.Coluna) IS NULL)
ORDER BY r.Objeto, r.Coluna;

IF @@ROWCOUNT <> 0
    THROW 51001, N'Objetos ou colunas ausentes ou sem visibilidade para a conta da API.', 1;

PRINT N'Os requisitos do endpoint de prontidão estão disponíveis.';
GO
