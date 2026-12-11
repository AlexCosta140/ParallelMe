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
