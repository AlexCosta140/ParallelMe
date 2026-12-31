using Microsoft.EntityFrameworkCore;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.IA;

public static class CreditosIaSql
{
    public static Task ReservarAsync(ParallelMeDbContext db, Guid operacaoId, Guid usuarioId, Guid cicloCreditoId, Guid funcaoId, Guid modeloId, int versaoConfiguracao, long creditosReservados,
        CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @OperacaoId UNIQUEIDENTIFIER = {operacaoId};
            DECLARE @UsuarioId UNIQUEIDENTIFIER = {usuarioId};
            DECLARE @CicloCreditoId UNIQUEIDENTIFIER = {cicloCreditoId};
            DECLARE @FuncaoId UNIQUEIDENTIFIER = {funcaoId};
            DECLARE @ModeloId UNIQUEIDENTIFIER = {modeloId};
            DECLARE @VersaoConfiguracao INT = {versaoConfiguracao};
            DECLARE @CreditosReservados BIGINT = {creditosReservados};

            SET NOCOUNT ON;
            SET XACT_ABORT ON;

            IF @OperacaoId IS NULL OR @UsuarioId IS NULL OR @CicloCreditoId IS NULL
               OR @FuncaoId IS NULL OR @ModeloId IS NULL
               OR @VersaoConfiguracao <= 0 OR @CreditosReservados <= 0
                THROW 50010, 'Parametros invalidos para reserva de creditos.', 1;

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
                    THROW 50011, 'Esta OperacaoId ja foi registrada.', 1;

                SELECT @Mensais = CreditosRestantes
                FROM ia.CiclosCreditos WITH (UPDLOCK, HOLDLOCK)
                WHERE CicloCreditoId = @CicloCreditoId
                  AND UsuarioId = @UsuarioId
                  AND StatusCiclo = 'ATIVO'
                  AND SYSUTCDATETIME() >= DataInicio
                  AND SYSUTCDATETIME() < DataFim;

                IF @@ROWCOUNT = 0
                    THROW 50012, 'Ciclo de creditos inexistente, inativo ou fora da vigencia.', 1;

                SELECT @Adicionais = CreditosDisponiveis
                FROM ia.SaldosCreditosAdicionais WITH (UPDLOCK, HOLDLOCK)
                WHERE UsuarioId = @UsuarioId;

                IF @@ROWCOUNT = 0
                    SET @Adicionais = 0;

                IF @Adicionais < 0
                    THROW 50015, 'Saldo adicional em debito.', 1;

                IF @Mensais < @CreditosReservados AND @Adicionais < (@CreditosReservados - @Mensais)
                    THROW 50013, 'Saldo de creditos insuficiente.', 1;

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
                        THROW 50014, 'Saldo adicional insuficiente.', 1;

                    UPDATE ia.SaldosCreditosAdicionais
                    SET CreditosDisponiveis = CreditosDisponiveis - @DebitoAdicional,
                        DataAlteracao = SYSUTCDATETIME()
                    WHERE UsuarioId = @UsuarioId
                      AND CreditosDisponiveis >= @DebitoAdicional;

                    IF @@ROWCOUNT = 0
                        THROW 50014, 'Saldo adicional insuficiente.', 1;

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
                    @VersaoConfiguracao, 'RESERVADO', @CreditosReservados
                );

                SET @ConsumoId = SCOPE_IDENTITY();

                IF @DebitoMensal > 0
                    INSERT INTO ia.MovimentacoesCreditos
                    (UsuarioId, CicloCreditoId, ConsumoId, TipoMovimentacao,
                     OrigemSaldo, Quantidade, SaldoAposMovimentacao, Observacao)
                    VALUES
                    (@UsuarioId, @CicloCreditoId, @ConsumoId, 'RESERVA',
                     'MENSAL', -@DebitoMensal, @SaldoMensalApos,
                     N'Reserva de creditos para operacao de IA.');

