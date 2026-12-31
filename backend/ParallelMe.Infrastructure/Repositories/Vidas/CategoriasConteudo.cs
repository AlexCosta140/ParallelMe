using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Vidas;
using ParallelMe.Application.DTOs.Vidas;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Vidas;

public sealed class CategoriasConteudo(ParallelMeDbContext db) : ICategoriasConteudo
{
    private const int TamanhoPagina = 30;
    private SegurancaVida Seguranca => new(db);

    public async Task<IReadOnlyList<CategoriaConteudo>?> ListarAsync(Guid usuario, Guid vida, TipoCategoriaConteudo tipo,
        bool incluirInativas, int pagina, CancellationToken ct)
    {
        var vidas = Seguranca.VidasAcessiveis(usuario, vida);
        if (!await vidas.AnyAsync(ct))
            return null;

        var proprietario = Seguranca.Participantes(usuario, vida).Where(p => p.Papel == PapelParticipanteVidaEnum.Proprietario);
        return await db.Database.SqlQuery<CategoriaConteudo>($"""
            SELECT CategoriaId, Nome, Descricao, Icone, Cor, OrdemExibicao, CategoriaSistema, Ativa
            FROM vidas.CategoriasConteudo
            WHERE Tipo = {(byte)tipo} AND (VidaId = {vida} OR (VidaId IS NULL AND CategoriaSistema = 1 AND Ativa = 1))
            """).Where(c => vidas.Any() && (c.Ativa || (incluirInativas && proprietario.Any())))
            .OrderByDescending(c => c.CategoriaSistema).ThenBy(c => c.OrdemExibicao).ThenBy(c => c.Nome)
            .ThenBy(c => c.CategoriaId).Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);
    }

    public async Task<(ResultadoCategoriaConteudo Resultado, Guid Id)> GravarAsync(Guid usuario, Guid vida,
        TipoCategoriaConteudo tipo, Guid? categoria, CategoriaConteudoRequest? dados, CancellationToken ct)
    {
        Seguranca.ValidarTransacao();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await Seguranca.BloquearUsuario(usuario, ct) ||
            (await Seguranca.BloquearVida(vida, ct))?.StatusVida != StatusVidaEnum.Ativa)
            return (ResultadoCategoriaConteudo.NaoEncontrada, Guid.Empty);

        var papel = await Seguranca.Participantes(usuario, vida).Select(p => (PapelParticipanteVidaEnum?)p.Papel)
            .SingleOrDefaultAsync(ct);
        if (papel is null)
            return (ResultadoCategoriaConteudo.NaoEncontrada, Guid.Empty);
        if (papel != PapelParticipanteVidaEnum.Proprietario)
            return (ResultadoCategoriaConteudo.Proibida, Guid.Empty);

        // Os identificadores SQL vêm exclusivamente das duas opções fixas.
        var (tabela, coluna) = tipo switch
        {
            TipoCategoriaConteudo.Historia => ("vidas.CategoriasHistoria", "CategoriaHistoriaId"),
            TipoCategoriaConteudo.Memoria => ("memorias.Categorias", "CategoriaId"),
            _ => throw new ArgumentOutOfRangeException(nameof(tipo))
        };
        var id = categoria ?? Guid.NewGuid();

        var desativar = $"""
            UPDATE {tabela} SET Ativa = 0, DataAlteracao = SYSUTCDATETIME()
            WHERE {coluna} = @id AND VidaId = @vida AND CategoriaSistema = 0;
            """;
        try
        {
            var linhas = dados is null
                ? await db.Database.ExecuteSqlRawAsync(desativar,
                    new[] { new SqlParameter("@id", id), new SqlParameter("@vida", vida) }, ct)
                : await SalvarAsync(tabela, coluna, vida, id, categoria is null, dados, ct);
            if (linhas != 1)
                return (ResultadoCategoriaConteudo.NaoEncontrada, Guid.Empty);

            await tx.CommitAsync(ct);
            return (ResultadoCategoriaConteudo.Sucesso, id);
        }
        catch (SqlException ex) when (ex.Number is 2601 or 2627)
        {
            return (ResultadoCategoriaConteudo.NomeEmUso, Guid.Empty);
        }
    }

    private Task<int> SalvarAsync(string tabela, string coluna, Guid vida, Guid id, bool criar,
        CategoriaConteudoRequest dados, CancellationToken ct)
    {
        var sql = criar
            ? $"""
                INSERT {tabela} ({coluna}, VidaId, Nome, Descricao, Icone, Cor, OrdemExibicao)
                VALUES (@id, @vida, @nome, @descricao, @icone, @cor, @ordem);
                """
            : $"""
                UPDATE {tabela} SET Nome = @nome, Descricao = @descricao, Icone = @icone, Cor = @cor,
                    OrdemExibicao = @ordem, Ativa = 1, DataAlteracao = SYSUTCDATETIME()
                WHERE {coluna} = @id AND VidaId = @vida AND CategoriaSistema = 0;
                """;
        return db.Database.ExecuteSqlRawAsync(sql, new[]
        {
            new SqlParameter("@id", id),
            new SqlParameter("@vida", vida),
            new SqlParameter("@nome", dados.Nome.Trim()),
            new SqlParameter("@descricao", (object?)dados.Descricao?.Trim() ?? DBNull.Value),
            new SqlParameter("@icone", (object?)dados.Icone?.Trim() ?? DBNull.Value),
            new SqlParameter("@cor", (object?)dados.Cor?.Trim() ?? DBNull.Value),
            new SqlParameter("@ordem", dados.OrdemExibicao)
        }, ct);
    }
}
