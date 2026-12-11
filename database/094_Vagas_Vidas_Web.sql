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
