using System.Data;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Notificacoes;

public sealed record PreferenciaCanal(string Tipo, string Nome, string Categoria, string NomeCategoria, short OrdemExibicao,
    string? Descricao, bool Disponivel, bool Obrigatorio, bool? Preferencia, bool Efetiva);
public sealed record CategoriaCanal(string Codigo, string Nome, int Tipos, int Efetivas, int Obrigatorias);
public sealed record ResumoCanal(int Tipos, int Efetivas, int Obrigatorias, int Personalizadas, int Indisponiveis);
public sealed record EventoPreferenciaCanal(long EventoId, string Tipo, bool? Anterior, bool? Atual, DateTimeOffset AlteradoEm);
public sealed record AlteracaoPreferenciaCanal(int Resultado, int Alteradas);

public sealed class PreferenciasCanais(ParallelMeDbContext db)
{
    private const int TamanhoPagina = 30;

    public Task<List<PreferenciaCanal>> TiposAsync(Guid usuario, string canal, string? categoria,
        bool? efetiva, int pagina, CancellationToken ct)
        => Preferencias(usuario, canal).Where(p => (categoria == null || p.Categoria == categoria) &&
            (!efetiva.HasValue || p.Efetiva == efetiva))
            .OrderBy(p => p.OrdemExibicao).ThenBy(p => p.Tipo)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);

    public Task<PreferenciaCanal?> TipoAsync(Guid usuario, string canal, string tipo, CancellationToken ct)
        => Preferencias(usuario, canal).SingleOrDefaultAsync(p => p.Tipo == tipo, ct);

    public Task<List<CategoriaCanal>> CategoriasAsync(Guid usuario, string canal, int pagina, CancellationToken ct)
        => Categorias(usuario, canal).OrderBy(c => c.Codigo).Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);

    public Task<CategoriaCanal?> CategoriaAsync(Guid usuario, string canal, string categoria, CancellationToken ct)
        => Categorias(usuario, canal).SingleOrDefaultAsync(c => c.Codigo == categoria, ct);

    public Task<ResumoCanal> ResumoAsync(Guid usuario, string canal, CancellationToken ct)
        => db.Database.SqlQuery<ResumoCanal>($"""
            SELECT COUNT(*) AS Tipos, COUNT(CASE WHEN Efetiva = 1 THEN 1 END) AS Efetivas,
                COUNT(CASE WHEN Obrigatorio = 1 THEN 1 END) AS Obrigatorias,
                COUNT(CASE WHEN Preferencia IS NOT NULL THEN 1 END) AS Personalizadas,
                COUNT(CASE WHEN Disponivel = 0 THEN 1 END) AS Indisponiveis
            FROM notificacoes.PreferenciasCanal({usuario}, {canal})
            """).SingleAsync(ct);

    public Task<List<EventoPreferenciaCanal>> HistoricoAsync(Guid usuario, string canal, string? tipo, int pagina, CancellationToken ct)
        => db.Database.SqlQuery<EventoPreferenciaCanal>($"""
            SELECT h.EventoId, t.Codigo AS Tipo, h.Anterior, h.Atual, TODATETIMEOFFSET(h.AlteradoEm, '+00:00') AS AlteradoEm
            FROM notificacoes.HistoricoPreferenciasUsuario h
            JOIN notificacoes.Tipos t ON t.TipoNotificacaoId = h.TipoNotificacaoId
            JOIN notificacoes.Canais c ON c.CanalNotificacaoId = h.CanalNotificacaoId
            WHERE h.UsuarioId = {usuario} AND c.Codigo = {canal} AND ({tipo} IS NULL OR t.Codigo = {tipo})
            """).OrderByDescending(e => e.EventoId).Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);

    public async Task<AlteracaoPreferenciaCanal> AlterarAsync(Guid usuario, string canal, string? tipo, string? categoria,
        bool? habilitada, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var resultado = await db.Database.SqlQuery<AlteracaoPreferenciaCanal>($"""
            DECLARE @Usuario uniqueidentifier = {usuario};
            DECLARE @Canal varchar(20) = {canal};
            DECLARE @Tipo varchar(80) = {tipo};
            DECLARE @Categoria varchar(40) = {categoria};
            DECLARE @Habilitada bit = {habilitada};

            SET NOCOUNT ON;
            IF @@TRANCOUNT = 0 THROW 51000, N'A alteração requer uma transação.', 1;
            IF (@Tipo IS NULL AND @Categoria IS NULL) OR (@Tipo IS NOT NULL AND @Categoria IS NOT NULL)
                THROW 51001, N'Informe um tipo ou uma categoria.', 1;

            IF NOT EXISTS (SELECT 1 FROM usuarios.Usuarios WITH (UPDLOCK,HOLDLOCK)
                WHERE UsuarioId = @Usuario AND StatusConta = 2 AND EmailConfirmado = 1)
            BEGIN
                SELECT -1 AS Resultado, 0 AS Alteradas;
                RETURN;
            END;

            DECLARE @eventos TABLE (TipoId int PRIMARY KEY, CanalId tinyint, Disponivel bit, Obrigatorio bit);
            INSERT @eventos (TipoId, CanalId, Disponivel, Obrigatorio)
            SELECT TipoNotificacaoId, CanalNotificacaoId, Disponivel, Obrigatorio
            FROM notificacoes.PreferenciasCanal(@Usuario, @Canal)
            WHERE (@Tipo IS NULL OR Tipo = @Tipo) AND (@Categoria IS NULL OR Categoria = @Categoria);

            IF NOT EXISTS (SELECT 1 FROM @eventos)
            BEGIN
                SELECT -1 AS Resultado, 0 AS Alteradas;
                RETURN;
            END;
            IF @Tipo IS NOT NULL AND EXISTS (SELECT 1 FROM @eventos WHERE Disponivel = 0 OR Obrigatorio = 1)
            BEGIN
                SELECT -2 AS Resultado, 0 AS Alteradas;
                RETURN;
            END;

            DELETE @eventos WHERE Disponivel = 0 OR Obrigatorio = 1;
            DECLARE @alteradas int = 0;
            IF @Habilitada IS NULL
            BEGIN
                DELETE p FROM notificacoes.PreferenciasUsuario p JOIN @eventos e
                    ON e.TipoId = p.TipoNotificacaoId AND e.CanalId = p.CanalNotificacaoId
                WHERE p.UsuarioId = @Usuario;
                SET @alteradas = @@ROWCOUNT;
            END
            ELSE
            BEGIN
                UPDATE p SET Habilitada = @Habilitada, DataAlteracao = SYSUTCDATETIME()
                FROM notificacoes.PreferenciasUsuario p JOIN @eventos e
                    ON e.TipoId = p.TipoNotificacaoId AND e.CanalId = p.CanalNotificacaoId
                WHERE p.UsuarioId = @Usuario AND p.Habilitada <> @Habilitada;
                SET @alteradas = @@ROWCOUNT;

                INSERT notificacoes.PreferenciasUsuario (UsuarioId, TipoNotificacaoId, CanalNotificacaoId, Habilitada)
                SELECT @Usuario, e.TipoId, e.CanalId, @Habilitada FROM @eventos e
                WHERE NOT EXISTS (SELECT 1 FROM notificacoes.PreferenciasUsuario p
                    WHERE p.UsuarioId = @Usuario AND p.TipoNotificacaoId = e.TipoId AND p.CanalNotificacaoId = e.CanalId);
                SET @alteradas += @@ROWCOUNT;
            END;
            SELECT 0 AS Resultado, @alteradas AS Alteradas;
            """).ToListAsync(ct);
        await tx.CommitAsync(ct);
        return resultado.Single();
    }

    private IQueryable<PreferenciaCanal> Preferencias(Guid usuario, string canal)
        => db.Database.SqlQuery<PreferenciaCanal>($"""
            SELECT Tipo, Nome, Categoria, NomeCategoria, OrdemExibicao, Descricao, Disponivel, Obrigatorio, Preferencia, Efetiva
            FROM notificacoes.PreferenciasCanal({usuario}, {canal})
            """);

    private IQueryable<CategoriaCanal> Categorias(Guid usuario, string canal)
        => db.Database.SqlQuery<CategoriaCanal>($"""
            SELECT Categoria AS Codigo, NomeCategoria AS Nome, COUNT(*) AS Tipos,
                COUNT(CASE WHEN Efetiva = 1 THEN 1 END) AS Efetivas,
                COUNT(CASE WHEN Obrigatorio = 1 THEN 1 END) AS Obrigatorias
            FROM notificacoes.PreferenciasCanal({usuario}, {canal}) GROUP BY Categoria, NomeCategoria
            """);
}
