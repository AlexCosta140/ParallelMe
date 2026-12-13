using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.Vidas;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Vidas;

public enum TipoConteudoLixeira { Historia, Memoria }
public sealed record ConteudoNaLixeira(Guid ConteudoId, string Tipo, string Titulo, DateTime DataExclusao,
    DateTime RecuperavelAte, byte[] VersaoRegistro);
public sealed record ResumoLixeiraConteudos(int Historias, int Memorias);

public sealed class LixeiraConteudos(ParallelMeDbContext db, TimeProvider relogio)
{
    private SegurancaVida Seguranca => new(db);

    public Task<bool> AcessivelAsync(Guid usuario, Guid vida, CancellationToken ct) =>
        Seguranca.VidasAcessiveis(usuario, vida).AnyAsync(ct);

    public Task<List<ConteudoNaLixeira>> ListarAsync(Guid usuario, Guid vida, TipoConteudoLixeira tipo, int pagina, CancellationToken ct)
        => Recuperaveis(usuario, vida, tipo).OrderByDescending(i => i.DataExclusao).ThenBy(i => i.ConteudoId)
            .Skip((pagina - 1) * 30).Take(30).ToListAsync(ct);

    public Task<ConteudoNaLixeira?> ObterAsync(Guid usuario, Guid vida, TipoConteudoLixeira tipo, Guid id, CancellationToken ct)
        => Recuperaveis(usuario, vida, tipo).SingleOrDefaultAsync(i => i.ConteudoId == id, ct);

    public async Task<ResumoLixeiraConteudos> ResumoAsync(Guid usuario, Guid vida, CancellationToken ct)
    {
        var agora = relogio.GetUtcNow().UtcDateTime;
        return await db.Database.SqlQuery<ResumoLixeiraConteudos>($"""
            SELECT COUNT(CASE WHEN Tipo = 'historia' THEN 1 END) AS Historias,
                COUNT(CASE WHEN Tipo = 'memoria' THEN 1 END) AS Memorias
            FROM vidas.ConteudosLixeira WHERE UsuarioId = {usuario} AND VidaId = {vida} AND RecuperavelAte > {agora}
            """).Where(_ => Seguranca.VidasAcessiveis(usuario, vida).Any()).SingleOrDefaultAsync(ct) ?? new(0, 0);
    }

    public async Task<ResultadoDecisao> AlterarAsync(Guid usuario, Guid vida, TipoConteudoLixeira tipo, Guid id,
        byte[] versao, int? prazoDias, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await Seguranca.BloquearUsuario(usuario, ct) ||
            (await Seguranca.BloquearVida(vida, ct))?.StatusVida != StatusVidaEnum.Ativa ||
            !await Seguranca.Participantes(usuario, vida).AnyAsync(ct))
            return ResultadoDecisao.NaoEncontrado;

        var agora = relogio.GetUtcNow().UtcDateTime;
        if (prazoDias is int dias && (dias <= 0 || dias > (DateTime.MaxValue - agora).TotalDays))
            return ResultadoDecisao.TransicaoInvalida;
        var (tabela, chave, status) = tipo switch
        {
            TipoConteudoLixeira.Historia => ("vidas.Historias", "HistoriaId", "StatusHistoria"),
            TipoConteudoLixeira.Memoria => ("memorias.Memorias", "MemoriaId", "StatusMemoria"),
            _ => throw new ArgumentOutOfRangeException(nameof(tipo))
        };

        // Somente identificadores fixos do enum entram no SQL. Os demais valores são parâmetros.
        var consulta = $"""
            SELECT {status} AS Status, VersaoRegistro, ExclusaoDefinitivaPrevistaEm AS RecuperavelAte
            FROM {tabela} WITH (UPDLOCK,HOLDLOCK)
            WHERE {chave} = @id AND VidaId = @vida AND CriadoPorUsuarioId = @usuario
            """;
        var atual = await db.Database.SqlQueryRaw<EstadoLixeira>(consulta,
            new SqlParameter("@id", id), new SqlParameter("@vida", vida), new SqlParameter("@usuario", usuario)).SingleOrDefaultAsync(ct);

        if (atual is null || atual.Status == 3 || (atual.Status == 2 && atual.RecuperavelAte <= agora))
            return ResultadoDecisao.NaoEncontrado;
        if (!atual.VersaoRegistro.AsSpan().SequenceEqual(versao) ||
            (prazoDias.HasValue ? atual.Status != 1 : atual.Status != 2 || atual.RecuperavelAte is null))
            return ResultadoDecisao.Conflito;

        var comando = $"""
            UPDATE {tabela} SET {status} = @destino, DataExclusao = @exclusao,
                ExclusaoDefinitivaPrevistaEm = @limite, DataAlteracao = @agora, AlteradoPorUsuarioId = @usuario
            WHERE {chave} = @id AND VidaId = @vida AND CriadoPorUsuarioId = @usuario;
            """;
        await db.Database.ExecuteSqlRawAsync(comando, new[]
            {
                new SqlParameter("@destino", prazoDias.HasValue ? 2 : 1),
                new SqlParameter("@exclusao", System.Data.SqlDbType.DateTime2) { Value = prazoDias.HasValue ? agora : DBNull.Value },
                new SqlParameter("@limite", System.Data.SqlDbType.DateTime2) { Value = prazoDias.HasValue ? agora.AddDays(prazoDias.Value) : DBNull.Value },
                new SqlParameter("@agora", agora), new SqlParameter("@usuario", usuario), new SqlParameter("@id", id),
                new SqlParameter("@vida", vida)
            }, ct);
        await tx.CommitAsync(ct);
        return ResultadoDecisao.Sucesso;
    }

    private IQueryable<ConteudoNaLixeira> Recuperaveis(Guid usuario, Guid vida, TipoConteudoLixeira tipo)
    {
        var agora = relogio.GetUtcNow().UtcDateTime;
        var nome = tipo == TipoConteudoLixeira.Historia ? "historia" : "memoria";
        return db.Database.SqlQuery<ConteudoNaLixeira>($"""
            SELECT ConteudoId, Tipo, Titulo, DataExclusao, RecuperavelAte, VersaoRegistro
            FROM vidas.ConteudosLixeira WHERE UsuarioId = {usuario} AND VidaId = {vida} AND Tipo = {nome} AND RecuperavelAte > {agora}
            """).Where(_ => Seguranca.VidasAcessiveis(usuario, vida).Any());
    }

    private sealed record EstadoLixeira(byte Status, byte[] VersaoRegistro, DateTime? RecuperavelAte);
}
