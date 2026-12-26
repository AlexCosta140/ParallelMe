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

public sealed partial class GeracaoConversas(ParallelMeDbContext db, IEnumerable<IProvedorConversas> provedores) : IGeracaoConversas
{
    private static readonly TimeSpan ValidadeGeracao = TimeSpan.FromMinutes(2);
    private SegurancaVida Seguranca => new(db);
    private sealed record Configuracao(Guid CicloCreditoId, Guid FuncaoId, Guid ModeloId, string CodigoModelo,
        int VersaoConfiguracao, long? Creditos, int MaxTokensSaida, string CodigoProvedor,
        Guid? ModeloComplexoId, string? CodigoModeloComplexo, int? LimiarCaracteres);
    private sealed record MemoriaContexto(Guid MemoriaId, string Titulo, string Conteudo, byte Visibilidade,
        int Versao, byte[] VersaoRegistro);
    private sealed record OperacaoAnterior(Guid MensagemId, string Conteudo, byte StatusMensagem, string Pedido, Guid? RespostaOriginalId);
    private sealed record PedidoOriginal(string Conteudo, long NumeroSequencial);
    private sealed record Contexto(IProvedorConversas Provedor, string Modelo, int MaxTokens, IReadOnlyList<TurnoConversa> Historico,
        IReadOnlyList<MemoriaContexto> Memorias, string Pedido, bool SugerirTitulo, EstiloConversa? Estilo);
    public sealed record GeracaoPendente(Guid UsuarioId, Guid VidaId, Guid ConversaId, Guid OperacaoId,
        Guid MensagemId, DateTime DataInicioProcessamento);

    public Task<(ResultadoGeracaoConversa Resultado, RespostaGeradaConversa? Resposta)> EnviarAsync(
        Guid usuario, Guid vida, Guid conversa, EnviarMensagemConversaRequest dados, CancellationToken ct)
        => GerarAsync(usuario, vida, conversa, dados.OperacaoId, dados.Mensagem.Trim(), null, ct, dados.AnexoSimulacao, dados.MimeAnexo);

    public Task<(ResultadoGeracaoConversa Resultado, RespostaGeradaConversa? Resposta)> RegenerarAsync(
        Guid usuario, Guid vida, Guid conversa, Guid respostaOriginal, Guid operacao, CancellationToken ct)
        => GerarAsync(usuario, vida, conversa, operacao, "", respostaOriginal, ct);

    private async Task<(ResultadoGeracaoConversa Resultado, RespostaGeradaConversa? Resposta)> GerarAsync(
        Guid usuario, Guid vida, Guid conversa, Guid operacao, string mensagem, Guid? respostaOriginal, CancellationToken ct,
        byte[]? anexo = null, string? mime = null)
    {
        ResultadoGeracaoConversa resultado;
        RespostaGeradaConversa? resposta;
        Contexto? contexto;
        try
        {
            (resultado, resposta, contexto) = await PrepararAsync(usuario, vida, conversa, operacao, mensagem, respostaOriginal, ct);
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
            gerado = await AguardarProvedorAsync(resposta.MensagemId, contexto, memoriaJson, contexto.Pedido, ct);
        }
        catch (Exception ex) when (ex is ParametroSistemaIndisponivelException or OperationCanceledException or SqlException)
        {
            // A reserva precisa ser liquidada mesmo se o cliente encerrar a requisição.
        }

        using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var pendente = new GeracaoPendente(usuario, vida, conversa, operacao, resposta.MensagemId, DateTime.UtcNow);
        var estadoFinal = await FinalizarAsync(pendente, gerado, contexto.Memorias, apenasVencido: false, limite.Token, anexo, mime);
        return (estadoFinal, estadoFinal == ResultadoGeracaoConversa.Sucesso
            ? resposta with { Conteudo = gerado!.Conteudo } : resposta);
    }

