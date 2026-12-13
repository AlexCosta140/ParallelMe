using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Usuarios;
using ParallelMe.Application.DTOs.IA;
using ParallelMe.Application.Exceptions;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Usuarios;
using ParallelMe.Infrastructure.Repositories.Vidas;
using static ParallelMe.Application.DTOs.IA.ResultadoGeracaoConversa;

namespace ParallelMe.Infrastructure.Repositories.IA;

public sealed record AvatarPrivado(Guid OperacaoId, string Estilo, string Estado, DateTime ExpiraEm);
public sealed record LeituraAvatar(AvatarPrivado Avatar, byte[]? Imagem);
public sealed record OpcoesAvatar(bool Disponivel, bool TemFoto, long? CreditosPorGeracao, string[] Estilos);

public sealed class AvataresPrivados(ParallelMeDbContext db, IFotoPerfil fotos, IProvedorAvatares provedor)
{
    private const string ProcessandoAvatar = "PROCESSANDO";
    private const string DisponivelAvatar = "DISPONIVEL";
    private const string FalhouAvatar = "FALHOU";
    private const string DescartadoAvatar = "DESCARTADO";
    private SegurancaVida Seguranca => new(db);

    private sealed record ConfiguracaoAvatar(Guid CicloCreditoId, Guid FuncaoId, Guid ModeloId, string CodigoModelo,
        int VersaoConfiguracao, long? Creditos);
    private sealed record AvatarVencido(Guid UsuarioId, Guid VidaId, Guid OperacaoId);

