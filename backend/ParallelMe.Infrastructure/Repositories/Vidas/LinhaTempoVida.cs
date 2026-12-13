using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.Vidas;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Vidas;

public sealed record MarcoPessoal(Guid MarcoId, string Titulo, string? Descricao, DateOnly DataMarco, DateTime AlteradoEm,
    byte[] Versao);
public sealed record ItemLinhaTempo(Guid ItemId, string Tipo, string Titulo, DateOnly Dia);
public sealed record DiaLinhaTempo(DateOnly Dia, int Total);

public sealed class LinhaTempoVida(ParallelMeDbContext db, TimeProvider relogio)
{
    private SegurancaVida Seguranca => new(db);

    public Task<bool> AcessivelAsync(Guid usuario, Guid vida, CancellationToken ct) =>
        Seguranca.VidasAcessiveis(usuario, vida).AnyAsync(ct);

    public Task<List<ItemLinhaTempo>> ItensAsync(Guid usuario, Guid vida, DateOnly de, DateOnly ate, string? tipo, int pagina,
        CancellationToken ct) => Itens(usuario, vida, de, ate, tipo).OrderByDescending(i => i.Dia)
        .ThenBy(i => i.Tipo).ThenBy(i => i.ItemId).Skip((pagina - 1) * 30).Take(30).ToListAsync(ct);

    public Task<List<DiaLinhaTempo>> DiasAsync(Guid usuario, Guid vida, DateOnly de, DateOnly ate, CancellationToken ct) =>
        db.Database.SqlQuery<DiaLinhaTempo>($"""
            SELECT Dia, COUNT(*) AS Total FROM vidas.ItensLinhaTempo
            WHERE VidaId = {vida} AND Dia >= {de} AND Dia <= {ate} AND (Visibilidade = 1 OR UsuarioId = {usuario})
            GROUP BY Dia
            """).Where(_ => Seguranca.VidasAcessiveis(usuario, vida).Any()).OrderBy(g => g.Dia).ToListAsync(ct);

    public Task<List<MarcoPessoal>> ProximosAsync(Guid usuario, Guid vida, CancellationToken ct)
    {
        var hoje = DateOnly.FromDateTime(relogio.GetUtcNow().UtcDateTime);
        return Marcos(usuario, vida).Where(m => m.DataMarco >= hoje).OrderBy(m => m.DataMarco)
            .ThenBy(m => m.MarcoId).Take(20).ToListAsync(ct);
    }

    public Task<List<MarcoPessoal>> ListarMarcosAsync(Guid usuario, Guid vida, int pagina, CancellationToken ct) =>
        Marcos(usuario, vida).OrderByDescending(m => m.DataMarco).ThenBy(m => m.MarcoId)
            .Skip((pagina - 1) * 30).Take(30).ToListAsync(ct);

    public Task<MarcoPessoal?> ObterMarcoAsync(Guid usuario, Guid vida, Guid id, CancellationToken ct) =>
        Marcos(usuario, vida).SingleOrDefaultAsync(m => m.MarcoId == id, ct);

    public Task<ResultadoDecisao> CriarMarcoAsync(Guid usuario, Guid vida, Guid id, string titulo, string? descricao,
        DateOnly data, CancellationToken ct) => GravarAsync(usuario, vida, async () =>
    {
        var linhas = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT vidas.MarcosPessoais (MarcoId, VidaId, UsuarioId, Titulo, Descricao, DataMarco)
            SELECT {id}, {vida}, {usuario}, {titulo}, {descricao}, {data}
            WHERE (SELECT COUNT(*) FROM vidas.MarcosPessoais WHERE VidaId = {vida} AND UsuarioId = {usuario}) < 500;
            """, ct);
        return linhas == 1 ? ResultadoDecisao.Sucesso : ResultadoDecisao.Conflito;
    }, ct);

    public Task<ResultadoDecisao> EditarMarcoAsync(Guid usuario, Guid vida, Guid id, byte[] versao, string titulo,
        string? descricao, DateOnly data, CancellationToken ct) => AlterarAsync(usuario, vida, id, versao, () =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE vidas.MarcosPessoais SET Titulo = {titulo}, Descricao = {descricao}, DataMarco = {data}, AlteradoEm = SYSUTCDATETIME()
            WHERE MarcoId = {id} AND VidaId = {vida} AND UsuarioId = {usuario} AND Versao = {versao};
            """, ct), ct);

    public Task<ResultadoDecisao> ExcluirMarcoAsync(Guid usuario, Guid vida, Guid id, byte[] versao, CancellationToken ct) =>
        AlterarAsync(usuario, vida, id, versao, () => db.Database.ExecuteSqlInterpolatedAsync($"""
            DELETE vidas.MarcosPessoais WHERE MarcoId = {id} AND VidaId = {vida} AND UsuarioId = {usuario} AND Versao = {versao};
            """, ct), ct);

    private Task<ResultadoDecisao> AlterarAsync(Guid usuario, Guid vida, Guid id, byte[] versao, Func<Task<int>> gravar,
        CancellationToken ct) => GravarAsync(usuario, vida, async () =>
    {
        var atual = await ObterMarcoAsync(usuario, vida, id, ct);
        if (atual is null)
            return ResultadoDecisao.NaoEncontrado;
        return atual.Versao.AsSpan().SequenceEqual(versao) && await gravar() == 1
            ? ResultadoDecisao.Sucesso : ResultadoDecisao.Conflito;
    }, ct);

    private async Task<ResultadoDecisao> GravarAsync(Guid usuario, Guid vida, Func<Task<ResultadoDecisao>> gravar, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await Seguranca.BloquearUsuario(usuario, ct) ||
            (await Seguranca.BloquearVida(vida, ct))?.StatusVida != StatusVidaEnum.Ativa ||
            !await Seguranca.Participantes(usuario, vida).AnyAsync(ct))
            return ResultadoDecisao.NaoEncontrado;

        var resultado = await gravar();
        if (resultado == ResultadoDecisao.Sucesso)
            await tx.CommitAsync(ct);
        return resultado;
    }

    private IQueryable<ItemLinhaTempo> Itens(Guid usuario, Guid vida, DateOnly de, DateOnly ate, string? tipo) =>
        db.Database.SqlQuery<ItemLinhaTempo>($"""
            SELECT ItemId, Tipo, Titulo, Dia FROM vidas.ItensLinhaTempo WHERE VidaId = {vida} AND Dia >= {de} AND Dia <= {ate}
                AND ({tipo} IS NULL OR Tipo = {tipo}) AND (Visibilidade = 1 OR UsuarioId = {usuario})
            """).Where(_ => Seguranca.VidasAcessiveis(usuario, vida).Any());

    private IQueryable<MarcoPessoal> Marcos(Guid usuario, Guid vida) =>
        db.Database.SqlQuery<MarcoPessoal>($"""
            SELECT MarcoId, Titulo, Descricao, DataMarco, AlteradoEm, Versao FROM vidas.MarcosPessoais
            WHERE VidaId = {vida} AND UsuarioId = {usuario}
            """).Where(_ => Seguranca.VidasAcessiveis(usuario, vida).Any());
}
