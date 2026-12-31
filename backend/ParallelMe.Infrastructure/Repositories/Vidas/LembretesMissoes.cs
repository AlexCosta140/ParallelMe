using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.Vidas;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Notificacoes;

namespace ParallelMe.Infrastructure.Repositories.Vidas;

public sealed record LembreteMissao(Guid LembreteId, Guid MissaoId, DateTimeOffset AgendadoEm, string Situacao,
    DateTimeOffset? FinalizadoEm, byte[] Versao, string TituloMissao);
public sealed record LembreteVencido(Guid UsuarioId, Guid MissaoId, Guid LembreteId);

public sealed class LembretesMissoes(ParallelMeDbContext db, TimeProvider relogio)
{
    private DateTime Agora => relogio.GetUtcNow().UtcDateTime;
    private SegurancaVida Seguranca => new(db);

    public Task<bool> ExisteMissaoAsync(Guid usuario, Guid missao, CancellationToken ct) =>
        EstadoMissao(usuario, missao).AnyAsync(ct);

    public Task<List<LembreteMissao>> ListarAsync(Guid usuario, Guid missao, int pagina, CancellationToken ct) =>
        DaConta(usuario).Where(l => l.MissaoId == missao).OrderByDescending(l => l.AgendadoEm)
            .ThenBy(l => l.LembreteId).Skip((pagina - 1) * 30).Take(30).ToListAsync(ct);

    public Task<List<LembreteMissao>> ProximosAsync(Guid usuario, int pagina, CancellationToken ct) =>
        DaConta(usuario, somenteAtivas: true).Where(l => l.Situacao == "PENDENTE").OrderBy(l => l.AgendadoEm)
            .ThenBy(l => l.LembreteId).Skip((pagina - 1) * 30).Take(30).ToListAsync(ct);

    public Task<LembreteMissao?> ObterAsync(Guid usuario, Guid missao, Guid id, CancellationToken ct) =>
        DaConta(usuario).SingleOrDefaultAsync(l => l.MissaoId == missao && l.LembreteId == id, ct);

