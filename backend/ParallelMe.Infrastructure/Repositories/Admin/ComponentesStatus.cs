using System.Data;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Admin;

public sealed record ComponenteStatus(Guid ComponenteId, string Slug, string Nome, string? Descricao,
    int Ordem, bool Ativo, byte[] VersaoRegistro);
public sealed record ComponentePublico(string Slug, string Nome, string? Descricao, int Ordem, int ImpactoAtual);

public sealed class ComponentesStatus(ParallelMeDbContext db, IncidentesPublicos incidentes)
{
    private const int Pagina = 30;

    public Task<bool> PodeConsultarAsync(Guid operador, CancellationToken ct) => incidentes.PodeConsultarAsync(operador, ct);
    public Task<List<ComponenteStatus>> ListarAsync(bool incluirInativos, int pagina, CancellationToken ct) =>
        Componentes().Where(c => incluirInativos || c.Ativo).OrderBy(c => c.Ordem).ThenBy(c => c.Slug)
            .Skip((pagina - 1) * Pagina).Take(Pagina).ToListAsync(ct);

    public Task<ComponenteStatus?> ObterAsync(Guid id, CancellationToken ct) =>
        Componentes().SingleOrDefaultAsync(c => c.ComponenteId == id, ct);

    public async Task<List<ComponenteStatus>?> DoIncidenteAsync(Guid incidente, int pagina, CancellationToken ct)
    {
        if (await incidentes.ObterAsync(incidente, ct) is null)
            return null;
        return await db.Database.SqlQuery<ComponenteStatus>($"""
            SELECT c.ComponenteId, c.Slug, c.Nome, c.Descricao, c.Ordem, c.Ativo, c.VersaoRegistro
            FROM admin.ComponentesStatus c JOIN admin.ComponentesIncidente v ON v.ComponenteId = c.ComponenteId
            WHERE v.IncidenteId = {incidente}
            """).OrderBy(c => c.Ordem).ThenBy(c => c.Slug)
            .Skip((pagina - 1) * Pagina).Take(Pagina).ToListAsync(ct);
    }

    public Task<List<ComponentePublico>> PublicosAsync(int pagina, CancellationToken ct) =>
        Publicos().OrderBy(c => c.Ordem).ThenBy(c => c.Slug).Skip((pagina - 1) * Pagina).Take(Pagina).ToListAsync(ct);

    public Task<ComponentePublico?> PublicoAsync(string slug, CancellationToken ct) =>
        Publicos().SingleOrDefaultAsync(c => c.Slug == slug, ct);

    public async Task<List<IncidentePublico>?> IncidentesAsync(string slug, bool incluirResolvidos, int pagina, CancellationToken ct)
    {
        if (!await Publicos().AnyAsync(c => c.Slug == slug, ct))
            return null;
        return await db.Database.SqlQuery<IncidentePublico>($"""
            SELECT i.IncidenteId, i.Titulo, i.Impacto, i.Estado, TODATETIMEOFFSET(i.PublicadoEm, '+00:00') AS PublicadoEm,
                TODATETIMEOFFSET(i.AlteradoEm, '+00:00') AS AlteradoEm, TODATETIMEOFFSET(i.ResolvidoEm, '+00:00') AS ResolvidoEm
            FROM admin.IncidentesPublicos i JOIN admin.ComponentesIncidente v ON v.IncidenteId = i.IncidenteId
            JOIN admin.ComponentesStatus c ON c.ComponenteId = v.ComponenteId
            WHERE c.Slug = {slug} AND c.Ativo = 1 AND i.PublicadoEm IS NOT NULL
                AND ({incluirResolvidos} = 1 OR i.ResolvidoEm IS NULL)
            """).OrderByDescending(i => i.PublicadoEm).ThenBy(i => i.IncidenteId)
            .Skip((pagina - 1) * Pagina).Take(Pagina).ToListAsync(ct);
    }

