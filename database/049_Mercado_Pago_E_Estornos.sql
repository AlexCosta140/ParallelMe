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
