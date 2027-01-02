using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Notificacoes;
using ParallelMe.Application.DTOs.Notificacoes;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Notificacoes;

public sealed class NotificacoesUsuario(ParallelMeDbContext db) : INotificacoesUsuario
{
    private const int TamanhoPagina = 30;

    private IQueryable<NotificacaoUsuario> Visiveis(Guid usuario) => db.Database.SqlQuery<NotificacaoUsuario>($"""
        SELECT n.NotificacaoId, t.Codigo AS Tipo, n.Titulo, n.Mensagem, n.Prioridade,
            n.EntidadeTipo, n.EntidadeId, n.Lida, n.DataLeitura, n.Arquivada, n.DataCriacao,
            g.Codigo AS Categoria, g.Nome AS NomeCategoria
        FROM notificacoes.Notificacoes n JOIN notificacoes.Tipos t ON t.TipoNotificacaoId = n.TipoNotificacaoId
        LEFT JOIN notificacoes.Categorias g ON g.CategoriaNotificacaoId = t.CategoriaNotificacaoId
        WHERE n.UsuarioId = {usuario} AND (n.DataExpiracao IS NULL OR n.DataExpiracao > SYSUTCDATETIME())
            AND NOT EXISTS (SELECT 1 FROM notificacoes.PreferenciasCanal({usuario}, 'APP') p
                WHERE p.TipoNotificacaoId = n.TipoNotificacaoId AND p.Efetiva = 0)
        """);

    private IQueryable<NotificacaoUsuario> Filtradas(Guid usuario, bool somenteNaoLidas, bool arquivadas, bool prioritarias)
        => Visiveis(usuario).Where(n => n.Arquivada == arquivadas && (!somenteNaoLidas || !n.Lida)
            && (!prioritarias || n.Prioridade == "ALTA" || n.Prioridade == "CRITICA"));

    public async Task<IReadOnlyList<NotificacaoUsuario>> ListarAsync(Guid usuario, int pagina, bool somenteNaoLidas,
        bool arquivadas, CancellationToken ct, bool prioritarias = false, string? categoria = null,
        bool agruparPorCategoria = false)
    {
        var consulta = Filtradas(usuario, somenteNaoLidas, arquivadas, prioritarias);
        if (!string.IsNullOrWhiteSpace(categoria))
            consulta = consulta.Where(n => n.Categoria == categoria);

        var ordenadas = agruparPorCategoria
            ? consulta.OrderBy(n => n.NomeCategoria == null).ThenBy(n => n.NomeCategoria).ThenBy(n => n.Categoria)
                .ThenByDescending(n => n.Prioridade == "CRITICA").ThenByDescending(n => n.Prioridade == "ALTA")
                .ThenByDescending(n => n.DataCriacao)
            : consulta.OrderByDescending(n => n.DataCriacao);

        return await ordenadas.ThenBy(n => n.NotificacaoId)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<CategoriaCaixaNotificacoes>> CategoriasAsync(Guid usuario, bool somenteNaoLidas,
        bool arquivadas, bool prioritarias, CancellationToken ct)
        => await Filtradas(usuario, somenteNaoLidas, arquivadas, prioritarias)
            .Where(n => n.Categoria != null && n.NomeCategoria != null)
            .Select(n => new { n.Categoria, n.NomeCategoria })
            .Distinct()
            .OrderBy(n => n.NomeCategoria).ThenBy(n => n.Categoria)
            .Select(n => new CategoriaCaixaNotificacoes(n.Categoria!, n.NomeCategoria!))
            .ToListAsync(ct);

    public Task<NotificacaoUsuario?> ObterAsync(Guid usuario, Guid id, CancellationToken ct)
        => Visiveis(usuario).SingleOrDefaultAsync(n => n.NotificacaoId == id, ct);

    public Task<int> MarcarTodasLidasAsync(Guid usuario, DateTime? ate, CancellationToken ct,
        string? categoria = null, bool prioritarias = false)
        => db.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @agora datetime2(3) = SYSUTCDATETIME();
            UPDATE n SET Lida = 1, DataLeitura = COALESCE(n.DataLeitura, @agora)
            FROM notificacoes.Notificacoes n
            JOIN notificacoes.Tipos t ON t.TipoNotificacaoId = n.TipoNotificacaoId
            LEFT JOIN notificacoes.Categorias g ON g.CategoriaNotificacaoId = t.CategoriaNotificacaoId
            WHERE n.UsuarioId = {usuario} AND n.Lida = 0 AND n.Arquivada = 0
                AND ({categoria} IS NULL OR g.Codigo = {categoria})
                AND ({prioritarias} = 0 OR n.Prioridade IN ('ALTA', 'CRITICA'))
                AND (n.DataExpiracao IS NULL OR n.DataExpiracao > @agora)
            AND NOT EXISTS (SELECT 1 FROM notificacoes.PreferenciasCanal({usuario}, 'APP') p
                WHERE p.TipoNotificacaoId = n.TipoNotificacaoId AND p.Efetiva = 0)
                AND n.DataCriacao <= COALESCE({ate}, @agora);
            """, ct);

    public async Task<bool> MarcarNaoLidaAsync(Guid usuario, Guid id, CancellationToken ct)
        => await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE notificacoes.Notificacoes SET Lida = 0, DataLeitura = NULL
            WHERE UsuarioId = {usuario} AND NotificacaoId = {id}
                AND (DataExpiracao IS NULL OR DataExpiracao > SYSUTCDATETIME())
            AND NOT EXISTS (SELECT 1 FROM notificacoes.PreferenciasCanal({usuario}, 'APP') p
                WHERE p.TipoNotificacaoId = notificacoes.Notificacoes.TipoNotificacaoId AND p.Efetiva = 0);
            """, ct) == 1;

