using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.Vidas;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Vidas;

public sealed record EtapaMissao(Guid EtapaId, Guid MissaoId, string Titulo, int Ordem, DateOnly? Prazo,
    DateTime CriadaEm, DateTime? ConcluidaEm, byte[] VersaoRegistro);
public sealed record ProgressoMissao(int Total, int Concluidas, int Vencidas);
public sealed record ResumoMissoes(int Pendentes, int EmAndamento, int Concluidas, int Canceladas, int Vencidas);

public sealed class EtapasMissao(ParallelMeDbContext db)
{
    private SegurancaVida Seguranca => new(db);
    private const int TamanhoPagina = 30;

    public Task<bool> PodeConsultarAsync(Guid usuario, Guid missao, CancellationToken ct) =>
        Missoes(usuario, missao).AnyAsync(ct);

    public Task<List<EtapaMissao>> ListarAsync(Guid usuario, Guid missao, bool? concluida, int pagina, CancellationToken ct) =>
        Etapas(usuario, missao).Where(e => concluida == null || (e.ConcluidaEm != null) == concluida)
            .OrderBy(e => e.Ordem).ThenBy(e => e.EtapaId).Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);

    public Task<EtapaMissao?> ObterAsync(Guid usuario, Guid missao, Guid etapa, CancellationToken ct) =>
        Etapas(usuario, missao).SingleOrDefaultAsync(e => e.EtapaId == etapa, ct);

    public Task<ProgressoMissao?> ProgressoAsync(Guid usuario, Guid missao, CancellationToken ct)
    {
        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);
        var etapas = Etapas(usuario, missao);
        return Missoes(usuario, missao).Select(_ => new ProgressoMissao(etapas.Count(),
            etapas.Count(e => e.ConcluidaEm != null),
            etapas.Count(e => e.ConcluidaEm == null && e.Prazo < hoje))).SingleOrDefaultAsync(ct);
    }

    public Task<ResultadoDecisao> CriarAsync(Guid usuario, Guid missao, Guid etapa, string titulo, int ordem,
        DateOnly? prazo, CancellationToken ct) => GravarAsync(usuario, missao, async () =>
    {
        var atual = await ObterAsync(usuario, missao, etapa, ct);
        if (atual is not null)
            return atual.Titulo == titulo && atual.Ordem == ordem && atual.Prazo == prazo
                ? ResultadoDecisao.Sucesso : ResultadoDecisao.Conflito;

        var linhas = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT usuarios.EtapasMissao (EtapaId, MissaoId, Titulo, Ordem, Prazo)
            SELECT {etapa}, {missao}, {titulo}, {ordem}, {prazo}
            WHERE NOT EXISTS (SELECT 1 FROM usuarios.EtapasMissao WITH (UPDLOCK,HOLDLOCK) WHERE EtapaId = {etapa})
                AND (SELECT COUNT(*) FROM usuarios.EtapasMissao WHERE MissaoId = {missao}) < 200;
            """, ct);
        return linhas == 1 ? ResultadoDecisao.Sucesso : ResultadoDecisao.Conflito;
    }, ct);

    public Task<ResultadoDecisao> EditarAsync(Guid usuario, Guid missao, Guid etapa, byte[] versao, string titulo,
        int ordem, DateOnly? prazo, CancellationToken ct) =>
        AlterarAsync(usuario, missao, etapa, versao, () => db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE usuarios.EtapasMissao SET Titulo = {titulo}, Ordem = {ordem}, Prazo = {prazo}
            WHERE MissaoId = {missao} AND EtapaId = {etapa} AND VersaoRegistro = {versao};
            """, ct), ct);

    public Task<ResultadoDecisao> ConcluirAsync(Guid usuario, Guid missao, Guid etapa, byte[] versao, bool concluida,
        CancellationToken ct) =>
        AlterarAsync(usuario, missao, etapa, versao, () => db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE usuarios.EtapasMissao
            SET ConcluidaEm = CASE WHEN {concluida} = 1 THEN COALESCE(ConcluidaEm, SYSUTCDATETIME()) ELSE NULL END
            WHERE MissaoId = {missao} AND EtapaId = {etapa} AND VersaoRegistro = {versao};
            """, ct), ct);

    public Task<ResultadoDecisao> RemoverAsync(Guid usuario, Guid missao, Guid etapa, byte[] versao, CancellationToken ct) =>
        AlterarAsync(usuario, missao, etapa, versao, () => db.Database.ExecuteSqlInterpolatedAsync($"""
            DELETE usuarios.EtapasMissao WHERE MissaoId = {missao} AND EtapaId = {etapa} AND VersaoRegistro = {versao};
            """, ct), ct);

    public Task<ResultadoDecisao> EditarMissaoAsync(Guid usuario, Guid missao, byte[] versao, string titulo,
        string acao, DateOnly? prazo, CancellationToken ct) => GravarAsync(usuario, missao, async () =>
    {
        var linhas = await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE usuarios.MissoesReais SET Titulo = {titulo}, AcaoPlanejada = {acao}, Prazo = {prazo},
                DataAlteracao = SYSUTCDATETIME()
            WHERE UsuarioId = {usuario} AND MissaoId = {missao} AND VersaoRegistro = {versao};
            """, ct);
        return linhas == 1 ? ResultadoDecisao.Sucesso : ResultadoDecisao.Conflito;
    }, ct);

    public async Task<ResultadoDecisao> ExcluirMissaoAsync(Guid usuario, Guid missao, byte[] versao, CancellationToken ct)
    {
        Seguranca.ValidarTransacao();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await Seguranca.BloquearUsuario(usuario, ct) || !await Missoes(usuario, missao).AnyAsync(ct))
            return ResultadoDecisao.NaoEncontrado;

        var linhas = await db.Database.ExecuteSqlInterpolatedAsync($"""
            DELETE usuarios.MissoesReais
            WHERE UsuarioId = {usuario} AND MissaoId = {missao} AND VersaoRegistro = {versao};
            """, ct);
        if (linhas != 1)
            return ResultadoDecisao.Conflito;
        await tx.CommitAsync(ct);
        return ResultadoDecisao.Sucesso;
    }

    public Task<ResumoMissoes> ResumoAsync(Guid usuario, CancellationToken ct)
    {
        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);
        return db.Database.SqlQuery<ResumoMissoes>($"""
            SELECT COUNT(CASE WHEN StatusMissao = 1 THEN 1 END) AS Pendentes,
                COUNT(CASE WHEN StatusMissao = 2 THEN 1 END) AS EmAndamento,
                COUNT(CASE WHEN StatusMissao = 3 THEN 1 END) AS Concluidas,
                COUNT(CASE WHEN StatusMissao = 4 THEN 1 END) AS Canceladas,
                COUNT(CASE WHEN StatusMissao IN (1,2) AND Prazo < {hoje} THEN 1 END) AS Vencidas
            FROM usuarios.MissoesReais WHERE UsuarioId = {usuario}
                AND EXISTS (SELECT 1 FROM usuarios.Usuarios WHERE UsuarioId = {usuario} AND StatusConta = 2)
            """).SingleAsync(ct);
    }

    private Task<ResultadoDecisao> AlterarAsync(Guid usuario, Guid missao, Guid etapa, byte[] versao,
        Func<Task<int>> atualizar, CancellationToken ct) => GravarAsync(usuario, missao, async () =>
    {
        var atual = await ObterAsync(usuario, missao, etapa, ct);
        if (atual is null)
            return ResultadoDecisao.NaoEncontrado;
        if (!atual.VersaoRegistro.AsSpan().SequenceEqual(versao))
            return ResultadoDecisao.Conflito;
        return await atualizar() == 1 ? ResultadoDecisao.Sucesso : ResultadoDecisao.Conflito;
    }, ct);

    private async Task<ResultadoDecisao> GravarAsync(Guid usuario, Guid missao, Func<Task<ResultadoDecisao>> gravar,
        CancellationToken ct)
    {
        Seguranca.ValidarTransacao();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await Seguranca.BloquearUsuario(usuario, ct))
            return ResultadoDecisao.NaoEncontrado;

        var status = await Missoes(usuario, missao).Select(s => (byte?)s).SingleOrDefaultAsync(ct);
        if (status is null)
            return ResultadoDecisao.NaoEncontrado;
        if (status is not (1 or 2))
            return ResultadoDecisao.TransicaoInvalida;

        var resultado = await gravar();
        if (resultado == ResultadoDecisao.Sucesso)
            await tx.CommitAsync(ct);
        return resultado;
    }

    private IQueryable<byte> Missoes(Guid usuario, Guid missao) =>
        db.Database.SqlQuery<byte>($"""
            SELECT StatusMissao AS [Value] FROM usuarios.MissoesReais
            WHERE UsuarioId = {usuario} AND MissaoId = {missao}
            """).Where(_ => Seguranca.Elegiveis(usuario).Any());

    private IQueryable<EtapaMissao> Etapas(Guid usuario, Guid missao) =>
        db.Database.SqlQuery<EtapaMissao>($"""
            SELECT EtapaId, MissaoId, Titulo, Ordem, Prazo, CriadaEm, ConcluidaEm, VersaoRegistro
            FROM usuarios.EtapasMissao WHERE MissaoId = {missao}
            """).Where(_ => Missoes(usuario, missao).Any());
}