    public Task<ResultadoDecisao> CriarAsync(Guid usuario, Guid missao, Guid id, DateTimeOffset agendado, CancellationToken ct) =>
        GravarAsync(usuario, missao, async () =>
        {
            var agora = Agora;
            if (agendado.UtcDateTime <= agora || agendado.UtcDateTime > agora.AddYears(1))
                return ResultadoDecisao.TransicaoInvalida;

            var itens = await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT usuarios.LembretesMissoes (LembreteId, MissaoId, AgendadoEm)
                SELECT {id}, {missao}, {agendado.UtcDateTime}
                WHERE (SELECT COUNT(*) FROM usuarios.LembretesMissoes WHERE MissaoId = {missao} AND Situacao = 'PENDENTE') < 10;
                """, ct);
            return itens == 1 ? ResultadoDecisao.Sucesso : ResultadoDecisao.Conflito;
        }, ct);

    public Task<ResultadoDecisao> AlterarAsync(Guid usuario, Guid missao, Guid id, byte[] versao, DateTimeOffset? agendado,
        CancellationToken ct) => GravarAsync(usuario, missao, async () =>
    {
        var atual = await ObterAsync(usuario, missao, id, ct);
        if (atual is null)
            return ResultadoDecisao.NaoEncontrado;
        if (!atual.Versao.AsSpan().SequenceEqual(versao))
            return ResultadoDecisao.Conflito;
        var agora = Agora;
        if (atual.Situacao != "PENDENTE" ||
            (agendado is DateTimeOffset data && (data.UtcDateTime <= agora || data.UtcDateTime > agora.AddYears(1))))
            return ResultadoDecisao.TransicaoInvalida;

        var nova = agendado?.UtcDateTime;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE usuarios.LembretesMissoes SET AgendadoEm = COALESCE({nova}, AgendadoEm),
                Situacao = CASE WHEN {nova} IS NULL THEN 'CANCELADO' ELSE 'PENDENTE' END,
                FinalizadoEm = CASE WHEN {nova} IS NULL THEN {agora} END
            WHERE LembreteId = {id} AND MissaoId = {missao};
            """, ct);
        return ResultadoDecisao.Sucesso;
    }, ct, exigirAtiva: agendado.HasValue);

    public Task<List<LembreteVencido>> VencidosAsync(CancellationToken ct) =>
        db.Database.SqlQuery<LembreteVencido>($"""
            SELECT TOP (40) m.UsuarioId, l.MissaoId, l.LembreteId FROM usuarios.LembretesMissoes l
            JOIN usuarios.MissoesReais m ON m.MissaoId = l.MissaoId
            WHERE l.Situacao = 'PENDENTE' AND l.AgendadoEm <= {Agora}
            ORDER BY l.AgendadoEm, l.LembreteId
            """).ToListAsync(ct);

    public async Task ProcessarAsync(LembreteVencido vencido, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var elegivel = await Seguranca.BloquearUsuario(vencido.UsuarioId, ct);
        var agora = Agora;
        var pendente = await db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] FROM usuarios.LembretesMissoes l JOIN usuarios.MissoesReais m ON m.MissaoId = l.MissaoId
            WHERE m.UsuarioId = {vencido.UsuarioId} AND l.MissaoId = {vencido.MissaoId} AND l.LembreteId = {vencido.LembreteId}
                AND l.Situacao = 'PENDENTE' AND l.AgendadoEm <= {agora}
            """).AnyAsync(ct);
        if (!pendente)
            return;

        const string tipo = "LEMBRETE_MISSAO";
        var chave = $"missao:lembrete:{vencido.LembreteId:N}";
        var estado = elegivel ? await EstadoMissao(vencido.UsuarioId, vencido.MissaoId).SingleOrDefaultAsync(ct) : null;
        if (estado is 1 or 2 && await db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] FROM notificacoes.PreferenciasCanal({vencido.UsuarioId}, 'APP')
            WHERE Tipo = {tipo} AND Efetiva = 1
            """).AnyAsync(ct))
            await NotificacaoInterna.CriarAsync(db, vencido.UsuarioId, tipo, "Lembrete de missão",
                "Você tem uma missão agendada. Confira em Missões Reais.", chave, ct,
                "MISSAO", vencido.MissaoId);

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE usuarios.LembretesMissoes SET Situacao = CASE WHEN EXISTS (
                SELECT 1 FROM notificacoes.Notificacoes WHERE UsuarioId = {vencido.UsuarioId} AND ChaveIdempotencia = {chave}
            ) THEN 'ENTREGUE' ELSE 'IGNORADO' END, FinalizadoEm = {agora}
            WHERE MissaoId = {vencido.MissaoId} AND LembreteId = {vencido.LembreteId} AND Situacao = 'PENDENTE';
            """, ct);
        await tx.CommitAsync(ct);
    }

    private async Task<ResultadoDecisao> GravarAsync(Guid usuario, Guid missao, Func<Task<ResultadoDecisao>> gravar,
        CancellationToken ct, bool exigirAtiva = true)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await Seguranca.BloquearUsuario(usuario, ct))
            return ResultadoDecisao.NaoEncontrado;
        var estado = await EstadoMissao(usuario, missao).SingleOrDefaultAsync(ct);
        if (estado is null)
            return ResultadoDecisao.NaoEncontrado;
        if (exigirAtiva && estado is not (1 or 2))
            return ResultadoDecisao.TransicaoInvalida;
        var resultado = await gravar();
        if (resultado == ResultadoDecisao.Sucesso)
            await tx.CommitAsync(ct);
        return resultado;
    }

    private IQueryable<byte?> EstadoMissao(Guid usuario, Guid missao) =>
        db.Database.SqlQuery<byte?>($"""
            SELECT StatusMissao AS [Value] FROM usuarios.MissoesReais WHERE UsuarioId = {usuario} AND MissaoId = {missao}
            """).Where(_ => Seguranca.Elegiveis(usuario).Any());

    private IQueryable<LembreteMissao> DaConta(Guid usuario, bool somenteAtivas = false) =>
        db.Database.SqlQuery<LembreteMissao>($"""
            SELECT l.LembreteId, l.MissaoId, TODATETIMEOFFSET(l.AgendadoEm, '+00:00') AS AgendadoEm, l.Situacao,
                TODATETIMEOFFSET(l.FinalizadoEm, '+00:00') AS FinalizadoEm, l.Versao, m.Titulo AS TituloMissao
            FROM usuarios.LembretesMissoes l JOIN usuarios.MissoesReais m ON m.MissaoId = l.MissaoId
            WHERE m.UsuarioId = {usuario} AND ({somenteAtivas} = 0 OR m.StatusMissao IN (1,2))
            """).Where(_ => Seguranca.Elegiveis(usuario).Any());
}
