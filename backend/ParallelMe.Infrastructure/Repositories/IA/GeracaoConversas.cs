using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.IA;
using ParallelMe.Application.DTOs.IA;
using ParallelMe.Application.Exceptions;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Vidas;

namespace ParallelMe.Infrastructure.Repositories.IA;

public sealed class GeracaoConversas(ParallelMeDbContext db, OpenAiConversas openAi) : IGeracaoConversas
{
    private static readonly TimeSpan ValidadeGeracao = TimeSpan.FromMinutes(2);
    private SegurancaVida Seguranca => new(db);
    private sealed record Configuracao(Guid CicloCreditoId, Guid FuncaoId, Guid ModeloId, string CodigoModelo,
        int VersaoConfiguracao, long? Creditos, int MaxTokensSaida);
    private sealed record MemoriaContexto(Guid MemoriaId, string Titulo, string Conteudo, byte Visibilidade,
        int Versao, byte[] VersaoRegistro);
    private sealed record OperacaoAnterior(Guid MensagemId, string Conteudo, byte StatusMensagem, string Pedido);
    private sealed record Contexto(string Modelo, int MaxTokens, IReadOnlyList<TurnoConversa> Historico,
        IReadOnlyList<MemoriaContexto> Memorias);
    public sealed record GeracaoPendente(Guid UsuarioId, Guid VidaId, Guid ConversaId, Guid OperacaoId,
        Guid MensagemId, DateTime DataInicioProcessamento);

    public async Task<(ResultadoGeracaoConversa Resultado, RespostaGeradaConversa? Resposta)> EnviarAsync(
        Guid usuario, Guid vida, Guid conversa, EnviarMensagemConversaRequest dados, CancellationToken ct)
    {
        var mensagem = dados.Mensagem.Trim();
        ResultadoGeracaoConversa resultado;
        RespostaGeradaConversa? resposta;
        Contexto? contexto;
        try
        {
            (resultado, resposta, contexto) = await PrepararAsync(usuario, vida, conversa, dados.OperacaoId, mensagem, ct);
        }
        catch (SqlException ex) when (ex.Number is 50013 or 50014 or 50015)
        {
            return (ResultadoGeracaoConversa.SaldoInsuficiente, null);
        }
        catch (SqlException ex) when (ex.Number is 50011 or 2601 or 2627)
        {
            return (ResultadoGeracaoConversa.Conflito, null);
        }
        catch (SqlException ex) when (ex.Number == 50012)
        {
            return (ResultadoGeracaoConversa.Indisponivel, null);
        }

        if (contexto is null || resposta is null)
            return (resultado, resposta);

        TextoGerado? gerado = null;
        try
        {
            var memoriaJson = contexto.Memorias.Count == 0 ? "" : JsonSerializer.Serialize(
                contexto.Memorias.Select(m => new { m.Titulo, m.Conteudo }));
            gerado = await openAi.GerarAsync(contexto.Modelo, contexto.MaxTokens, contexto.Historico, memoriaJson, mensagem, ct);
        }
        catch (ParametroSistemaIndisponivelException)
        {
            // A reserva precisa ser liquidada mesmo se o cliente encerrar a requisição.
        }

        using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var pendente = new GeracaoPendente(usuario, vida, conversa, dados.OperacaoId, resposta.MensagemId, DateTime.UtcNow);
        var concluido = await FinalizarAsync(pendente, gerado, contexto.Memorias, apenasVencido: false, limite.Token);
        return concluido && gerado is not null
            ? (ResultadoGeracaoConversa.Sucesso, resposta with { Conteudo = gerado.Conteudo })
            : (ResultadoGeracaoConversa.Falhou, resposta);
    }

    private async Task<(ResultadoGeracaoConversa, RespostaGeradaConversa?, Contexto?)> PrepararAsync(
        Guid usuario, Guid vida, Guid conversa, Guid operacao, string texto, CancellationToken ct)
    {
        Seguranca.ValidarTransacao();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await Seguranca.BloquearUsuario(usuario, ct) ||
            (await Seguranca.BloquearVida(vida, ct))?.StatusVida != StatusVidaEnum.Ativa)
            return (ResultadoGeracaoConversa.NaoEncontrada, null, null);