    public Task<int> ContarNaoLidasAsync(Guid usuario, CancellationToken ct) =>
        db.Database.SqlQuery<int>($"""
            SELECT COUNT(*) AS [Value] FROM notificacoes.Notificacoes
            WHERE UsuarioId = {usuario} AND Arquivada = 0 AND Lida = 0
                AND (DataExpiracao IS NULL OR DataExpiracao > SYSUTCDATETIME())
            AND NOT EXISTS (SELECT 1 FROM notificacoes.PreferenciasCanal({usuario}, 'APP') p
                WHERE p.TipoNotificacaoId = notificacoes.Notificacoes.TipoNotificacaoId AND p.Efetiva = 0)
            """).SingleAsync(ct);

    public async Task<bool> MarcarLidaAsync(Guid usuario, Guid id, CancellationToken ct) =>
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE notificacoes.Notificacoes SET Lida = 1, DataLeitura = COALESCE(DataLeitura, SYSUTCDATETIME())
            WHERE UsuarioId = {usuario} AND NotificacaoId = {id}
                AND (DataExpiracao IS NULL OR DataExpiracao > SYSUTCDATETIME())
            AND NOT EXISTS (SELECT 1 FROM notificacoes.PreferenciasCanal({usuario}, 'APP') p
                WHERE p.TipoNotificacaoId = notificacoes.Notificacoes.TipoNotificacaoId AND p.Efetiva = 0);
            """, ct) == 1;

    public async Task<bool> ArquivarAsync(Guid usuario, Guid id, bool arquivar, CancellationToken ct) =>
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE notificacoes.Notificacoes SET Arquivada = {arquivar}
            WHERE UsuarioId = {usuario} AND NotificacaoId = {id}
                AND (DataExpiracao IS NULL OR DataExpiracao > SYSUTCDATETIME())
            AND NOT EXISTS (SELECT 1 FROM notificacoes.PreferenciasCanal({usuario}, 'APP') p
                WHERE p.TipoNotificacaoId = notificacoes.Notificacoes.TipoNotificacaoId AND p.Efetiva = 0);
            """, ct) == 1;
}
