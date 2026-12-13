using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.IA;
using ParallelMe.Application.Exceptions;

namespace ParallelMe.Infrastructure.Repositories.IA;

public sealed record SugestaoVida(Guid OperacaoId, string Estado, string? Nome, string? Descricao,
    DateTime CriadaEm, DateTime ExpiraEm)
{
    public bool Ficticia => true;
}

public sealed partial class GeracaoConversas
{
    private const string ProcessandoVida = "PROCESSANDO";
    private const string DisponivelVida = "DISPONIVEL";
    private const string DescartadaVida = "DESCARTADA";
    private const string FalhouVida = "FALHOU";
    private static readonly TimeSpan RetencaoSugestaoVida = TimeSpan.FromDays(7);

    private sealed record SugestaoAnterior(byte[] HashPedido);
    private sealed record SugestaoPreparada(IProvedorConversas Provedor, string Modelo, int MaxTokens);
    private sealed record PropostaVida(string Nome, string Descricao);
    private sealed record ExpiracaoSugestao(Guid UsuarioId, Guid OperacaoId);

    public async Task<(ResultadoGeracaoConversa Resultado, SugestaoVida? Sugestao)> SugerirVidaAsync(Guid usuario, Guid operacao,
        string cenario, CancellationToken ct)
    {
        ResultadoGeracaoConversa resultado;
        SugestaoVida? sugestao;
        SugestaoPreparada? preparo;
        try
        {
            (resultado, sugestao, preparo) = await PrepararSugestaoVidaAsync(usuario, operacao, cenario, ct);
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

        if (preparo is null)
            return (resultado, sugestao);

        TextoGerado? resposta = null;
        PropostaVida? proposta = null;
        using var espera = CancellationTokenSource.CreateLinkedTokenSource(ct);
        espera.CancelAfter(TimeSpan.FromSeconds(50));
        try
        {
            resposta = await preparo.Provedor.GerarSugestaoVidaAsync(preparo.Modelo, preparo.MaxTokens, cenario, espera.Token);
            proposta = InterpretarProposta(resposta.Conteudo);
        }
        catch (Exception ex) when (ex is ParametroSistemaIndisponivelException or OperationCanceledException or JsonException)
        {
            // O fechamento da reserva também ocorre quando a requisição é cancelada.
        }

        using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        return await FinalizarSugestaoVidaAsync(usuario, operacao, proposta, resposta, descartar: false,
            apenasExpirada: false, limite.Token);
    }

    public Task<SugestaoVida?> ConsultarSugestaoVidaAsync(Guid usuario, Guid operacao, CancellationToken ct)
        => Sugestoes(usuario).Where(s => s.OperacaoId == operacao && s.ExpiraEm > DateTime.UtcNow)
            .Where(_ => Seguranca.Elegiveis(usuario).Any()).SingleOrDefaultAsync(ct);

    public async Task<ResultadoGeracaoConversa> DescartarSugestaoVidaAsync(Guid usuario, Guid operacao, CancellationToken ct)
    {
        if (!await Seguranca.Elegiveis(usuario).AnyAsync(ct))
            return ResultadoGeracaoConversa.NaoEncontrada;
        var (resultado, _) = await FinalizarSugestaoVidaAsync(usuario, operacao, null, null, descartar: true,
            apenasExpirada: false, ct);
        return resultado;
    }

    public async Task ExpirarSugestoesVidaAsync(CancellationToken ct)
    {
        var vencidas = await db.Database.SqlQueryRaw<ExpiracaoSugestao>("""
            SELECT TOP (20) UsuarioId, OperacaoId FROM ia.SugestoesVida
            WHERE Estado IN ('PROCESSANDO','DISPONIVEL') AND ExpiraEm <= SYSUTCDATETIME()
            ORDER BY ExpiraEm, OperacaoId
            """).ToListAsync(ct);
        foreach (var item in vencidas)
            await FinalizarSugestaoVidaAsync(item.UsuarioId, item.OperacaoId, null, null,
                descartar: true, apenasExpirada: true, ct);
    }

    private async Task<(ResultadoGeracaoConversa, SugestaoVida?, SugestaoPreparada?)> PrepararSugestaoVidaAsync(
        Guid usuario, Guid operacao, string cenario, CancellationToken ct)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(cenario));
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await Seguranca.BloquearUsuario(usuario, ct))
            return (ResultadoGeracaoConversa.NaoEncontrada, null, null);

        var anterior = await db.Database.SqlQuery<SugestaoAnterior>($"""
            SELECT HashPedido FROM ia.SugestoesVida WHERE UsuarioId = {usuario} AND OperacaoId = {operacao}
            """).SingleOrDefaultAsync(ct);
        if (anterior is not null)
        {
            if (!anterior.HashPedido.AsSpan().SequenceEqual(hash))
                return (ResultadoGeracaoConversa.Conflito, null, null);
            var existente = await Sugestoes(usuario).SingleAsync(s => s.OperacaoId == operacao, ct);
            return existente.ExpiraEm <= DateTime.UtcNow
                ? (ResultadoGeracaoConversa.NaoEncontrada, null, null)
                : (ResultadoSugestaoVida(existente.Estado), existente, null);
        }

        if (await Sugestoes(usuario).AnyAsync(s => s.Estado == ProcessandoVida, ct))
            return (ResultadoGeracaoConversa.Conflito, null, null);

        var config = await ObterConfiguracaoAsync(usuario, ct);
        if (config is null || config.Creditos is null or < 1 or > 1000000 || config.MaxTokensSaida is < 256 or > 4096)
            return (ResultadoGeracaoConversa.Indisponivel, null, null);
        var provedor = provedores.SingleOrDefault(p => p.Codigo == config.CodigoProvedor && p.Disponivel);
        if (provedor is null)
            return (ResultadoGeracaoConversa.Indisponivel, null, null);

        var expira = DateTime.UtcNow.Add(ValidadeGeracao);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            EXEC ia.usp_ReservarCreditos @OperacaoId = {operacao}, @UsuarioId = {usuario},
                @CicloCreditoId = {config.CicloCreditoId}, @FuncaoId = {config.FuncaoId}, @ModeloId = {config.ModeloId},
                @VersaoConfiguracao = {config.VersaoConfiguracao}, @CreditosReservados = {config.Creditos.Value};

            INSERT ia.SugestoesVida (OperacaoId, UsuarioId, HashPedido, Estado, ExpiraEm)
            VALUES ({operacao}, {usuario}, {hash}, 'PROCESSANDO', {expira});
            """, ct);
        var sugestao = await Sugestoes(usuario).SingleAsync(s => s.OperacaoId == operacao, ct);
        await tx.CommitAsync(ct);
        return (ResultadoGeracaoConversa.Processando, sugestao, new(provedor, config.CodigoModelo, config.MaxTokensSaida));
    }

    private async Task<(ResultadoGeracaoConversa, SugestaoVida?)> FinalizarSugestaoVidaAsync(Guid usuario, Guid operacao,
        PropostaVida? proposta, TextoGerado? resposta, bool descartar, bool apenasExpirada, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await db.Usuarios.FromSqlInterpolated($"SELECT * FROM usuarios.Usuarios WITH (UPDLOCK,HOLDLOCK) WHERE UsuarioId = {usuario}")
            .AsNoTracking().AnyAsync(ct))
            return (ResultadoGeracaoConversa.NaoEncontrada, null);
        var sugestao = await Sugestoes(usuario).SingleOrDefaultAsync(s => s.OperacaoId == operacao, ct);
        if (sugestao is null)
            return (ResultadoGeracaoConversa.NaoEncontrada, null);
        var agora = DateTime.UtcNow;
        if ((apenasExpirada && sugestao.ExpiraEm > agora) ||
            (sugestao.Estado != ProcessandoVida && (!descartar || sugestao.Estado == DescartadaVida)))
            return (ResultadoSugestaoVida(sugestao.Estado), sugestao);

        if (descartar || sugestao.ExpiraEm <= agora || !await Seguranca.Elegiveis(usuario).AnyAsync(ct))
            proposta = null;

        if (sugestao.Estado == ProcessandoVida)
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                EXEC ia.usp_FinalizarCreditosConversa @OperacaoId = {operacao}, @UsuarioId = {usuario},
                    @Concluido = {proposta is not null}, @TokensEntrada = {resposta?.TokensEntrada}, @TokensSaida = {resposta?.TokensSaida},
                    @Interrompido = {descartar};
                """, ct);

        var estado = descartar ? DescartadaVida : proposta is null ? FalhouVida : DisponivelVida;
        var expira = agora.Add(RetencaoSugestaoVida);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE ia.SugestoesVida SET Estado = {estado}, Nome = {proposta?.Nome}, Descricao = {proposta?.Descricao},
                FinalizadaEm = {agora}, ExpiraEm = {expira}
            WHERE OperacaoId = {operacao} AND UsuarioId = {usuario};
            """, ct);
        var atualizado = await Sugestoes(usuario).SingleAsync(s => s.OperacaoId == operacao, ct);
        await tx.CommitAsync(ct);
        return (ResultadoSugestaoVida(estado), atualizado);
    }

    private IQueryable<SugestaoVida> Sugestoes(Guid usuario)
        => db.Database.SqlQuery<SugestaoVida>($"""
            SELECT OperacaoId, Estado, Nome, Descricao, CriadaEm, ExpiraEm
            FROM ia.SugestoesVida WHERE UsuarioId = {usuario}
            """);

    private static PropostaVida? InterpretarProposta(string texto)
    {
        using var json = JsonDocument.Parse(texto, new JsonDocumentOptions { MaxDepth = 4 });
        if (json.RootElement.ValueKind != JsonValueKind.Object ||
            !json.RootElement.TryGetProperty("nome", out var nomeJson) || nomeJson.ValueKind != JsonValueKind.String ||
            !json.RootElement.TryGetProperty("descricao", out var descricaoJson) || descricaoJson.ValueKind != JsonValueKind.String)
            return null;

        var nome = nomeJson.GetString()?.Trim();
        var descricao = descricaoJson.GetString()?.Trim();
        return nome is { Length: > 0 and <= 120 } && !nome.Any(char.IsControl) &&
            descricao is { Length: > 0 and <= 1000 } ? new(nome, descricao) : null;
    }

    private static ResultadoGeracaoConversa ResultadoSugestaoVida(string estado) => estado switch
    {
        ProcessandoVida => ResultadoGeracaoConversa.Processando,
        DisponivelVida => ResultadoGeracaoConversa.Sucesso,
        DescartadaVida => ResultadoGeracaoConversa.Interrompida,
        _ => ResultadoGeracaoConversa.Falhou
    };
}
