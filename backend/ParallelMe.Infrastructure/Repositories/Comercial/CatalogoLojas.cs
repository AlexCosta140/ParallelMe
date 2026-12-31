using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.Comercial;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Comercial;

public sealed record ProdutoLoja(Guid ProdutoLojaId, string Loja, string Aplicativo, string Produto, string PlanoBase,
    Guid PlanoId, bool Ativo, DateTime AlteradoEm, byte[] Versao);
public sealed record OfertaLoja(string Produto, string PlanoBase, string CodigoPlano, string NomePlano);

public sealed class CatalogoLojas(ParallelMeDbContext db)
{
    private const string Consultar = "COMERCIAL.CONSULTAR_CATALOGO";
    private const string Gerir = "COMERCIAL.GERIR_CATALOGO";

    public Task<List<OfertaLoja>> OfertasAsync(string loja, string aplicativo, int pagina, CancellationToken ct) =>
        db.Database.SqlQuery<OfertaLoja>($"""
            SELECT l.Produto, l.PlanoBase, p.CodigoPlano, p.Nome AS NomePlano
            FROM assinaturas.ProdutosLojas l JOIN assinaturas.Planos p ON p.PlanoId = l.PlanoId
            WHERE l.Loja = {loja} AND l.Aplicativo = {aplicativo} AND l.Ativo = 1 AND p.Ativo = 1 AND p.DisponivelParaVenda = 1
            """).OrderBy(l => l.Produto).ThenBy(l => l.PlanoBase).Skip((pagina - 1) * 30).Take(30).ToListAsync(ct);

    public Task<bool> PodeConsultarAsync(Guid operador, CancellationToken ct) => PermitidoAsync(operador, Consultar, ct);

    public Task<List<ProdutoLoja>> ListarAsync(string loja, bool? ativo, int pagina, CancellationToken ct) =>
        Produtos().Where(p => p.Loja == loja && (ativo == null || p.Ativo == ativo))
            .OrderBy(p => p.Aplicativo).ThenBy(p => p.Produto).ThenBy(p => p.PlanoBase)
            .Skip((pagina - 1) * 30).Take(30).ToListAsync(ct);

    public Task<ProdutoLoja?> ObterAsync(Guid id, CancellationToken ct) =>
        Produtos().SingleOrDefaultAsync(p => p.ProdutoLojaId == id, ct);

    public Task<ResultadoFinanceiro> CriarAsync(Guid operador, Guid id, Guid plano, string loja,
        string aplicativo, string produto, string planoBase, CancellationToken ct) =>
        GravarAsync(operador, id, "CRIAR_PRODUTO_LOJA", async () =>
        {
            if (!await db.Planos.AnyAsync(p => p.PlanoId == plano, ct))
                return ResultadoFinanceiro.NaoEncontrado;
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT assinaturas.ProdutosLojas (ProdutoLojaId, Loja, Aplicativo, Produto, PlanoBase, PlanoId, Ativo)
                VALUES ({id}, {loja}, {aplicativo}, {produto}, {planoBase}, {plano}, 0);
                """, ct);
            return ResultadoFinanceiro.Sucesso;
        }, new { loja, aplicativo, produto, planoBase, plano }, ct);

    public Task<ResultadoFinanceiro> PublicarAsync(Guid operador, Guid id, byte[] versao, bool ativo, CancellationToken ct) =>
        GravarAsync(operador, id, ativo ? "ATIVAR_PRODUTO_LOJA" : "DESATIVAR_PRODUTO_LOJA", async () =>
        {
            var produto = await ObterAsync(id, ct);
            if (produto is null)
                return ResultadoFinanceiro.NaoEncontrado;
            if (!produto.Versao.AsSpan().SequenceEqual(versao) ||
                (ativo && !await db.Planos.AnyAsync(p => p.PlanoId == produto.PlanoId && p.Ativo && p.DisponivelParaVenda, ct)))
                return ResultadoFinanceiro.Conflito;
            if (produto.Ativo != ativo)
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE assinaturas.ProdutosLojas SET Ativo = {ativo}, AlteradoEm = SYSUTCDATETIME()
                    WHERE ProdutoLojaId = {id};
                    """, ct);
            return ResultadoFinanceiro.Sucesso;
        }, new { ativo }, ct);

    private async Task<ResultadoFinanceiro> GravarAsync(Guid operador, Guid id, string acao,
        Func<Task<ResultadoFinanceiro>> gravar, object dados, CancellationToken ct)
    {
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
            if (!await PodeConsultarAsync(operador, ct) || !await PermitidoAsync(operador, Gerir, ct))
                return ResultadoFinanceiro.Proibido;
            var resultado = await gravar();
            if (resultado != ResultadoFinanceiro.Sucesso)
                return resultado;
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT admin.AuditoriaAdministrativa (AdministradorUsuarioId, Acao, Modulo, Entidade, EntidadeId, DadosNovos)
                VALUES ({operador}, {acao}, 'COMERCIAL', 'PRODUTO_LOJA', {id.ToString("D")}, {JsonSerializer.Serialize(dados)});
                """, ct);
            await tx.CommitAsync(ct);
            return ResultadoFinanceiro.Sucesso;
        }
        catch (SqlException ex) when (ex.Number is 2601 or 2627 or 1205)
        {
            return ResultadoFinanceiro.Conflito;
        }
    }

    private Task<bool> PermitidoAsync(Guid operador, string permissao, CancellationToken ct) =>
        db.Database.SqlQuery<int>($"SELECT Permitido AS [Value] FROM admin.PermissaoAtiva({operador}, {permissao})").AnyAsync(ct);

    private IQueryable<ProdutoLoja> Produtos() => db.Database.SqlQueryRaw<ProdutoLoja>("""
        SELECT ProdutoLojaId, Loja, Aplicativo, Produto, PlanoBase, PlanoId, Ativo, AlteradoEm, Versao
        FROM assinaturas.ProdutosLojas
        """);
}
