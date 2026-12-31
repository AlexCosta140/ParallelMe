using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.Vidas;

namespace ParallelMe.Infrastructure.Repositories.Vidas;

public sealed record RevisaoBifurcacao(long RevisaoId, string Titulo, string Decisao, DateTime AlteradaEm);
public sealed record RevisaoAlternativa(long RevisaoId, string Titulo, string Consequencia, byte Classificacao,
    DateTime AlteradaEm);

public sealed partial class DecisoesVida
{
    public async Task<List<RevisaoBifurcacao>?> HistoricoBifurcacaoAsync(Guid usuario, Guid vida, Guid bifurcacao,
        int pagina, CancellationToken ct)
    {
        var origem = Bifurcacoes(usuario, vida).Where(b => b.BifurcacaoId == bifurcacao);
        if (!await origem.AnyAsync(ct))
            return null;
        return await db.Database.SqlQuery<RevisaoBifurcacao>($"""
            SELECT RevisaoId, Titulo, Decisao, AlteradaEm FROM vidas.RevisoesBifurcacao WHERE BifurcacaoId = {bifurcacao}
            """).Where(_ => origem.Any()).OrderByDescending(r => r.RevisaoId)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);
    }

    public async Task<List<RevisaoAlternativa>?> HistoricoAlternativaAsync(Guid usuario, Guid vida, Guid bifurcacao,
        Guid alternativa, int pagina, CancellationToken ct)
    {
        var origem = Alternativas(usuario, vida, bifurcacao).Where(a => a.AlternativaId == alternativa);
        if (!await origem.AnyAsync(ct))
            return null;
        return await db.Database.SqlQuery<RevisaoAlternativa>($"""
            SELECT RevisaoId, Titulo, Consequencia, Classificacao, AlteradaEm
            FROM vidas.RevisoesAlternativa WHERE AlternativaId = {alternativa}
            """).Where(_ => origem.Any()).OrderByDescending(r => r.RevisaoId)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);
    }

    public Task<ResultadoDecisao> EditarBifurcacaoAsync(Guid usuario, Guid vida, Guid bifurcacao, byte[] versao,
        string titulo, string decisao, CancellationToken ct) =>
        GravarRevisaoAsync(usuario, vida, async () =>
        {
            var atual = await ObterBifurcacaoAsync(usuario, vida, bifurcacao, ct);
            if (atual is null)
                return ResultadoDecisao.NaoEncontrado;
            if (!atual.VersaoRegistro.AsSpan().SequenceEqual(versao))
                return ResultadoDecisao.Conflito;
            if (atual.Titulo == titulo && atual.Decisao == decisao)
                return ResultadoDecisao.Sucesso;
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT vidas.RevisoesBifurcacao (BifurcacaoId, Titulo, Decisao)
                VALUES ({bifurcacao}, {atual.Titulo}, {atual.Decisao});
                UPDATE vidas.Bifurcacoes SET Titulo = {titulo}, Decisao = {decisao}
                WHERE BifurcacaoId = {bifurcacao} AND UsuarioId = {usuario} AND VidaId = {vida};
                """, ct);
            return ResultadoDecisao.Sucesso;
        }, ct);

    public Task<ResultadoDecisao> EditarAlternativaAsync(Guid usuario, Guid vida, Guid bifurcacao, Guid alternativa,
        byte[] versao, string titulo, string consequencia, byte classificacao, CancellationToken ct) =>
        GravarRevisaoAsync(usuario, vida, async () =>
        {
            var atual = await ObterAlternativaAsync(usuario, vida, bifurcacao, alternativa, ct);
            if (atual is null)
                return ResultadoDecisao.NaoEncontrado;
            if (!atual.VersaoRegistro.AsSpan().SequenceEqual(versao))
                return ResultadoDecisao.Conflito;
            if (atual.Titulo == titulo && atual.Consequencia == consequencia && atual.Classificacao == classificacao)
                return ResultadoDecisao.Sucesso;
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT vidas.RevisoesAlternativa (AlternativaId, Titulo, Consequencia, Classificacao)
                VALUES ({alternativa}, {atual.Titulo}, {atual.Consequencia}, {atual.Classificacao});
                UPDATE vidas.AlternativasBifurcacao SET Titulo = {titulo}, Consequencia = {consequencia}, Classificacao = {classificacao}
                WHERE AlternativaId = {alternativa} AND UsuarioId = {usuario} AND BifurcacaoId = {bifurcacao};
                """, ct);
            return ResultadoDecisao.Sucesso;
        }, ct);

    public Task<ResultadoDecisao> ExcluirBifurcacaoAsync(Guid usuario, Guid vida, Guid bifurcacao, byte[] versao,
        CancellationToken ct) => GravarRevisaoAsync(usuario, vida, async () =>
    {
        var atual = await ObterBifurcacaoAsync(usuario, vida, bifurcacao, ct);
        if (atual is null)
            return ResultadoDecisao.NaoEncontrado;
        if (!atual.VersaoRegistro.AsSpan().SequenceEqual(versao))
            return ResultadoDecisao.Conflito;
        if (await db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] FROM usuarios.MissoesReais m JOIN vidas.AlternativasBifurcacao a
                ON a.AlternativaId = m.AlternativaOrigemId AND a.UsuarioId = m.UsuarioId
            WHERE a.BifurcacaoId = {bifurcacao} AND a.UsuarioId = {usuario}
            """).AnyAsync(ct))
            return ResultadoDecisao.TransicaoInvalida;

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            DELETE vidas.AlternativasBifurcacao WHERE BifurcacaoId = {bifurcacao} AND UsuarioId = {usuario};
            DELETE vidas.Bifurcacoes WHERE BifurcacaoId = {bifurcacao} AND UsuarioId = {usuario} AND VidaId = {vida};
            """, ct);
        return ResultadoDecisao.Sucesso;
    }, ct);

    public Task<ResultadoDecisao> ExcluirAlternativaAsync(Guid usuario, Guid vida, Guid bifurcacao, Guid alternativa,
        byte[] versao, CancellationToken ct) => GravarRevisaoAsync(usuario, vida, async () =>
    {
        var atual = await ObterAlternativaAsync(usuario, vida, bifurcacao, alternativa, ct);
        if (atual is null)
            return ResultadoDecisao.NaoEncontrado;
        if (!atual.VersaoRegistro.AsSpan().SequenceEqual(versao))
            return ResultadoDecisao.Conflito;
        if (await db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] FROM usuarios.MissoesReais WHERE AlternativaOrigemId = {alternativa} AND UsuarioId = {usuario}
            """).AnyAsync(ct))
            return ResultadoDecisao.TransicaoInvalida;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            DELETE vidas.AlternativasBifurcacao
            WHERE AlternativaId = {alternativa} AND BifurcacaoId = {bifurcacao} AND UsuarioId = {usuario};
            """, ct);
        return ResultadoDecisao.Sucesso;
    }, ct);

    private async Task<ResultadoDecisao> GravarRevisaoAsync(Guid usuario, Guid vida, Func<Task<ResultadoDecisao>> gravar,
        CancellationToken ct)
    {
        Seguranca.ValidarTransacao();
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        var acesso = await BloquearVidaAsync(usuario, vida, ct);
        if (acesso != ResultadoDecisao.Sucesso)
            return acesso;
        var resultado = await gravar();
        if (resultado == ResultadoDecisao.Sucesso)
            await tx.CommitAsync(ct);
        return resultado;
    }
}
