using Microsoft.EntityFrameworkCore;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Armazenamento;

public sealed class MigracaoObjetosPrivados(ParallelMeDbContext db, IObjetosPrivados objetos)
{
    private sealed record Binario(Guid ChaveNuvem, byte[] Conteudo);
    private sealed record Origem(string Tabela, string Id, string GravarPrefixo);
    // Nomes internos constantes. Nenhum nome SQL é recebido do cliente.
    private static readonly Origem[] Origens =
    [
        new("armazenamento.ConteudosArquivos", "ArquivoId", ", PrefixoMidia = SUBSTRING(Conteudo, 1, 16)"),
        new("suporte.ConteudosAnexosChamado", "AnexoChamadoId", ""),
        new("usuarios.FotosPerfil", "UsuarioId", "")
    ];

    public async Task ProcessarAsync(CancellationToken ct)
    {
        await ExcluirAsync(ct);
        foreach (var origem in Origens)
            await MigrarAsync(origem, ct);
    }

#pragma warning disable EF1002 // Identificadores vêm exclusivamente de Origens. O ID é parametrizado.
    private async Task MigrarAsync(Origem origem, CancellationToken ct)
    {
        await db.Database.ExecuteSqlRawAsync($"""
            ;WITH fila AS (
                SELECT TOP (10) ChaveNuvem FROM {origem.Tabela} WITH (UPDLOCK)
                WHERE ChaveNuvem IS NULL AND Conteudo IS NOT NULL
            )
            UPDATE fila SET ChaveNuvem = NEWID()
            """, ct);

        var ids = await db.Database.SqlQueryRaw<Guid>($"""
            SELECT TOP (10) {origem.Id} AS [Value] FROM {origem.Tabela}
            WHERE ChaveNuvem IS NOT NULL AND Conteudo IS NOT NULL
            ORDER BY {origem.Id}
            """).ToListAsync(ct);
        foreach (var id in ids)
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var item = await db.Database.SqlQueryRaw<Binario>($$"""
                SELECT ChaveNuvem, Conteudo FROM {{origem.Tabela}} WITH (UPDLOCK,HOLDLOCK)
                WHERE {{origem.Id}} = {0} AND ChaveNuvem IS NOT NULL AND Conteudo IS NOT NULL
                """, id).SingleOrDefaultAsync(ct);
            if (item is null)
                continue;
            await objetos.GravarAsync(item.ChaveNuvem, item.Conteudo, ct);
            await db.Database.ExecuteSqlRawAsync(
                $"UPDATE {origem.Tabela} SET HashNuvem = HASHBYTES('SHA2_256', Conteudo){origem.GravarPrefixo}, Conteudo = NULL WHERE {origem.Id} = {{0}}",
                [id], ct);
            await tx.CommitAsync(ct);
        }
    }

#pragma warning restore EF1002

    private async Task ExcluirAsync(CancellationToken ct)
    {
        var chaves = await db.Database.SqlQueryRaw<Guid>("""
            SELECT TOP (30) ChaveNuvem AS [Value] FROM armazenamento.ExclusoesNuvem ORDER BY EnfileiradaEm
            """).ToListAsync(ct);
        foreach (var chave in chaves)
        {
            await objetos.ExcluirAsync(chave, ct);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE armazenamento.ExclusoesNuvem WHERE ChaveNuvem = {chave}
                """, ct);
        }
    }
}
