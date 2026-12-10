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

    EXEC(N'CREATE OR ALTER PROCEDURE ia.usp_ReservarCreditos
    @OperacaoId             UNIQUEIDENTIFIER,
    @UsuarioId              UNIQUEIDENTIFIER,
    @CicloCreditoId         UNIQUEIDENTIFIER,
    @FuncaoId               UNIQUEIDENTIFIER,
    @ModeloId               UNIQUEIDENTIFIER,
    @VersaoConfiguracao     INT,
    @CreditosReservados     BIGINT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF @OperacaoId IS NULL OR @UsuarioId IS NULL OR @CicloCreditoId IS NULL
       OR @FuncaoId IS NULL OR @ModeloId IS NULL
       OR @VersaoConfiguracao <= 0 OR @CreditosReservados <= 0
        THROW 50010, ''Parametros invalidos para reserva de creditos.'', 1;

    DECLARE @Mensais BIGINT = 0,
            @Adicionais BIGINT = 0,
            @DebitoMensal BIGINT = 0,
            @DebitoAdicional BIGINT = 0,
            @SaldoMensalApos BIGINT = NULL,
            @SaldoAdicionalApos BIGINT = NULL,
            @ConsumoId BIGINT;

    BEGIN TRY
        BEGIN TRANSACTION;

        IF EXISTS (SELECT 1 FROM ia.Consumo WITH (UPDLOCK, HOLDLOCK)
                   WHERE OperacaoId = @OperacaoId)
            THROW 50011, ''Esta OperacaoId ja foi registrada.'', 1;

        SELECT @Mensais = CreditosRestantes
        FROM ia.CiclosCreditos WITH (UPDLOCK, HOLDLOCK)
        WHERE CicloCreditoId = @CicloCreditoId
          AND UsuarioId = @UsuarioId
          AND StatusCiclo = ''ATIVO''
          AND SYSUTCDATETIME() >= DataInicio
          AND SYSUTCDATETIME() < DataFim;

        IF @@ROWCOUNT = 0
            THROW 50012, ''Ciclo de creditos inexistente, inativo ou fora da vigencia.'', 1;

        SELECT @Adicionais = CreditosDisponiveis
        FROM ia.SaldosCreditosAdicionais WITH (UPDLOCK, HOLDLOCK)
        WHERE UsuarioId = @UsuarioId;

        IF @@ROWCOUNT = 0
            SET @Adicionais = 0;

        IF @Adicionais < 0
            THROW 50015, ''Saldo adicional em debito.'', 1;

        IF @Mensais < @CreditosReservados AND @Adicionais < (@CreditosReservados - @Mensais)
            THROW 50013, ''Saldo de creditos insuficiente.'', 1;

        SET @DebitoMensal =
            CASE WHEN @Mensais >= @CreditosReservados
                 THEN @CreditosReservados ELSE @Mensais END;
        SET @DebitoAdicional = @CreditosReservados - @DebitoMensal;

        IF @DebitoMensal > 0
        BEGIN
            UPDATE ia.CiclosCreditos
            SET CreditosRestantes = CreditosRestantes - @DebitoMensal
            WHERE CicloCreditoId = @CicloCreditoId;

            SET @SaldoMensalApos = @Mensais - @DebitoMensal;
        END;

        IF @DebitoAdicional > 0
        BEGIN
            IF NOT EXISTS (SELECT 1 FROM ia.SaldosCreditosAdicionais
                           WHERE UsuarioId = @UsuarioId)
                THROW 50014, ''Saldo adicional insuficiente.'', 1;

            UPDATE ia.SaldosCreditosAdicionais
            SET CreditosDisponiveis = CreditosDisponiveis - @DebitoAdicional,
                DataAlteracao = SYSUTCDATETIME()
            WHERE UsuarioId = @UsuarioId
              AND CreditosDisponiveis >= @DebitoAdicional;

            IF @@ROWCOUNT = 0
                THROW 50014, ''Saldo adicional insuficiente.'', 1;

            SET @SaldoAdicionalApos = @Adicionais - @DebitoAdicional;
        END;

        INSERT INTO ia.Consumo
        (
            OperacaoId, UsuarioId, CicloCreditoId, FuncaoId, ModeloId,
            VersaoConfiguracao, StatusConsumo, CreditosReservados
        )
        VALUES
        (
            @OperacaoId, @UsuarioId, @CicloCreditoId, @FuncaoId, @ModeloId,
            @VersaoConfiguracao, ''RESERVADO'', @CreditosReservados
        );

        SET @ConsumoId = SCOPE_IDENTITY();

        IF @DebitoMensal > 0
            INSERT INTO ia.MovimentacoesCreditos
            (UsuarioId, CicloCreditoId, ConsumoId, TipoMovimentacao,
             OrigemSaldo, Quantidade, SaldoAposMovimentacao, Observacao)
            VALUES
            (@UsuarioId, @CicloCreditoId, @ConsumoId, ''RESERVA'',
             ''MENSAL'', -@DebitoMensal, @SaldoMensalApos,
             N''Reserva de creditos para operacao de IA.'');

        IF @DebitoAdicional > 0
            INSERT INTO ia.MovimentacoesCreditos
            (UsuarioId, CicloCreditoId, ConsumoId, TipoMovimentacao,
             OrigemSaldo, Quantidade, SaldoAposMovimentacao, Observacao)
            VALUES
            (@UsuarioId, @CicloCreditoId, @ConsumoId, ''RESERVA'',
             ''ADICIONAL'', -@DebitoAdicional, @SaldoAdicionalApos,
             N''Reserva de creditos adicionais para operacao de IA.'');

        COMMIT TRANSACTION;

        SELECT @ConsumoId AS ConsumoId,
               @OperacaoId AS OperacaoId,
               @CreditosReservados AS CreditosReservados,
               @DebitoMensal AS DebitadoDaFranquiaMensal,
               @DebitoAdicional AS DebitadoDosCreditosAdicionais,
               @SaldoMensalApos AS SaldoMensalAposReserva,
               @SaldoAdicionalApos AS SaldoAdicionalAposReserva;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
