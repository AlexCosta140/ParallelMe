using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.IA;
using ParallelMe.Application.Exceptions;
using ParallelMe.Domain.Entities.Vidas;

namespace ParallelMe.Infrastructure.Repositories.IA;

public sealed partial class GeracaoConversas
{
    private sealed record EstadoGeracao(Guid MensagemId, byte StatusMensagem, DateTime? DataInicioProcessamento);

    public async Task<ResultadoGeracaoConversa> InterromperAsync(Guid usuario, Guid vida, Guid conversa, Guid operacao,
        CancellationToken ct)
    {
        Seguranca.ValidarTransacao();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await Seguranca.BloquearUsuario(usuario, ct) ||
            (await Seguranca.BloquearVida(vida, ct))?.StatusVida != StatusVidaEnum.Ativa ||
            !await Seguranca.Participantes(usuario, vida).AnyAsync(ct))
            return ResultadoGeracaoConversa.NaoEncontrada;

        if (!await db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] FROM ia.Conversas c JOIN ia.Consumo g ON g.OperacaoId = {operacao}
            WHERE c.ConversaId = {conversa} AND c.VidaId = {vida} AND c.IniciadaPorUsuarioId = {usuario}
                AND c.StatusConversa IN (1,2) AND g.UsuarioId = {usuario}
            """).AnyAsync(ct))
            return ResultadoGeracaoConversa.NaoEncontrada;

        var estado = await EstadoAsync(conversa, operacao, ct);
        if (estado is null)
            return ResultadoGeracaoConversa.NaoEncontrada;
        if (estado.StatusMensagem == 4)
            return ResultadoGeracaoConversa.Interrompida;
        if (estado.StatusMensagem != 2)
            return ResultadoGeracaoConversa.Conflito;

        await LiquidarAsync(usuario, conversa, operacao, 4, texto: null, ct);
        await tx.CommitAsync(ct);
        return ResultadoGeracaoConversa.Interrompida;
    }

    private Task<EstadoGeracao?> EstadoAsync(Guid conversa, Guid operacao, CancellationToken ct)
        => db.Database.SqlQuery<EstadoGeracao>($"""
            SELECT MensagemId, StatusMensagem, DataInicioProcessamento FROM ia.Mensagens
            WHERE ConversaId = {conversa} AND CodigoOperacao = {operacao} AND Papel = 3
            """).SingleOrDefaultAsync(ct);

    private Task LiquidarAsync(Guid usuario, Guid conversa, Guid operacao, byte status, TextoGerado? texto,
        CancellationToken ct)
    {
        var conteudo = status == 1 ? texto!.Conteudo : "";
        var entrada = texto?.TokensEntrada;
        var saida = texto?.TokensSaida;
        var concluido = status == 1;
        var interrompido = status == 4;
        return db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE ia.Mensagens SET StatusMensagem = {status}, DataConclusao = SYSUTCDATETIME(),
                Conteudo = CASE WHEN Papel = 3 THEN {conteudo} ELSE Conteudo END,
                TokensEntrada = CASE WHEN Papel = 3 THEN {entrada} ELSE NULL END,
                TokensSaida = CASE WHEN Papel = 3 THEN {saida} ELSE NULL END
            WHERE ConversaId = {conversa} AND CodigoOperacao = {operacao} AND StatusMensagem = 2 AND Papel IN (2,3);

            EXEC ia.usp_FinalizarCreditosConversa @OperacaoId = {operacao}, @UsuarioId = {usuario},
                @Concluido = {concluido}, @TokensEntrada = {entrada}, @TokensSaida = {saida}, @Interrompido = {interrompido};
            """, ct);
    }

    private async Task<TextoGerado?> AguardarProvedorAsync(Guid id, Contexto contexto,
        string memorias, string mensagem, CancellationToken ct)
    {
        if (!await AindaProcessandoAsync(id, ct))
            return null;

        using var cancelamento = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var chamada = contexto.Provedor.GerarAsync(contexto.Modelo, contexto.MaxTokens, contexto.Historico,
            memorias, mensagem, contexto.SugerirTitulo, contexto.Estilo, cancelamento.Token);
        try
        {
            while (await Task.WhenAny(chamada, Task.Delay(TimeSpan.FromSeconds(1), cancelamento.Token)) != chamada)
            {
                cancelamento.Token.ThrowIfCancellationRequested();
                if (!await AindaProcessandoAsync(id, cancelamento.Token))
                    return null;
            }
            return await chamada;
        }
        finally
        {
            await cancelamento.CancelAsync();
            // Observa uma eventual falha do provedor quando a consulta ao banco encerra a espera.
            try { await chamada; }
            catch (ParametroSistemaIndisponivelException) { }
        }
    }

    private Task<bool> AindaProcessandoAsync(Guid id, CancellationToken ct)
        => db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] FROM ia.Mensagens
            WHERE MensagemId = {id} AND Papel = 3 AND StatusMensagem = 2
            """).AnyAsync(ct);
}
