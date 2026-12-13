using System.Data;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Admin;
using ParallelMe.Application.DTOs.Vidas;
using ParallelMe.Application.Services.Vidas;
using ParallelMe.Infrastructure.Data;
using static ParallelMe.Application.Abstractions.Admin.StatusCategoriaPadrao;

namespace ParallelMe.Infrastructure.Repositories.Admin;

public sealed class CategoriasPadraoVida(ParallelMeDbContext db) : ICategoriasPadraoVida
{
    private const string Permissao = "VIDAS.GERIR_CATEGORIAS_PADRAO";

    private Task<bool> PermitidoAsync(Guid operador, CancellationToken ct)
        => db.Database.SqlQuery<int>($"""
            SELECT Permitido AS [Value] FROM admin.PermissaoAtiva({operador}, {Permissao})
            """).AnyAsync(ct);

    private IQueryable<CategoriaPadrao> Padrao() => db.Database.SqlQueryRaw<CategoriaPadrao>("""
        SELECT CategoriaVidaId, Nome, Descricao, Icone, Cor, OrdemExibicao, Ativa, VersaoGestao
        FROM vidas.CategoriasVida WHERE UsuarioId IS NULL AND EhSistema = 1
        """);

    private Task<CategoriaPadrao?> BloquearAsync(Guid id, CancellationToken ct)
        => db.Database.SqlQuery<CategoriaPadrao>($"""
            SELECT CategoriaVidaId, Nome, Descricao, Icone, Cor, OrdemExibicao, Ativa, VersaoGestao
            FROM vidas.CategoriasVida WITH (UPDLOCK,HOLDLOCK)
            WHERE CategoriaVidaId = {id} AND UsuarioId IS NULL AND EhSistema = 1
            """).SingleOrDefaultAsync(ct);

    public async Task<IReadOnlyList<CategoriaPadrao>?> ListarAsync(Guid operador, Guid? id, int pagina, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        if (!await PermitidoAsync(operador, ct))
            return null;

        const int tamanho = 30;
        var itens = await Padrao().Where(c => id == null || c.CategoriaVidaId == id)
            .OrderBy(c => c.OrdemExibicao).ThenBy(c => c.Nome).ThenBy(c => c.CategoriaVidaId)
            .Skip((pagina - 1) * tamanho).Take(tamanho).ToListAsync(ct);
        await tx.CommitAsync(ct);
        return itens;
    }

    public Task<ResultadoCategoriaPadrao> CriarAsync(Guid operador, CategoriaVidaRequest dados, CancellationToken ct)
        => GravarAsync(operador, async () =>
        {
            dados = CategoriaVidaService.Normalizar(dados);
            var id = Guid.NewGuid();
            if (await NomeJaUsadoAsync(id, dados.Nome, ct))
                return new(Conflito);

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT vidas.CategoriasVida (CategoriaVidaId, Nome, Descricao, Icone, Cor, OrdemExibicao, EhSistema, Ativa)
                VALUES ({id}, {dados.Nome}, {dados.Descricao}, {dados.Icone}, {dados.Cor}, {dados.OrdemExibicao}, 1, 1)
                """, ct);
            return await ConcluirAsync(operador, id, "CRIAR_CATEGORIA_PADRAO", null, ct);
        }, ct);

    public Task<ResultadoCategoriaPadrao> EditarAsync(Guid operador, Guid id, CategoriaVidaRequest dados,
        byte[] versao, CancellationToken ct)
        => GravarAsync(operador, async () =>
        {
            var atual = await BloquearAsync(id, ct);
            if (atual is null)
                return new(NaoEncontrado);
            if (!atual.VersaoGestao.AsSpan().SequenceEqual(versao))
                return new(Conflito);

            dados = CategoriaVidaService.Normalizar(dados);
            if (atual.Nome == dados.Nome && atual.Descricao == dados.Descricao && atual.Icone == dados.Icone &&
                atual.Cor == dados.Cor && atual.OrdemExibicao == dados.OrdemExibicao)
                return new(Sucesso, atual);
            if (atual.Nome != dados.Nome && await NomeJaUsadoAsync(id, dados.Nome, ct))
                return new(Conflito);

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE vidas.CategoriasVida SET Nome = {dados.Nome}, Descricao = {dados.Descricao}, Icone = {dados.Icone},
                    Cor = {dados.Cor}, OrdemExibicao = {dados.OrdemExibicao}, DataAlteracao = SYSUTCDATETIME()
                WHERE CategoriaVidaId = {id}
                """, ct);
            return await ConcluirAsync(operador, id, "EDITAR_CATEGORIA_PADRAO", atual, ct);
        }, ct);

    public Task<ResultadoCategoriaPadrao> AlterarAtivacaoAsync(Guid operador, Guid id, bool ativa,
        byte[] versao, CancellationToken ct)
        => GravarAsync(operador, async () =>
        {
            var atual = await BloquearAsync(id, ct);
            if (atual is null)
                return new(NaoEncontrado);
            if (!atual.VersaoGestao.AsSpan().SequenceEqual(versao))
                return new(Conflito);
            if (atual.Ativa == ativa)
                return new(Sucesso, atual);

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE vidas.CategoriasVida SET Ativa = {ativa}, DataAlteracao = SYSUTCDATETIME()
                WHERE CategoriaVidaId = {id}
                """, ct);
            return await ConcluirAsync(operador, id, "ALTERAR_ATIVACAO_CATEGORIA_PADRAO", atual, ct);
        }, ct);

    private Task<bool> NomeJaUsadoAsync(Guid id, string nome, CancellationToken ct)
        => db.CategoriasVida.AnyAsync(c => c.CategoriaVidaId != id && c.Nome == nome, ct);

    private async Task<ResultadoCategoriaPadrao> GravarAsync(Guid operador, Func<Task<ResultadoCategoriaPadrao>> gravar,
        CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (!await PermitidoAsync(operador, ct))
            return new(Proibido);

        try
        {
            var resultado = await gravar();
            if (resultado.Status == Sucesso)
                await tx.CommitAsync(ct);
            return resultado;
        }
        catch (SqlException ex) when (ex.Number is 1205 or 2601 or 2627)
        {
            return new(Conflito);
        }
    }

    private async Task<ResultadoCategoriaPadrao> ConcluirAsync(Guid operador, Guid id, string acao,
        CategoriaPadrao? anterior, CancellationToken ct)
    {
        var atual = await Padrao().SingleAsync(c => c.CategoriaVidaId == id, ct);
        var antes = anterior is null ? null : JsonSerializer.Serialize(anterior, JsonSerializerOptions.Web);
        var depois = JsonSerializer.Serialize(atual, JsonSerializerOptions.Web);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT admin.AuditoriaAdministrativa (AdministradorUsuarioId, Acao, Modulo, Entidade, EntidadeId,
                DadosAnteriores, DadosNovos)
            VALUES ({operador}, {acao}, 'VIDAS', 'CATEGORIA_PADRAO', {id.ToString("D")}, {antes}, {depois})
            """, ct);
        return new(Sucesso, atual);
    }
}