    private async Task<(ResultadoGeracaoConversa, RespostaGeradaConversa?, Contexto?)> PrepararAsync(
        Guid usuario, Guid vida, Guid conversa, Guid operacao, string texto, Guid? respostaOriginal, CancellationToken ct)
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
            SELECT r.MensagemId, r.Conteudo, r.StatusMensagem, p.Conteudo AS Pedido, r.RespostaOriginalId
            FROM ia.Mensagens r
            LEFT JOIN ia.Mensagens o ON o.MensagemId = r.RespostaOriginalId AND o.ConversaId = r.ConversaId
            JOIN ia.Mensagens p ON p.ConversaId = r.ConversaId
                AND p.CodigoOperacao = COALESCE(o.CodigoOperacao, r.CodigoOperacao)
            WHERE r.ConversaId = {conversa} AND r.CodigoOperacao = {operacao} AND r.Papel = 3
                AND p.Papel = 2 AND p.UsuarioAutorId = {usuario}
            """).SingleOrDefaultAsync(ct);
        if (anterior is not null)
        {
            if (anterior.RespostaOriginalId != respostaOriginal ||
                (respostaOriginal is null && !string.Equals(anterior.Pedido, texto, StringComparison.Ordinal)))
                return (ResultadoGeracaoConversa.Conflito, null, null);

            var estado = anterior.StatusMensagem switch
            {
                1 => ResultadoGeracaoConversa.Sucesso,
                2 => ResultadoGeracaoConversa.Processando,
                4 => ResultadoGeracaoConversa.Interrompida,
                _ => ResultadoGeracaoConversa.Falhou
            };
            return (estado, new(operacao, anterior.MensagemId,
                estado == ResultadoGeracaoConversa.Sucesso ? anterior.Conteudo : null)
                { RespostaOriginalId = respostaOriginal }, null);
        }

        if (await db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] FROM ia.Mensagens
            WHERE ConversaId = {conversa} AND Papel = 3 AND StatusMensagem = 2
            """).AnyAsync(ct))
            return (ResultadoGeracaoConversa.Conflito, null, null);

        var limiteHistorico = long.MaxValue;
        if (respostaOriginal is Guid origem)
        {
            var pedido = await db.Database.SqlQuery<PedidoOriginal>($"""
                SELECT p.Conteudo, p.NumeroSequencial FROM ia.Mensagens r
                JOIN ia.Mensagens p ON p.ConversaId = r.ConversaId AND p.CodigoOperacao = r.CodigoOperacao
                WHERE r.MensagemId = {origem} AND r.ConversaId = {conversa} AND r.Papel = 3
                    AND r.StatusMensagem = 1 AND r.RespostaOriginalId IS NULL
                    AND p.Papel = 2 AND p.StatusMensagem = 1 AND p.UsuarioAutorId = {usuario}
                """).SingleOrDefaultAsync(ct);
            if (pedido is null)
                return (ResultadoGeracaoConversa.NaoEncontrada, null, null);

            if (await db.Database.SqlQuery<int>($"""
                SELECT 1 AS [Value] FROM ia.Mensagens
                WHERE ConversaId = {conversa} AND Papel = 2 AND StatusMensagem = 1
                    AND NumeroSequencial > {pedido.NumeroSequencial}
                """).AnyAsync(ct))
                return (ResultadoGeracaoConversa.Conflito, null, null);

            texto = pedido.Conteudo;
            limiteHistorico = pedido.NumeroSequencial;
        }

        var config = await ObterConfiguracaoAsync(usuario, ct);
        if (config is null || config.Creditos is null or < 1 or > 1000000 || config.MaxTokensSaida is < 256 or > 4096)
            return (ResultadoGeracaoConversa.Indisponivel, null, null);

        var provedor = provedores.SingleOrDefault(p => p.Codigo == config.CodigoProvedor && p.Disponivel);
        if (provedor is null)
            return (ResultadoGeracaoConversa.Indisponivel, null, null);

        var historico = await db.Database.SqlQuery<TurnoConversa>($"""
            SELECT TOP (8) m.Papel, LEFT(m.Conteudo, 1500) AS Conteudo, m.NumeroSequencial
            FROM ia.Mensagens m
            WHERE m.ConversaId = {conversa} AND m.Papel IN (2,3) AND m.StatusMensagem = 1
                AND m.NumeroSequencial < {limiteHistorico}
                AND (m.Papel = 2 OR NOT EXISTS (
                    SELECT 1 FROM ia.Mensagens versao WHERE versao.ConversaId = m.ConversaId
                        AND versao.Papel = 3 AND versao.StatusMensagem = 1
                        AND versao.RespostaOriginalId = COALESCE(m.RespostaOriginalId, m.MensagemId)
                        AND versao.NumeroSequencial > m.NumeroSequencial))
            ORDER BY m.NumeroSequencial DESC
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

        var usarModeloComplexo = config.ModeloComplexoId.HasValue && config.LimiarCaracteres is >= 1 and <= 16000 &&
            texto.Length + historico.Sum(turno => turno.Conteudo.Length) >= config.LimiarCaracteres;
        var modeloId = usarModeloComplexo ? config.ModeloComplexoId!.Value : config.ModeloId;
        var codigoModelo = usarModeloComplexo ? config.CodigoModeloComplexo! : config.CodigoModelo;

        await CreditosIaSql.ReservarAsync(db, operacao, usuario, config.CicloCreditoId, config.FuncaoId, modeloId, config.VersaoConfiguracao, config.Creditos.Value, ct);

        var estilo = await db.Database.SqlQuery<EstiloConversa>($"""
            SELECT InstrucoesEstilo, EstiloPersonalizado FROM ia.PersonalidadeEfetiva({usuario}, {vida}, {conversa})
            """).SingleOrDefaultAsync(ct);

        var sugerirTitulo = respostaOriginal is null && await db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] FROM ia.Conversas
            WHERE ConversaId = {conversa} AND NULLIF(LTRIM(RTRIM(Titulo)), N'') IS NULL AND TituloSugerido IS NULL
            """).AnyAsync(ct);

        var id = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @sequencia bigint = COALESCE((SELECT MAX(NumeroSequencial) FROM ia.Mensagens
                WHERE ConversaId = {conversa}), 0);
            IF {respostaOriginal} IS NULL
                INSERT ia.Mensagens (ConversaId, UsuarioAutorId, NumeroSequencial, Papel, Conteudo,
                    StatusMensagem, CodigoOperacao, DataInicioProcessamento)
                VALUES ({conversa}, {usuario}, @sequencia + 1, 2, {texto}, 2, {operacao}, SYSUTCDATETIME());

            INSERT ia.Mensagens (MensagemId, ConversaId, NumeroSequencial, Papel, Conteudo,
                StatusMensagem, CodigoOperacao, DataInicioProcessamento, ModeloCodigo, ConfiguracaoVersao, RespostaOriginalId)
            VALUES ({id}, {conversa}, @sequencia + CASE WHEN {respostaOriginal} IS NULL THEN 2 ELSE 1 END,
                3, N'', 2, {operacao}, SYSUTCDATETIME(), {codigoModelo}, {config.VersaoConfiguracao}, {respostaOriginal});
            """, ct);
        await tx.CommitAsync(ct);
        return (ResultadoGeracaoConversa.Processando, new(operacao, id, null) { RespostaOriginalId = respostaOriginal },
            new(provedor, codigoModelo, config.MaxTokensSaida, historico, memorias, texto, sugerirTitulo, estilo));
    }

    private async Task<Configuracao?> ObterConfiguracaoAsync(Guid usuario, CancellationToken ct)
    {
        var configuracoes = await db.Database.SqlQuery<Configuracao>($"""
            SELECT c.CicloCreditoId, f.FuncaoId, m.ModeloId, m.CodigoModelo, p.VersaoConfiguracao,
                TRY_CONVERT(bigint, JSON_VALUE(p.ParametrosJson, '$.creditosPorResposta')) AS Creditos,
                COALESCE(TRY_CONVERT(int, JSON_VALUE(p.ParametrosJson, '$.maxTokensSaida')), 1024) AS MaxTokensSaida,
                prov.Codigo AS CodigoProvedor, complexo.ModeloId AS ModeloComplexoId,
                complexo.CodigoModelo AS CodigoModeloComplexo,
                TRY_CONVERT(int, JSON_VALUE(p.ParametrosJson, '$.limiarCaracteres')) AS LimiarCaracteres
            FROM ia.CiclosCreditos c
            JOIN ia.ConfiguracoesPlano p ON p.CodigoPlano = c.CodigoPlano AND p.Ativa = 1
            JOIN ia.Funcoes f ON f.FuncaoId = p.FuncaoId AND f.Codigo = 'CONVERSA' AND f.Ativa = 1
            JOIN ia.Modelos m ON m.ModeloId = p.ModeloId AND m.Ativo = 1 AND m.SuportaTexto = 1
            JOIN ia.Provedores prov ON prov.ProvedorId = m.ProvedorId AND prov.Ativo = 1
            LEFT JOIN ia.Modelos complexo ON c.CodigoPlano = 'C' AND complexo.ProvedorId = m.ProvedorId
                AND complexo.CodigoModelo = JSON_VALUE(p.ParametrosJson, '$.modeloComplexo')
                AND complexo.Ativo = 1 AND complexo.SuportaTexto = 1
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

    private async Task<ResultadoGeracaoConversa> FinalizarAsync(GeracaoPendente pendente, TextoGerado? texto,
        IReadOnlyList<MemoriaContexto> memorias, bool apenasVencido, CancellationToken ct,
        byte[]? anexo = null, string? mime = null)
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
        var estado = await EstadoAsync(conversa, operacao, ct);
        if (estado?.StatusMensagem == 4)
            return ResultadoGeracaoConversa.Interrompida;
        if (estado is not { StatusMensagem: 2, DataInicioProcessamento: DateTime inicio } ||
            estado.MensagemId != id || (apenasVencido && inicio > DateTime.UtcNow - ValidadeGeracao))
            return ResultadoGeracaoConversa.Falhou;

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

        var cotaInsuficiente = podePublicar && anexo is not null && mime is not null &&
            !await GravarAnexoAsync(pendente, anexo, mime, ct);
        podePublicar &= !cotaInsuficiente;

        await LiquidarAsync(usuario, conversa, operacao, podePublicar ? (byte)1 : (byte)3,
            texto, ct);

        if (podePublicar)
        {
            if (texto!.SugestaoMemoria is string sugestao)
                await RegistrarSugestaoMemoriaAsync(pendente, sugestao, ct);

            foreach (var memoria in memorias)
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT ia.MemoriasUtilizadasMensagem (MensagemId, MemoriaId, TituloMemoriaUtilizada,
                        VersaoMemoriaUtilizada, VisibilidadeUtilizada)
                    VALUES ({id}, {memoria.MemoriaId}, {memoria.Titulo}, {memoria.Versao}, {memoria.Visibilidade});
                    """, ct);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE ia.Conversas
                SET DataUltimaAtividade = SYSUTCDATETIME(),
                    TituloSugerido = CASE WHEN NULLIF(LTRIM(RTRIM(Titulo)), N'') IS NULL
                        THEN COALESCE(TituloSugerido, {texto!.TituloSugerido}) ELSE TituloSugerido END
                WHERE ConversaId = {conversa};
                """, ct);
        }

        await tx.CommitAsync(ct);
        if (cotaInsuficiente) return ResultadoGeracaoConversa.CotaAnexoInsuficiente;
        return podePublicar ? ResultadoGeracaoConversa.Sucesso : ResultadoGeracaoConversa.Falhou;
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