    public Task<StatusAviso> SalvarAsync(Guid operador, Guid id, string slug, string nome, string? descricao,
        int ordem, bool ativo, byte[]? versao, CancellationToken ct) =>
        GravarAsync(operador, id, versao is null ? "CRIAR_COMPONENTE_STATUS" : "EDITAR_COMPONENTE_STATUS", new { slug, nome, ativo },
            async () =>
            {
                if (versao is null)
                {
                    await db.Database.ExecuteSqlInterpolatedAsync($"""
                        INSERT admin.ComponentesStatus (ComponenteId, Slug, Nome, Descricao, Ordem)
                        VALUES ({id}, {slug}, {nome}, {descricao}, {ordem});
                        """, ct);
                    return StatusAviso.Sucesso;
                }

                var atual = await ObterAsync(id, ct);
                if (atual is null)
                    return StatusAviso.Ausente;
                var linhas = await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE admin.ComponentesStatus SET Nome = {nome}, Descricao = {descricao}, Ordem = {ordem}, Ativo = {ativo}
                    WHERE ComponenteId = {id} AND VersaoRegistro = {versao};
                    """, ct);
                return linhas == 1 ? StatusAviso.Sucesso : StatusAviso.Conflito;
            }, ct);

    public Task<StatusAviso> VincularAsync(Guid operador, Guid incidente, Guid componente, bool vincular, CancellationToken ct) =>
        GravarAsync(operador, incidente, vincular ? "VINCULAR_COMPONENTE_STATUS" : "REMOVER_COMPONENTE_STATUS", new { componente },
            async () =>
            {
                var atual = await incidentes.ObterAsync(incidente, ct);
                var servico = await ObterAsync(componente, ct);
                if (atual is null || servico is null)
                    return StatusAviso.Ausente;
                if (atual.Estado == "RESOLVIDO" || (vincular && !servico.Ativo))
                    return StatusAviso.Conflito;

                if (vincular)
                {
                    await db.Database.ExecuteSqlInterpolatedAsync($"""
                        IF NOT EXISTS (SELECT 1 FROM admin.ComponentesIncidente WITH (UPDLOCK,HOLDLOCK)
                            WHERE IncidenteId = {incidente} AND ComponenteId = {componente})
                            INSERT admin.ComponentesIncidente (IncidenteId, ComponenteId) VALUES ({incidente}, {componente});
                        """, ct);
                }
                else
                {
                    await db.Database.ExecuteSqlInterpolatedAsync($"""
                        DELETE admin.ComponentesIncidente WHERE IncidenteId = {incidente} AND ComponenteId = {componente};
                        """, ct);
                }
                return StatusAviso.Sucesso;
            }, ct);

    private async Task<StatusAviso> GravarAsync(Guid operador, Guid id, string acao, object dados, Func<Task<StatusAviso>> gravar,
        CancellationToken ct)
    {
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            const string gerir = "SISTEMA.GERIR_MANUTENCOES";
            if (!await PodeConsultarAsync(operador, ct) || !await db.Database.SqlQuery<int>($"""
                SELECT Permitido AS [Value] FROM admin.PermissaoAtiva({operador}, {gerir})
                """).AnyAsync(ct))
                return StatusAviso.Proibido;
            var resultado = await gravar();
            if (resultado != StatusAviso.Sucesso)
                return resultado;
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT admin.AuditoriaAdministrativa (AdministradorUsuarioId, Acao, Modulo, Entidade, EntidadeId, DadosNovos)
                VALUES ({operador}, {acao}, 'SISTEMA', 'COMPONENTE_STATUS', {id.ToString("D")}, {JsonSerializer.Serialize(dados)});
                """, ct);
            await tx.CommitAsync(ct);
            return StatusAviso.Sucesso;
        }
        catch (SqlException ex) when (ex.Number is 2601 or 2627 or 1205)
        {
            return StatusAviso.Conflito;
        }
    }

    private IQueryable<ComponenteStatus> Componentes() => db.Database.SqlQueryRaw<ComponenteStatus>("""
        SELECT ComponenteId, Slug, Nome, Descricao, Ordem, Ativo, VersaoRegistro FROM admin.ComponentesStatus
        """);

    private IQueryable<ComponentePublico> Publicos() => db.Database.SqlQueryRaw<ComponentePublico>("""
        SELECT Slug, Nome, Descricao, Ordem, ImpactoAtual FROM admin.EstadoPublicoComponentes
        """);
}