        var participacao = await Seguranca.Participantes(usuario, vida).SingleOrDefaultAsync(ct);
        if (participacao is null)
            return (ResultadoGeracaoConversa.NaoEncontrada, null, null);
        if (participacao.Papel == PapelParticipanteVidaEnum.Leitor)
            return (ResultadoGeracaoConversa.Proibida, null, null);
        if (!await db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] FROM ia.Conversas WHERE ConversaId = {conversa} AND VidaId = {vida}
                AND IniciadaPorUsuarioId = {usuario} AND StatusConversa = 1
            """).AnyAsync(ct))
            return (ResultadoGeracaoConversa.NaoEncontrada, null, null);

        var anterior = await db.Database.SqlQuery<OperacaoAnterior>($"""
            SELECT r.MensagemId, r.Conteudo, r.StatusMensagem, p.Conteudo AS Pedido
            FROM ia.Mensagens r JOIN ia.Mensagens p ON p.ConversaId = r.ConversaId AND p.CodigoOperacao = r.CodigoOperacao
            WHERE r.ConversaId = {conversa} AND r.CodigoOperacao = {operacao} AND r.Papel = 3
                AND p.Papel = 2 AND p.UsuarioAutorId = {usuario}
            """).SingleOrDefaultAsync(ct);
        if (anterior is not null)
        {
            if (!string.Equals(anterior.Pedido, texto, StringComparison.Ordinal))
                return (ResultadoGeracaoConversa.Conflito, null, null);

            var estado = anterior.StatusMensagem switch
            {
                1 => ResultadoGeracaoConversa.Sucesso,
                2 => ResultadoGeracaoConversa.Processando,
                _ => ResultadoGeracaoConversa.Falhou
            };
            return (estado, new(operacao, anterior.MensagemId,
                estado == ResultadoGeracaoConversa.Sucesso ? anterior.Conteudo : null), null);
        }

        if (await db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] FROM ia.Mensagens
            WHERE ConversaId = {conversa} AND Papel = 3 AND StatusMensagem = 2
            """).AnyAsync(ct))
            return (ResultadoGeracaoConversa.Conflito, null, null);

        if (!openAi.Disponivel)
            return (ResultadoGeracaoConversa.Indisponivel, null, null);
        var config = await ObterConfiguracaoAsync(usuario, ct);
        if (config is null || config.Creditos is null or < 1 or > 1000000 || config.MaxTokensSaida is < 256 or > 4096)
            return (ResultadoGeracaoConversa.Indisponivel, null, null);

        var historico = await db.Database.SqlQuery<TurnoConversa>($"""
            SELECT TOP (8) Papel, LEFT(Conteudo, 1500) AS Conteudo, NumeroSequencial FROM ia.Mensagens
            WHERE ConversaId = {conversa} AND Papel IN (2,3) AND StatusMensagem = 1
            ORDER BY NumeroSequencial DESC
            """).ToListAsync(ct);
        historico.Reverse();
        var compartilhar = await CompartilhamentoContinuoAsync(conversa, ct);
        var memorias = await db.Database.SqlQuery<MemoriaContexto>($"""
            SELECT TOP (5) m.MemoriaId, m.Titulo, LEFT(m.Conteudo, 1500) AS Conteudo, m.Visibilidade,
                COALESCE((SELECT MAX(h.Versao) FROM memorias.MemoriaHistorico h WHERE h.MemoriaId = m.MemoriaId), 0) + 1 AS Versao,
                m.VersaoRegistro
            FROM memorias.Memorias m WHERE m.VidaId = {vida} AND m.StatusMemoria = 1
                AND (m.Visibilidade = 1 OR ({compartilhar} = 0 AND m.CriadoPorUsuarioId = {usuario}))
                AND NOT EXISTS (SELECT 1 FROM ia.MemoriasExcluidasConversa e
                    WHERE e.ConversaId = {conversa} AND e.MemoriaId = m.MemoriaId AND e.Ativa = 1)
            ORDER BY m.Importancia DESC, COALESCE(m.DataAlteracao,m.DataCriacao) DESC, m.MemoriaId
            """).ToListAsync(ct);

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            EXEC ia.usp_ReservarCreditos @OperacaoId = {operacao}, @UsuarioId = {usuario},
                @CicloCreditoId = {config.CicloCreditoId}, @FuncaoId = {config.FuncaoId}, @ModeloId = {config.ModeloId},
                @VersaoConfiguracao = {config.VersaoConfiguracao}, @CreditosReservados = {config.Creditos.Value};
            """, ct);

        var id = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @sequencia bigint = COALESCE((SELECT MAX(NumeroSequencial) FROM ia.Mensagens
                WHERE ConversaId = {conversa}), 0);
            INSERT ia.Mensagens (MensagemId, ConversaId, UsuarioAutorId, NumeroSequencial, Papel, Conteudo,
                StatusMensagem, CodigoOperacao, DataInicioProcessamento, ModeloCodigo, ConfiguracaoVersao)
            VALUES (NEWID(), {conversa}, {usuario}, @sequencia + 1, 2, {texto}, 2, {operacao}, SYSUTCDATETIME(), NULL, NULL),
                   ({id}, {conversa}, NULL, @sequencia + 2, 3, N'', 2, {operacao}, SYSUTCDATETIME(),
                     {config.CodigoModelo}, {config.VersaoConfiguracao});
            """, ct);
        await tx.CommitAsync(ct);
        return (ResultadoGeracaoConversa.Processando, new(operacao, id, null),
            new(config.CodigoModelo, config.MaxTokensSaida, historico, memorias));
    }

    private async Task<Configuracao?> ObterConfiguracaoAsync(Guid usuario, CancellationToken ct)
    {
        var configuracoes = await db.Database.SqlQuery<Configuracao>($"""
            SELECT c.CicloCreditoId, f.FuncaoId, m.ModeloId, m.CodigoModelo, p.VersaoConfiguracao,
                TRY_CONVERT(bigint, JSON_VALUE(p.ParametrosJson, '$.creditosPorResposta')) AS Creditos,
                COALESCE(TRY_CONVERT(int, JSON_VALUE(p.ParametrosJson, '$.maxTokensSaida')), 1024) AS MaxTokensSaida
            FROM ia.CiclosCreditos c
            JOIN ia.ConfiguracoesPlano p ON p.CodigoPlano = c.CodigoPlano AND p.Ativa = 1
            JOIN ia.Funcoes f ON f.FuncaoId = p.FuncaoId AND f.Codigo = 'CONVERSA' AND f.Ativa = 1
            JOIN ia.Modelos m ON m.ModeloId = p.ModeloId AND m.Ativo = 1 AND m.SuportaTexto = 1
            JOIN ia.Provedores prov ON prov.ProvedorId = m.ProvedorId AND prov.Ativo = 1 AND prov.Codigo = 'OPENAI'
            JOIN assinaturas.Assinaturas a ON a.UsuarioId = c.UsuarioId AND a.StatusAssinatura = 'ATIVA'
            JOIN assinaturas.Planos plano ON plano.PlanoId = a.PlanoId AND plano.CodigoPlano = c.CodigoPlano
            WHERE c.UsuarioId = {usuario} AND c.StatusCiclo = 'ATIVO' AND c.DataInicio <= SYSUTCDATETIME()
                AND c.DataFim > SYSUTCDATETIME() AND a.DataInicioVigencia <= SYSUTCDATETIME()
                AND a.DataFimPeriodoAtual > SYSUTCDATETIME()
                AND (a.DataCancelamentoEfetivo IS NULL OR a.DataCancelamentoEfetivo > SYSUTCDATETIME())
            """).Take(2).ToListAsync(ct);
        return configuracoes.Count == 1 ? configuracoes[0] : null;
    }

    private Task<bool> CompartilhamentoContinuoAsync(Guid conversa, CancellationToken ct) =>
        db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] FROM ia.ConversaCompartilhamentos
            WHERE ConversaId = {conversa} AND TipoCompartilhamento = 1 AND StatusCompartilhamento = 1
            """).AnyAsync(ct);

    private async Task<bool> FinalizarAsync(GeracaoPendente pendente, TextoGerado? texto,
        IReadOnlyList<MemoriaContexto> memorias, bool apenasVencido, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var usuario = pendente.UsuarioId;
        await db.Usuarios.FromSqlInterpolated($"""
            SELECT * FROM usuarios.Usuarios WITH (UPDLOCK,HOLDLOCK) WHERE UsuarioId = {usuario}
            """).AsNoTracking().SingleAsync(ct);
        var vida = await Seguranca.BloquearVida(pendente.VidaId, ct);
        var conversa = pendente.ConversaId;
        var operacao = pendente.OperacaoId;
        var id = pendente.MensagemId;
        var inicio = await db.Database.SqlQuery<DateTime>($"""
            SELECT DataInicioProcessamento AS [Value] FROM ia.Mensagens
            WHERE MensagemId = {id} AND CodigoOperacao = {operacao} AND ConversaId = {conversa} AND StatusMensagem = 2
                AND Papel = 3 AND DataInicioProcessamento IS NOT NULL
            """).Select(data => (DateTime?)data).SingleOrDefaultAsync(ct);
        if (inicio is null || (apenasVencido && inicio > DateTime.UtcNow - ValidadeGeracao))
            return false;

        var podePublicar = texto is not null && inicio > DateTime.UtcNow - ValidadeGeracao &&
            vida?.StatusVida == StatusVidaEnum.Ativa && await Seguranca.Elegiveis(usuario).AnyAsync(ct) &&
            await Seguranca.Participantes(usuario, pendente.VidaId).AnyAsync(p => p.Papel != PapelParticipanteVidaEnum.Leitor, ct) &&
            await db.Database.SqlQuery<int>($"""
                SELECT 1 AS [Value] FROM ia.Conversas WHERE ConversaId = {conversa} AND StatusConversa = 1
                """).AnyAsync(ct);
        if (podePublicar)
        {
            var compartilhar = await CompartilhamentoContinuoAsync(conversa, ct);
            foreach (var memoria in memorias)
            {
                if ((compartilhar && memoria.Visibilidade != 1) || !await db.Database.SqlQuery<int>($"""
                    SELECT 1 AS [Value] FROM memorias.Memorias m WHERE m.MemoriaId = {memoria.MemoriaId}
                        AND m.StatusMemoria = 1 AND m.VersaoRegistro = {memoria.VersaoRegistro}
                        AND NOT EXISTS (SELECT 1 FROM ia.MemoriasExcluidasConversa e WHERE e.ConversaId = {conversa}
                            AND e.MemoriaId = m.MemoriaId AND e.Ativa = 1)
                    """).AnyAsync(ct))
                {
                    podePublicar = false;
                    break;
                }
            }
        }

        var status = podePublicar ? (byte)1 : (byte)3;
        var conteudo = podePublicar ? texto!.Conteudo : "";
        var entrada = texto?.TokensEntrada;
        var saida = texto?.TokensSaida;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE ia.Mensagens SET StatusMensagem = {status}, DataConclusao = SYSUTCDATETIME(),
                Conteudo = CASE WHEN Papel = 3 THEN {conteudo} ELSE Conteudo END,
                TokensEntrada = CASE WHEN Papel = 3 THEN {entrada} ELSE NULL END,
                TokensSaida = CASE WHEN Papel = 3 THEN {saida} ELSE NULL END
            WHERE ConversaId = {conversa} AND CodigoOperacao = {operacao} AND StatusMensagem = 2 AND Papel IN (2,3);

            EXEC ia.usp_FinalizarCreditosConversa @OperacaoId = {operacao}, @UsuarioId = {usuario},
                @Concluido = {podePublicar}, @TokensEntrada = {entrada}, @TokensSaida = {saida};
            """, ct);

        if (podePublicar)
        {
            foreach (var memoria in memorias)
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT ia.MemoriasUtilizadasMensagem (MensagemId, MemoriaId, TituloMemoriaUtilizada,
                        VersaoMemoriaUtilizada, VisibilidadeUtilizada)
                    VALUES ({id}, {memoria.MemoriaId}, {memoria.Titulo}, {memoria.Versao}, {memoria.Visibilidade});
                    """, ct);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE ia.Conversas SET DataUltimaAtividade = SYSUTCDATETIME() WHERE ConversaId = {conversa};
                """, ct);
        }

        await tx.CommitAsync(ct);
        return podePublicar;
    }

    public async Task<IReadOnlyList<GeracaoPendente>> ListarVencidasAsync(CancellationToken ct)
    {
        var prazo = DateTime.UtcNow - ValidadeGeracao;
        return await db.Database.SqlQuery<GeracaoPendente>($"""
            SELECT TOP (30) g.UsuarioId, c.VidaId, c.ConversaId, g.OperacaoId, m.MensagemId, m.DataInicioProcessamento
            FROM ia.Mensagens m JOIN ia.Conversas c ON c.ConversaId = m.ConversaId
            JOIN ia.Consumo g ON g.OperacaoId = m.CodigoOperacao
            WHERE m.Papel = 3 AND m.StatusMensagem = 2 AND g.StatusConsumo = 'RESERVADO' AND m.DataInicioProcessamento <= {prazo}
            ORDER BY m.DataInicioProcessamento, m.MensagemId
            """).ToListAsync(ct);
    }

    public Task EncerrarVencidaAsync(GeracaoPendente pendente, CancellationToken ct)
        => FinalizarAsync(pendente, null, [], apenasVencido: true, ct);
}