    public async Task<(ResultadoGeracaoConversa Resultado, AvatarPrivado? Avatar)> GerarAsync(Guid usuario, Guid vida,
        Guid operacao, string estilo, CancellationToken ct)
    {
        if (!await Seguranca.VidasAcessiveis(usuario, vida).AnyAsync(ct))
            return (NaoEncontrada, null);

        var existente = await EstadoAsync(usuario, vida, operacao, ct);
        if (existente is not null)
            return Repetir(existente, estilo);
        if (!provedor.Disponivel)
            return (Indisponivel, null);

        var foto = await fotos.ObterAsync(usuario, usuario, ct);
        if (foto is null)
            return (Conflito, null);

        ConfiguracaoAvatar config;
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            if (!await Seguranca.BloquearUsuario(usuario, ct) ||
                (await Seguranca.BloquearVida(vida, ct))?.StatusVida != StatusVidaEnum.Ativa)
                return (NaoEncontrada, null);
            var papel = await Seguranca.Participantes(usuario, vida).Select(p => (PapelParticipanteVidaEnum?)p.Papel)
                .SingleOrDefaultAsync(ct);
            if (papel is null)
                return (NaoEncontrada, null);
            if (papel == PapelParticipanteVidaEnum.Leitor)
                return (Proibida, null);
            existente = await EstadoAsync(usuario, vida, operacao, ct);
            if (existente is not null)
                return Repetir(existente, estilo);

            var agora = DateTime.UtcNow;
            var ativos = await db.Database.SqlQuery<int>($"""
                SELECT COUNT(*) AS [Value] FROM ia.AvataresPrivados
                WHERE UsuarioId = {usuario} AND Estado = 'DISPONIVEL' AND ExpiraEm > {agora}
                """).SingleAsync(ct);
            if (ativos >= 5)
                return (Conflito, null);
            var configuracao = await ConfiguracaoAsync(usuario, ct);
            if (configuracao is null || configuracao.Creditos is null or < 1 or > 1000000)
                return (Indisponivel, null);
            config = configuracao;

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                EXEC ia.usp_ReservarCreditos @OperacaoId = {operacao}, @UsuarioId = {usuario},
                    @CicloCreditoId = {config.CicloCreditoId}, @FuncaoId = {config.FuncaoId}, @ModeloId = {config.ModeloId},
                    @VersaoConfiguracao = {config.VersaoConfiguracao}, @CreditosReservados = {config.Creditos.Value};
                INSERT ia.AvataresPrivados (OperacaoId, UsuarioId, VidaId, Estilo, Estado, ExpiraEm)
                VALUES ({operacao}, {usuario}, {vida}, {estilo}, 'PROCESSANDO', {agora.AddMinutes(3)});
                """, ct);
            await tx.CommitAsync(ct);
        }
        catch (SqlException ex) when (ex.Number is 50013 or 50014 or 50015)
        {
            return (SaldoInsuficiente, null);
        }
        catch (SqlException ex) when (ex.Number is 50011 or 2601 or 2627)
        {
            return (Conflito, null);
        }
        catch (SqlException ex) when (ex.Number == 50012)
        {
            return (Indisponivel, null);
        }

        byte[]? imagem = null;
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limite.CancelAfter(TimeSpan.FromSeconds(100));
        try
        {
            var gerada = await provedor.GerarAsync(config.CodigoModelo, estilo, foto, limite.Token);
            if (gerada.Length <= IFotoPerfil.LimiteBytes && FotosPerfil.IdentificarTipo(gerada) == "image/png")
                imagem = gerada;
        }
        catch (Exception ex) when (ex is ParametroSistemaIndisponivelException or OperationCanceledException)
        {
            // Finaliza a reserva em uma transação independente da conexão HTTP.
        }

        using var fechamento = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var avatar = await FinalizarAsync(usuario, vida, operacao, imagem, descartar: false, vencido: false, fechamento.Token);
        return avatar is null ? (NaoEncontrada, null) : (Resultado(avatar.Estado), avatar);
    }

    public async Task<List<AvatarPrivado>?> ListarAsync(Guid usuario, Guid vida, int pagina, CancellationToken ct)
    {
        var acesso = Seguranca.VidasAcessiveis(usuario, vida);
        if (!await acesso.AnyAsync(ct))
            return null;
        return await db.Database.SqlQuery<AvatarPrivado>($"""
            SELECT OperacaoId, Estilo, Estado, ExpiraEm FROM ia.AvataresPrivados
            WHERE UsuarioId = {usuario} AND VidaId = {vida} AND Estado <> 'DESCARTADO' AND ExpiraEm > SYSUTCDATETIME()
            """).Where(_ => acesso.Any()).OrderByDescending(a => a.ExpiraEm).ThenBy(a => a.OperacaoId)
            .Skip((pagina - 1) * 25).Take(25).ToListAsync(ct);
    }

    public async Task<OpcoesAvatar?> OpcoesAsync(Guid usuario, Guid vida, CancellationToken ct)
    {
        if (!await Seguranca.VidasAcessiveis(usuario, vida).AnyAsync(ct))
            return null;
        var podeCriar = await Seguranca.Participantes(usuario, vida)
            .AnyAsync(p => p.Papel == PapelParticipanteVidaEnum.Proprietario || p.Papel == PapelParticipanteVidaEnum.Editor, ct);
        var config = podeCriar && provedor.Disponivel ? await ConfiguracaoAsync(usuario, ct) : null;
        var temFoto = await db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] FROM usuarios.FotosPerfil WHERE UsuarioId = {usuario}
            """).AnyAsync(ct);
        var creditos = config?.Creditos is >= 1 and <= 1000000 ? config.Creditos : null;
        return new(creditos.HasValue, temFoto, creditos, ["ILUSTRACAO", "AQUARELA", "QUADRINHOS"]);
    }

    public async Task<LeituraAvatar?> LerAsync(Guid usuario, Guid vida, Guid operacao, CancellationToken ct)
    {
        var avatar = await Estados(usuario, vida, operacao).Where(a => a.ExpiraEm > DateTime.UtcNow)
            .Where(_ => Seguranca.VidasAcessiveis(usuario, vida).Any()).SingleOrDefaultAsync(ct);
        if (avatar is null)
            return null;

        var imagem = avatar.Estado == DisponivelAvatar
            ? await db.Database.SqlQuery<byte[]>($"""
                SELECT Imagem AS [Value] FROM ia.AvataresPrivados WHERE UsuarioId = {usuario} AND VidaId = {vida}
                AND OperacaoId = {operacao} AND ExpiraEm > SYSUTCDATETIME() AND Estado = 'DISPONIVEL'
                """).Where(_ => Seguranca.VidasAcessiveis(usuario, vida).Any()).SingleOrDefaultAsync(ct)
            : null;
        return avatar.Estado == DisponivelAvatar && imagem is null ? null : new(avatar, imagem);
    }

    public async Task<bool> DescartarAsync(Guid usuario, Guid vida, Guid operacao, CancellationToken ct) =>
        await FinalizarAsync(usuario, vida, operacao, null, descartar: true, vencido: false, ct) is not null;

    public async Task ExpirarAsync(CancellationToken ct)
    {
        var itens = await db.Database.SqlQueryRaw<AvatarVencido>("""
            SELECT TOP (25) a.UsuarioId, a.VidaId, a.OperacaoId FROM ia.AvataresPrivados a
            LEFT JOIN vidas.Vidas v ON v.VidaId = a.VidaId
            LEFT JOIN usuarios.Usuarios u ON u.UsuarioId = a.UsuarioId
            LEFT JOIN vidas.Participantes p ON p.VidaId = a.VidaId AND p.UsuarioId = a.UsuarioId AND p.StatusParticipacao = 1
            WHERE a.Estado IN ('PROCESSANDO','DISPONIVEL')
                AND (a.ExpiraEm <= SYSUTCDATETIME() OR v.VidaId IS NULL OR v.StatusVida <> 1 OR u.StatusConta <> 2
                    OR p.ParticipanteId IS NULL)
            ORDER BY a.ExpiraEm, a.OperacaoId
            """).ToListAsync(ct);
        foreach (var item in itens)
            await FinalizarAsync(item.UsuarioId, item.VidaId, item.OperacaoId, null, descartar: true, vencido: true, ct);

        await db.Database.ExecuteSqlRawAsync("""
            DELETE TOP (100) FROM ia.AvataresPrivados
            WHERE Estado IN ('FALHOU','DESCARTADO') AND ExpiraEm <= SYSUTCDATETIME();
            """, ct);
    }

    private async Task<AvatarPrivado?> FinalizarAsync(Guid usuario, Guid vida, Guid operacao, byte[]? imagem,
        bool descartar, bool vencido, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] FROM usuarios.Usuarios WITH (UPDLOCK,HOLDLOCK) WHERE UsuarioId = {usuario}
            """).AnyAsync(ct))
            return null;

        var atual = await EstadoAsync(usuario, vida, operacao, ct);
        if (atual is null)
            return null;
        var agora = DateTime.UtcNow;
        if (atual.Estado == DescartadoAvatar || (!descartar && atual.Estado != ProcessandoAvatar))
            return atual;
        var acesso = await Seguranca.VidasAcessiveis(usuario, vida).AnyAsync(ct);
        if (vencido && atual.ExpiraEm > agora && acesso)
            return atual;

        if (!acesso || descartar || atual.ExpiraEm <= agora)
            imagem = null;
        if (atual.Estado == ProcessandoAvatar)
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                EXEC ia.usp_FinalizarCreditosConversa @OperacaoId = {operacao}, @UsuarioId = {usuario},
                    @Concluido = {imagem is not null}, @Interrompido = {descartar};
                """, ct);

        var estado = descartar ? DescartadoAvatar : imagem is null ? FalhouAvatar : DisponivelAvatar;
        var expira = agora.AddDays(7);
        var imagemSql = new SqlParameter("@imagemAvatar", System.Data.SqlDbType.VarBinary, -1)
        {
            Value = (object?)imagem ?? DBNull.Value
        };
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE ia.AvataresPrivados SET Estado = {estado}, Imagem = {imagemSql}, ExpiraEm = {expira}
            WHERE UsuarioId = {usuario} AND VidaId = {vida} AND OperacaoId = {operacao};
            """, ct);
        await tx.CommitAsync(ct);
        return atual with { Estado = estado, ExpiraEm = expira };
    }

    private Task<AvatarPrivado?> EstadoAsync(Guid usuario, Guid vida, Guid operacao, CancellationToken ct) =>
        Estados(usuario, vida, operacao).SingleOrDefaultAsync(ct);

    private IQueryable<AvatarPrivado> Estados(Guid usuario, Guid vida, Guid operacao) =>
        db.Database.SqlQuery<AvatarPrivado>($"""
            SELECT OperacaoId, Estilo, Estado, ExpiraEm FROM ia.AvataresPrivados
            WHERE UsuarioId = {usuario} AND VidaId = {vida} AND OperacaoId = {operacao}
            """);

    private static (ResultadoGeracaoConversa, AvatarPrivado?) Repetir(AvatarPrivado atual, string estilo) =>
        atual.Estilo != estilo ? (Conflito, null)
            : atual.ExpiraEm <= DateTime.UtcNow ? (NaoEncontrada, null)
            : (Resultado(atual.Estado), atual);

    private static ResultadoGeracaoConversa Resultado(string estado) => estado switch
    {
        ProcessandoAvatar => Processando,
        DisponivelAvatar => Sucesso,
        FalhouAvatar => Falhou,
        _ => Interrompida
    };

    private async Task<ConfiguracaoAvatar?> ConfiguracaoAsync(Guid usuario, CancellationToken ct)
    {
        var opcoes = await db.Database.SqlQuery<ConfiguracaoAvatar>($"""
            SELECT ciclo.CicloCreditoId, f.FuncaoId, m.ModeloId, m.CodigoModelo, p.VersaoConfiguracao,
                TRY_CONVERT(bigint, JSON_VALUE(p.ParametrosJson, '$.creditosPorResposta')) AS Creditos
            FROM ia.CiclosCreditos ciclo
            JOIN ia.ConfiguracoesPlano p ON p.CodigoPlano = ciclo.CodigoPlano AND p.Ativa = 1
            JOIN ia.Funcoes f ON f.FuncaoId = p.FuncaoId AND f.Codigo = 'AVATAR' AND f.Ativa = 1
            JOIN ia.Modelos m ON m.ModeloId = p.ModeloId AND m.Ativo = 1 AND m.SuportaImagem = 1
            JOIN ia.Provedores prov ON prov.ProvedorId = m.ProvedorId AND prov.Ativo = 1 AND prov.Codigo = 'OPENAI'
            JOIN assinaturas.Assinaturas a ON a.UsuarioId = ciclo.UsuarioId AND a.StatusAssinatura = 'ATIVA'
            JOIN assinaturas.Planos plano ON plano.PlanoId = a.PlanoId AND plano.CodigoPlano = ciclo.CodigoPlano
            WHERE ciclo.UsuarioId = {usuario} AND ciclo.StatusCiclo = 'ATIVO' AND ciclo.DataInicio <= SYSUTCDATETIME()
                AND ciclo.DataFim > SYSUTCDATETIME() AND a.DataInicioVigencia <= SYSUTCDATETIME()
                AND a.DataFimPeriodoAtual > SYSUTCDATETIME()
                AND (a.DataCancelamentoEfetivo IS NULL OR a.DataCancelamentoEfetivo > SYSUTCDATETIME())
            """).Take(2).ToListAsync(ct);
        return opcoes.Count == 1 ? opcoes[0] : null;
    }
}
