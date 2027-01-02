using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.Suporte;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Suporte;

public sealed record CategoriaEditorial(short CategoriaId, string Codigo, string Nome, string? Descricao, bool Ativa,
    short OrdemExibicao, byte[] VersaoRegistro);
public sealed record ImpactoCategoria(short CategoriaId, int ArtigosPublicados, int ChamadosEmAberto);

public sealed class CentralAjuda(ParallelMeDbContext db)
{
    private const string Permissao = "SUPORTE.GERIR_CONTEUDO";
    private const int TamanhoPagina = 30;

    public Task<List<CategoriaEditorial>> CategoriasAsync(bool? ativa, int pagina, CancellationToken ct) =>
        Categorias().Where(c => ativa == null || c.Ativa == ativa).OrderBy(c => c.OrdemExibicao).ThenBy(c => c.CategoriaId)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);

    public Task<CategoriaEditorial?> CategoriaAsync(short id, CancellationToken ct) =>
        Categorias().SingleOrDefaultAsync(c => c.CategoriaId == id, ct);

    public Task<ImpactoCategoria?> ImpactoAsync(short id, CancellationToken ct) =>
        db.Database.SqlQuery<ImpactoCategoria>($"""
            SELECT c.CategoriaSuporteId AS CategoriaId,
                (SELECT COUNT(*) FROM suporte.Artigos a WHERE a.CategoriaSuporteId = c.CategoriaSuporteId
                    AND a.StatusPublicacao = 'PUBLICADO' AND a.DataPublicacao <= SYSUTCDATETIME()) AS ArtigosPublicados,
                (SELECT COUNT(*) FROM suporte.Chamados q JOIN suporte.StatusChamado s ON s.StatusChamadoId = q.StatusChamadoId
                    WHERE q.CategoriaSuporteId = c.CategoriaSuporteId
                    AND s.Codigo IN ('ABERTO','EM_ATENDIMENTO','AGUARDANDO_USUARIO')) AS ChamadosEmAberto
            FROM suporte.Categorias c WHERE c.CategoriaSuporteId = {id}
            """).SingleOrDefaultAsync(ct);

    public Task<(ResultadoEditorial Estado, short Id)> CriarAsync(Guid operador, string codigo, string nome,
        string? descricao, short ordem, CancellationToken ct) =>
        GravarAsync(operador, "CRIAR_CATEGORIA_SUPORTE", async () =>
        {
            var ids = await db.Database.SqlQuery<short>($"""
                INSERT suporte.Categorias (Codigo, Nome, Descricao, OrdemExibicao)
                OUTPUT inserted.CategoriaSuporteId AS [Value]
                VALUES ({codigo}, {nome}, {descricao}, {ordem});
                """).ToListAsync(ct);
            return (ResultadoEditorial.Sucesso, ids.Single());
        }, new { codigo, nome, ordem }, ct);

    public Task<(ResultadoEditorial Estado, short Id)> EditarAsync(Guid operador, short id, string nome, string? descricao,
        short ordem, bool ativa, byte[] versao, CancellationToken ct) =>
        GravarAsync(operador, "EDITAR_CATEGORIA_SUPORTE", async () =>
        {
            if (await CategoriaAsync(id, ct) is null)
                return (ResultadoEditorial.NaoEncontrado, id);

            var linhas = await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE suporte.Categorias SET Nome = {nome}, Descricao = {descricao}, OrdemExibicao = {ordem}, Ativa = {ativa}
                WHERE CategoriaSuporteId = {id} AND VersaoRegistro = {versao};
                """, ct);
            return (linhas == 1 ? ResultadoEditorial.Sucesso : ResultadoEditorial.Conflito, id);
        }, new { nome, ordem, ativa }, ct);

    public Task<List<ArtigoResumo>> PesquisarAsync(string termo, short? categoria, int pagina, CancellationToken ct) =>
        Publicados().Where(a => (categoria == null || a.CategoriaId == categoria) &&
                (a.Titulo.Contains(termo) || (a.Resumo != null && a.Resumo.Contains(termo)) || a.Conteudo.Contains(termo)))
            .OrderByDescending(a => a.Titulo.Contains(termo)).ThenBy(a => a.OrdemExibicao).ThenBy(a => a.Slug)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina)
            .Select(a => new ArtigoResumo(a.Slug, a.TipoConteudo, a.Titulo, a.Resumo)).ToListAsync(ct);

    public async Task<List<ArtigoResumo>?> RelacionadosAsync(string slug, CancellationToken ct)
    {
        var origem = await Publicados().SingleOrDefaultAsync(a => a.Slug == slug, ct);
        if (origem is null)
            return null;
        if (origem.CategoriaId is null)
            return [];
        return await Publicados().Where(a => a.CategoriaId == origem.CategoriaId && a.Slug != slug)
            .OrderBy(a => a.OrdemExibicao).ThenBy(a => a.Slug).Take(5)
            .Select(a => new ArtigoResumo(a.Slug, a.TipoConteudo, a.Titulo, a.Resumo)).ToListAsync(ct);
    }

    public Task<bool> PermitidoAsync(Guid operador, CancellationToken ct) =>
        db.Database.SqlQuery<int>($"SELECT Permitido AS [Value] FROM admin.PermissaoAtiva({operador}, {Permissao})").AnyAsync(ct);

    private async Task<(ResultadoEditorial, short)> GravarAsync(Guid operador, string acao,
        Func<Task<(ResultadoEditorial Estado, short Id)>> gravar, object dados, CancellationToken ct)
    {
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
            if (!await PermitidoAsync(operador, ct))
                return (ResultadoEditorial.Proibido, 0);
            var resultado = await gravar();
            if (resultado.Estado != ResultadoEditorial.Sucesso)
                return resultado;

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT admin.AuditoriaAdministrativa (AdministradorUsuarioId, Acao, Modulo, Entidade, EntidadeId, DadosNovos)
                VALUES ({operador}, {acao}, 'SUPORTE', 'CATEGORIA_SUPORTE', {resultado.Id.ToString()}, {JsonSerializer.Serialize(dados)});
                """, ct);
            await tx.CommitAsync(ct);
            return resultado;
        }
        catch (SqlException ex) when (ex.Number is 2601 or 2627 or 1205)
        {
            return (ResultadoEditorial.Conflito, 0);
        }
    }

    private IQueryable<CategoriaEditorial> Categorias() => db.Database.SqlQueryRaw<CategoriaEditorial>("""
        SELECT CategoriaSuporteId AS CategoriaId, Codigo, Nome, Descricao, Ativa, OrdemExibicao, VersaoRegistro
        FROM suporte.Categorias
        """);

    private const string ConsultaPublicados = """
        SELECT a.Slug, a.TipoConteudo, a.Titulo, a.Resumo, a.Conteudo, a.OrdemExibicao, a.CategoriaSuporteId AS CategoriaId
        FROM suporte.Artigos a LEFT JOIN suporte.Categorias c ON c.CategoriaSuporteId = a.CategoriaSuporteId
        WHERE a.StatusPublicacao = 'PUBLICADO' AND a.DataPublicacao <= SYSUTCDATETIME()
            AND (a.CategoriaSuporteId IS NULL OR c.Ativa = 1)
        """;

    private IQueryable<PublicacaoAjuda> Publicados() =>
        db.Database.SqlQueryRaw<PublicacaoAjuda>(ConsultaPublicados);

    public Task<List<ArtigoPublicado>> BuscarFontesAsync(IReadOnlyCollection<string> termos, CancellationToken ct) =>
        db.Database.SqlQueryRaw<ArtigoPublicado>("WITH Publicados AS (" + ConsultaPublicados + "), " + """
            Pontuados AS (
                SELECT TOP (12) a.Slug, SUM(p.Pontos) AS Pontos
                FROM Publicados a
                CROSS JOIN OPENJSON(@termos) WITH (Termo nvarchar(48) '$') t
                CROSS APPLY (VALUES (
                    CASE
                        WHEN CHARINDEX(t.Termo, REPLACE(a.Titulo COLLATE Latin1_General_100_CI_AI, N'e-mail', N'email')) > 0 THEN 5
                        WHEN CHARINDEX(t.Termo, REPLACE(a.Resumo COLLATE Latin1_General_100_CI_AI, N'e-mail', N'email')) > 0 THEN 3
                        WHEN CHARINDEX(t.Termo, REPLACE(a.Conteudo COLLATE Latin1_General_100_CI_AI, N'e-mail', N'email')) > 0 THEN 1
                        ELSE 0
                    END
                )) p(Pontos)
                WHERE p.Pontos > 0
                GROUP BY a.Slug, a.OrdemExibicao
                ORDER BY SUM(p.Pontos) DESC, a.OrdemExibicao, a.Slug
            )
            SELECT a.Slug, a.TipoConteudo, a.Titulo, a.Resumo, a.Conteudo
            FROM Pontuados p JOIN Publicados a ON a.Slug = p.Slug
            ORDER BY p.Pontos DESC, a.OrdemExibicao, a.Slug
            """, new SqlParameter("@termos", JsonSerializer.Serialize(termos))).ToListAsync(ct);

    private sealed record PublicacaoAjuda(string Slug, string TipoConteudo, string Titulo, string? Resumo, string Conteudo,
        short OrdemExibicao, short? CategoriaId);
}