                IF @DebitoAdicional > 0
                    INSERT INTO ia.MovimentacoesCreditos
                    (UsuarioId, CicloCreditoId, ConsumoId, TipoMovimentacao,
                     OrigemSaldo, Quantidade, SaldoAposMovimentacao, Observacao)
                    VALUES
                    (@UsuarioId, @CicloCreditoId, @ConsumoId, 'RESERVA',
                     'ADICIONAL', -@DebitoAdicional, @SaldoAdicionalApos,
                     N'Reserva de creditos adicionais para operacao de IA.');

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
            """, ct);

    public static Task FinalizarAsync(ParallelMeDbContext db, Guid operacaoId, Guid usuarioId, bool concluido, int? tokensEntrada, int? tokensSaida, bool interrompido,
        CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @OperacaoId uniqueidentifier = {operacaoId};
            DECLARE @UsuarioId uniqueidentifier = {usuarioId};
            DECLARE @Concluido bit = {concluido};
            DECLARE @TokensEntrada int = {tokensEntrada};
            DECLARE @TokensSaida int = {tokensSaida};
            DECLARE @Interrompido bit = {interrompido};

            SET NOCOUNT ON;
            SET XACT_ABORT ON;
            IF @@TRANCOUNT = 0 THROW 51003, N'Finalize os créditos dentro da transação da resposta.', 1;

            IF @Concluido = 1 AND @Interrompido = 1
                THROW 51006, N'Uma operação concluída não pode ser interrompida.', 1;

            DECLARE @ConsumoId bigint, @Ciclo uniqueidentifier, @Agora datetime2(3) = SYSUTCDATETIME();
            SELECT @ConsumoId = ConsumoId, @Ciclo = CicloCreditoId FROM ia.Consumo WITH (UPDLOCK,HOLDLOCK)
            WHERE OperacaoId = @OperacaoId AND UsuarioId = @UsuarioId AND StatusConsumo = 'RESERVADO';
            IF @ConsumoId IS NULL THROW 51004, N'Reserva de créditos ausente ou já finalizada.', 1;

            IF @Concluido = 0
            BEGIN
                DECLARE @Mensais bigint, @Adicionais bigint;
                SELECT @Mensais = COALESCE(SUM(CASE WHEN OrigemSaldo = 'MENSAL' THEN -Quantidade ELSE 0 END), 0),
                       @Adicionais = COALESCE(SUM(CASE WHEN OrigemSaldo = 'ADICIONAL' THEN -Quantidade ELSE 0 END), 0)
                FROM ia.MovimentacoesCreditos WHERE ConsumoId = @ConsumoId AND TipoMovimentacao = 'RESERVA';

                IF @Mensais > 0
                BEGIN
                    UPDATE ia.CiclosCreditos SET CreditosRestantes = CreditosRestantes + @Mensais
                    WHERE CicloCreditoId = @Ciclo AND UsuarioId = @UsuarioId
                        AND StatusCiclo = 'ATIVO' AND DataInicio <= @Agora AND DataFim > @Agora;

                    IF @@ROWCOUNT = 1
                        INSERT ia.MovimentacoesCreditos
                            (UsuarioId, CicloCreditoId, ConsumoId, TipoMovimentacao, OrigemSaldo, Quantidade, SaldoAposMovimentacao)
                        SELECT @UsuarioId, @Ciclo, @ConsumoId, 'DEVOLUCAO', 'MENSAL', @Mensais, CreditosRestantes
                        FROM ia.CiclosCreditos WHERE CicloCreditoId = @Ciclo;
                END;

                IF @Adicionais > 0
                BEGIN
                    UPDATE ia.SaldosCreditosAdicionais SET CreditosDisponiveis = CreditosDisponiveis + @Adicionais,
                        DataAlteracao = @Agora WHERE UsuarioId = @UsuarioId;
                    IF @@ROWCOUNT <> 1 THROW 51005, N'Saldo adicional ausente.', 1;

                    INSERT ia.MovimentacoesCreditos
                        (UsuarioId, ConsumoId, TipoMovimentacao, OrigemSaldo, Quantidade, SaldoAposMovimentacao)
                    SELECT @UsuarioId, @ConsumoId, 'DEVOLUCAO', 'ADICIONAL', @Adicionais, CreditosDisponiveis
                    FROM ia.SaldosCreditosAdicionais WHERE UsuarioId = @UsuarioId;
                END;
            END;

            UPDATE ia.Consumo SET StatusConsumo = CASE WHEN @Concluido = 1 THEN 'CONFIRMADO'
                WHEN @Interrompido = 1 THEN 'CANCELADO' ELSE 'FALHOU' END,
                CreditosConsumidos = CASE WHEN @Concluido = 1 THEN CreditosReservados ELSE 0 END,
                TokensEntrada = @TokensEntrada, TokensSaida = @TokensSaida, DataConclusao = @Agora
            WHERE ConsumoId = @ConsumoId;
            """, ct);
}
