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
IF OBJECT_ID(N'ia.usp_ReservarCreditos', N'P') IS NULL
    OR COL_LENGTH(N'ia.MemoriasUtilizadasMensagem', N'VisibilidadeUtilizada') IS NULL
    THROW 51002, N'Execute os scripts 049 e 052 antes desta atualização.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'ia.Mensagens')
        AND name = N'UX_Mensagens_Resposta_EmProcessamento')
        CREATE UNIQUE INDEX UX_Mensagens_Resposta_EmProcessamento ON ia.Mensagens (ConversaId)
            INCLUDE (CodigoOperacao, DataInicioProcessamento) WHERE Papel = 3 AND StatusMensagem = 2;

    -- Contabiliza apenas uma vez e conserva o débito registrado na reserva bem-sucedida.
    EXEC(N'CREATE OR ALTER PROCEDURE ia.usp_FinalizarCreditosConversa
        @OperacaoId uniqueidentifier, @UsuarioId uniqueidentifier,
        @Concluido bit, @TokensEntrada int = NULL, @TokensSaida int = NULL
    AS
    BEGIN
        SET NOCOUNT ON;
        SET XACT_ABORT ON;
        IF @@TRANCOUNT = 0 THROW 51003, N''Finalize os créditos dentro da transação da resposta.'', 1;

        DECLARE @ConsumoId bigint, @Ciclo uniqueidentifier, @Agora datetime2(3) = SYSUTCDATETIME();
        SELECT @ConsumoId = ConsumoId, @Ciclo = CicloCreditoId FROM ia.Consumo WITH (UPDLOCK,HOLDLOCK)
        WHERE OperacaoId = @OperacaoId AND UsuarioId = @UsuarioId AND StatusConsumo = ''RESERVADO'';
        IF @ConsumoId IS NULL THROW 51004, N''Reserva de créditos ausente ou já finalizada.'', 1;

        IF @Concluido = 0
        BEGIN
            DECLARE @Mensais bigint, @Adicionais bigint;
            SELECT @Mensais = COALESCE(SUM(CASE WHEN OrigemSaldo = ''MENSAL'' THEN -Quantidade ELSE 0 END), 0),
                   @Adicionais = COALESCE(SUM(CASE WHEN OrigemSaldo = ''ADICIONAL'' THEN -Quantidade ELSE 0 END), 0)
            FROM ia.MovimentacoesCreditos WHERE ConsumoId = @ConsumoId AND TipoMovimentacao = ''RESERVA'';

            IF @Mensais > 0
            BEGIN
                UPDATE ia.CiclosCreditos SET CreditosRestantes = CreditosRestantes + @Mensais
                WHERE CicloCreditoId = @Ciclo AND UsuarioId = @UsuarioId
                    AND StatusCiclo = ''ATIVO'' AND DataInicio <= @Agora AND DataFim > @Agora;

                IF @@ROWCOUNT = 1
                    INSERT ia.MovimentacoesCreditos
                        (UsuarioId, CicloCreditoId, ConsumoId, TipoMovimentacao, OrigemSaldo, Quantidade, SaldoAposMovimentacao)
                    SELECT @UsuarioId, @Ciclo, @ConsumoId, ''DEVOLUCAO'', ''MENSAL'', @Mensais, CreditosRestantes
                    FROM ia.CiclosCreditos WHERE CicloCreditoId = @Ciclo;
            END;

            IF @Adicionais > 0
            BEGIN
                UPDATE ia.SaldosCreditosAdicionais SET CreditosDisponiveis = CreditosDisponiveis + @Adicionais,
                    DataAlteracao = @Agora WHERE UsuarioId = @UsuarioId;
                IF @@ROWCOUNT <> 1 THROW 51005, N''Saldo adicional ausente.'', 1;

                INSERT ia.MovimentacoesCreditos
                    (UsuarioId, ConsumoId, TipoMovimentacao, OrigemSaldo, Quantidade, SaldoAposMovimentacao)
                SELECT @UsuarioId, @ConsumoId, ''DEVOLUCAO'', ''ADICIONAL'', @Adicionais, CreditosDisponiveis
                FROM ia.SaldosCreditosAdicionais WHERE UsuarioId = @UsuarioId;
            END;
        END;

        UPDATE ia.Consumo SET StatusConsumo = CASE WHEN @Concluido = 1 THEN ''CONFIRMADO'' ELSE ''FALHOU'' END,
            CreditosConsumidos = CASE WHEN @Concluido = 1 THEN CreditosReservados ELSE 0 END,
            TokensEntrada = @TokensEntrada, TokensSaida = @TokensSaida, DataConclusao = @Agora
        WHERE ConsumoId = @ConsumoId;
    END;');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
