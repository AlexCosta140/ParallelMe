using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.Vidas;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Vidas;

public sealed record ColecaoPrivada(Guid ColecaoId, string Nome, string? Descricao, DateTime AlteradaEm, byte[] Versao);
public sealed record ItemColecaoPrivada(string Tipo, Guid ConteudoId, string Titulo, int Ordem, DateTime AdicionadoEm);

public sealed class ColecoesPrivadas(ParallelMeDbContext db)
{
    private const int TamanhoPagina = 30;
    private SegurancaVida Seguranca => new(db);

    public Task<bool> VidaAcessivelAsync(Guid usuario, Guid vida, CancellationToken ct) =>
        Seguranca.VidasAcessiveis(usuario, vida).AnyAsync(ct);

    public Task<List<ColecaoPrivada>> ListarAsync(Guid usuario, Guid vida, int pagina, CancellationToken ct,
        string? nome = null, bool recentes = false)
    {
        var consulta = Colecoes(usuario, vida);
        if (!string.IsNullOrWhiteSpace(nome))
        {
            var termo = nome.Trim();
            consulta = consulta.Where(c => c.Nome.Contains(termo));
        }

        return recentes
            ? consulta.OrderByDescending(c => c.AlteradaEm).ThenBy(c => c.ColecaoId)
                .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct)
            : Paginar(consulta, pagina).ToListAsync(ct);
    }

    public Task<ColecaoPrivada?> ObterAsync(Guid usuario, Guid vida, Guid id, CancellationToken ct) =>
        Colecoes(usuario, vida).SingleOrDefaultAsync(c => c.ColecaoId == id, ct);

    public async Task<List<ItemColecaoPrivada>?> ItensAsync(Guid usuario, Guid vida, Guid id, int pagina, CancellationToken ct, string? tipo = null)
    {
        if (await ObterAsync(usuario, vida, id, ct) is null)
            return null;
        return await Itens(usuario, vida, id).Where(i => tipo == null || i.Tipo == tipo).OrderBy(i => i.Ordem).ThenBy(i => i.Tipo).ThenBy(i => i.ConteudoId)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);
    }

    public Task<ItemColecaoPrivada?> ItemAsync(Guid usuario, Guid vida, Guid id, string tipo, Guid conteudo, CancellationToken ct) =>
        Itens(usuario, vida, id).SingleOrDefaultAsync(i => i.Tipo == tipo && i.ConteudoId == conteudo, ct);

    public async Task<List<ColecaoPrivada>?> ColecoesDoItemAsync(Guid usuario, Guid vida, string tipo, Guid conteudo, int pagina,
        CancellationToken ct)
    {
        if (!await VidaAcessivelAsync(usuario, vida, ct) || !await ConteudoVisivelAsync(usuario, vida, tipo, conteudo, ct))
            return null;

        var membros = db.Database.SqlQuery<Guid>($"""
            SELECT i.ColecaoId AS [Value] FROM vidas.ItensColecaoPrivada i JOIN vidas.ColecoesPrivadas c ON c.ColecaoId = i.ColecaoId
            JOIN vidas.ConteudosColecionaveis v ON v.VidaId = c.VidaId AND v.Tipo = i.Tipo AND v.ConteudoId = i.ConteudoId
            WHERE c.UsuarioId = {usuario} AND c.VidaId = {vida} AND i.Tipo = {tipo} AND i.ConteudoId = {conteudo}
                AND (v.Visibilidade = 1 OR v.CriadoPorUsuarioId = {usuario})
            """);
        return await Paginar(Colecoes(usuario, vida).Where(c => membros.Contains(c.ColecaoId)), pagina).ToListAsync(ct);
    }

    public Task<ResultadoDecisao> CriarAsync(Guid usuario, Guid vida, Guid id, string nome, string? descricao, CancellationToken ct) =>
        GravarAsync(usuario, vida, async () =>
        {
            var linhas = await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT vidas.ColecoesPrivadas (ColecaoId, VidaId, UsuarioId, Nome, Descricao)
                SELECT {id}, {vida}, {usuario}, {nome}, {descricao}
                WHERE (SELECT COUNT(*) FROM vidas.ColecoesPrivadas WHERE UsuarioId = {usuario} AND VidaId = {vida}) < 100;
                """, ct);
            return linhas == 1 ? ResultadoDecisao.Sucesso : ResultadoDecisao.Conflito;
        }, ct);

    public Task<ResultadoDecisao> EditarAsync(Guid usuario, Guid vida, Guid id, byte[] versao, string nome,
        string? descricao, CancellationToken ct) => AlterarColecaoAsync(usuario, vida, id, versao,
        () => db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE vidas.ColecoesPrivadas SET Nome = {nome}, Descricao = {descricao}, AlteradaEm = SYSUTCDATETIME()
            WHERE ColecaoId = {id} AND UsuarioId = {usuario} AND VidaId = {vida} AND Versao = {versao};
            """, ct), ct);

    public Task<ResultadoDecisao> ExcluirAsync(Guid usuario, Guid vida, Guid id, byte[] versao, CancellationToken ct) =>
        AlterarColecaoAsync(usuario, vida, id, versao, () => db.Database.ExecuteSqlInterpolatedAsync($"""
            DELETE vidas.ColecoesPrivadas WHERE ColecaoId = {id} AND UsuarioId = {usuario} AND VidaId = {vida} AND Versao = {versao};
            """, ct), ct);

    public Task<ResultadoDecisao> VincularAsync(Guid usuario, Guid vida, Guid id, string tipo, Guid conteudo, int ordem,
        CancellationToken ct, bool preservarOrdem = false, int? ordemEsperada = null) => GravarAsync(usuario, vida, async () =>
    {
        if (await ObterAsync(usuario, vida, id, ct) is null || !await ConteudoVisivelAsync(usuario, vida, tipo, conteudo, ct))
            return ResultadoDecisao.NaoEncontrado;

        if (ordemEsperada is int anterior)
        {
            var atualizados = await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE vidas.ItensColecaoPrivada SET Ordem = {ordem}
                WHERE ColecaoId = {id} AND Tipo = {tipo} AND ConteudoId = {conteudo} AND Ordem = {anterior};
                """, ct);
            return atualizados == 1 ? ResultadoDecisao.Sucesso : ResultadoDecisao.Conflito;
        }

        if (preservarOrdem && await ItemAsync(usuario, vida, id, tipo, conteudo, ct) is not null)
            return ResultadoDecisao.Sucesso;

        var linhas = await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE vidas.ItensColecaoPrivada SET Ordem = {ordem} WHERE ColecaoId = {id} AND Tipo = {tipo} AND ConteudoId = {conteudo};
            IF @@ROWCOUNT = 0
                INSERT vidas.ItensColecaoPrivada (ColecaoId, Tipo, ConteudoId, Ordem)
                SELECT {id}, {tipo}, {conteudo}, {ordem}
                WHERE (SELECT COUNT(*) FROM vidas.ItensColecaoPrivada WHERE ColecaoId = {id}) < 200;
            """, ct);
        return linhas == 1 ? ResultadoDecisao.Sucesso : ResultadoDecisao.Conflito;
    }, ct);

    public Task<ResultadoDecisao> RemoverAsync(Guid usuario, Guid vida, Guid id, string tipo, Guid conteudo, CancellationToken ct) =>
        GravarAsync(usuario, vida, async () =>
        {
            if (await ObterAsync(usuario, vida, id, ct) is null)
                return ResultadoDecisao.NaoEncontrado;

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE vidas.ItensColecaoPrivada WHERE ColecaoId = {id} AND Tipo = {tipo} AND ConteudoId = {conteudo};
                """, ct);
            return ResultadoDecisao.Sucesso;
        }, ct);

    private Task<ResultadoDecisao> AlterarColecaoAsync(Guid usuario, Guid vida, Guid id, byte[] versao, Func<Task<int>> gravar,
        CancellationToken ct) => GravarAsync(usuario, vida, async () =>
    {
        var colecao = await ObterAsync(usuario, vida, id, ct);
        if (colecao is null)
            return ResultadoDecisao.NaoEncontrado;
        return colecao.Versao.AsSpan().SequenceEqual(versao) && await gravar() == 1
            ? ResultadoDecisao.Sucesso : ResultadoDecisao.Conflito;
    }, ct);

    private async Task<ResultadoDecisao> GravarAsync(Guid usuario, Guid vida, Func<Task<ResultadoDecisao>> gravar, CancellationToken ct)
    {
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
            if (!await Seguranca.BloquearUsuario(usuario, ct) ||
                (await Seguranca.BloquearVida(vida, ct))?.StatusVida != StatusVidaEnum.Ativa ||
                !await Seguranca.Participantes(usuario, vida).AnyAsync(ct))
                return ResultadoDecisao.NaoEncontrado;

            var resultado = await gravar();
            if (resultado == ResultadoDecisao.Sucesso)
                await tx.CommitAsync(ct);
            return resultado;
        }
        catch (SqlException ex) when (ex.Number is 2601 or 2627 or 1205)
        {
            return ResultadoDecisao.Conflito;
        }
    }

    private Task<bool> ConteudoVisivelAsync(Guid usuario, Guid vida, string tipo, Guid id, CancellationToken ct) =>
        db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] FROM vidas.ConteudosColecionaveis
            WHERE VidaId = {vida} AND Tipo = {tipo} AND ConteudoId = {id} AND (Visibilidade = 1 OR CriadoPorUsuarioId = {usuario})
            """).AnyAsync(ct);

    private static IQueryable<ColecaoPrivada> Paginar(IQueryable<ColecaoPrivada> colecoes, int pagina) =>
        colecoes.OrderBy(c => c.Nome).ThenBy(c => c.ColecaoId).Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina);

    private IQueryable<ColecaoPrivada> Colecoes(Guid usuario, Guid vida) =>
        db.Database.SqlQuery<ColecaoPrivada>($"""
            SELECT ColecaoId, Nome, Descricao, AlteradaEm, Versao FROM vidas.ColecoesPrivadas WHERE VidaId = {vida} AND UsuarioId = {usuario}
            """).Where(_ => Seguranca.VidasAcessiveis(usuario, vida).Any());

    private IQueryable<ItemColecaoPrivada> Itens(Guid usuario, Guid vida, Guid id) =>
        db.Database.SqlQuery<ItemColecaoPrivada>($"""
            SELECT i.Tipo, i.ConteudoId, v.Titulo, i.Ordem, i.AdicionadoEm
            FROM vidas.ItensColecaoPrivada i JOIN vidas.ColecoesPrivadas c ON c.ColecaoId = i.ColecaoId
            JOIN vidas.ConteudosColecionaveis v ON v.VidaId = c.VidaId AND v.Tipo = i.Tipo AND v.ConteudoId = i.ConteudoId
            WHERE c.ColecaoId = {id} AND c.UsuarioId = {usuario} AND c.VidaId = {vida}
                AND (v.Visibilidade = 1 OR v.CriadoPorUsuarioId = {usuario})
            """).Where(_ => Seguranca.VidasAcessiveis(usuario, vida).Any());
}
