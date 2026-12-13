using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Admin;

public sealed record IncidenteAdmin(Guid IncidenteId, Guid CriadoPor, string Titulo, string Impacto, string Estado,
    DateTimeOffset CriadoEm, DateTimeOffset AlteradoEm, DateTimeOffset? PublicadoEm, DateTimeOffset? ResolvidoEm, byte[] VersaoRegistro);
public sealed record IncidentePublico(Guid IncidenteId, string Titulo, string Impacto, string Estado,
    DateTimeOffset PublicadoEm, DateTimeOffset AlteradoEm, DateTimeOffset? ResolvidoEm);
public sealed record AtualizacaoPublicaIncidente(long AtualizacaoId, string Estado, string Mensagem, DateTimeOffset RegistradaEm);
public sealed record DetalheIncidentePublico(IncidentePublico Incidente, List<AtualizacaoPublicaIncidente> Atualizacoes);
public sealed record ResumoIncidentes(int Leves, int Parciais, int Graves);

public sealed class IncidentesPublicos(ParallelMeDbContext db)
{
    private const string Consultar = "SISTEMA.CONSULTAR_MANUTENCOES";
    private const string Gerir = "SISTEMA.GERIR_MANUTENCOES";
    private const int TamanhoPagina = 30;

    public Task<bool> PodeConsultarAsync(Guid operador, CancellationToken ct) => PermitidoAsync(operador, Consultar, ct);

    public Task<List<IncidenteAdmin>> ListarAsync(string? estado, int pagina, CancellationToken ct)
        => Admin().Where(i => estado == null || i.Estado == estado).OrderByDescending(i => i.AlteradoEm).ThenBy(i => i.IncidenteId)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);

    public Task<IncidenteAdmin?> ObterAsync(Guid id, CancellationToken ct) => Admin().SingleOrDefaultAsync(i => i.IncidenteId == id, ct);

    public Task<List<IncidentePublico>> PublicadosAsync(bool incluirResolvidos, int pagina, CancellationToken ct)
        => Publicados().Where(i => incluirResolvidos || i.Estado != "RESOLVIDO")
            .OrderByDescending(i => i.PublicadoEm).ThenBy(i => i.IncidenteId)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);

    public async Task<DetalheIncidentePublico?> DetalharPublicadoAsync(Guid id, int pagina, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var incidente = await Publicados().SingleOrDefaultAsync(i => i.IncidenteId == id, ct);
        if (incidente is null)
            return null;
        var atualizacoes = await db.Database.SqlQuery<AtualizacaoPublicaIncidente>($"""
            SELECT AtualizacaoId, Estado, Mensagem, TODATETIMEOFFSET(RegistradaEm, '+00:00') AS RegistradaEm
            FROM admin.AtualizacoesIncidente WHERE IncidenteId = {id}
            """).OrderByDescending(a => a.AtualizacaoId).Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);
        await tx.CommitAsync(ct);
        return new(incidente, atualizacoes);
    }

    public Task<ResumoIncidentes> ResumoAsync(CancellationToken ct)
        => db.Database.SqlQueryRaw<ResumoIncidentes>("""
            SELECT COUNT(CASE WHEN Impacto = 'LEVE' THEN 1 END) AS Leves,
                COUNT(CASE WHEN Impacto = 'PARCIAL' THEN 1 END) AS Parciais,
                COUNT(CASE WHEN Impacto = 'GRAVE' THEN 1 END) AS Graves
            FROM admin.IncidentesPublicos WHERE PublicadoEm IS NOT NULL AND ResolvidoEm IS NULL
            """).SingleAsync(ct);

    public async Task<(StatusAviso Status, IncidenteAdmin? Dados)> CriarAsync(Guid operador, Guid id,
        string titulo, string impacto, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (!await PodeGerirAsync(operador, ct))
            return (StatusAviso.Proibido, null);
        var anterior = await BloquearAsync(id, ct);
        if (anterior is not null)
            return anterior.CriadoPor == operador && anterior.Titulo == titulo && anterior.Impacto == impacto
                ? (StatusAviso.Sucesso, anterior) : (StatusAviso.Conflito, null);

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT admin.IncidentesPublicos (IncidenteId, CriadoPor, Titulo, Impacto)
            VALUES ({id}, {operador}, {titulo}, {impacto});
            """, ct);
        await AuditarAsync(operador, id, "CRIAR_INCIDENTE", new { titulo, impacto }, ct);
        var atual = await ObterAsync(id, ct);
        await tx.CommitAsync(ct);
        return (StatusAviso.Sucesso, atual);
    }

    public Task<(StatusAviso Status, IncidenteAdmin? Dados)> EditarAsync(Guid operador, Guid id, byte[] versao,
        string titulo, string impacto, CancellationToken ct)
        => AlterarAsync(operador, id, versao, async anterior =>
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE admin.IncidentesPublicos SET Titulo = {titulo}, Impacto = {impacto}, AlteradoEm = SYSUTCDATETIME()
                WHERE IncidenteId = {id};
                """, ct);
            await AuditarAsync(operador, id, "EDITAR_INCIDENTE", new { titulo, impacto }, ct);
            return true;
        }, ct);

    public Task<(StatusAviso Status, IncidenteAdmin? Dados)> AtualizarAsync(Guid operador, Guid id, byte[] versao,
        string estado, string mensagem, CancellationToken ct)
        => AlterarAsync(operador, id, versao, async anterior =>
        {
            if (anterior.Estado == "RASCUNHO" && estado != "INVESTIGANDO")
                return false;

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DECLARE @agora datetime2(3) = SYSUTCDATETIME();
                UPDATE admin.IncidentesPublicos
                SET Estado = {estado}, AlteradoEm = @agora, PublicadoEm = COALESCE(PublicadoEm, @agora),
                    ResolvidoEm = CASE WHEN {estado} = 'RESOLVIDO' THEN @agora END
                WHERE IncidenteId = {id};
                INSERT admin.AtualizacoesIncidente (IncidenteId, OperadorId, Estado, Mensagem, RegistradaEm)
                VALUES ({id}, {operador}, {estado}, {mensagem}, @agora);
                """, ct);
            await AuditarAsync(operador, id, "ATUALIZAR_INCIDENTE", new { anterior = anterior.Estado, estado }, ct);
            return true;
        }, ct);

    private async Task<(StatusAviso Status, IncidenteAdmin? Dados)> AlterarAsync(Guid operador, Guid id, byte[] versao,
        Func<IncidenteAdmin, Task<bool>> gravar, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await PodeGerirAsync(operador, ct))
            return (StatusAviso.Proibido, null);
        var anterior = await BloquearAsync(id, ct);
        if (anterior is null)
            return (StatusAviso.Ausente, null);
        if (anterior.Estado == "RESOLVIDO" || !anterior.VersaoRegistro.AsSpan().SequenceEqual(versao) || !await gravar(anterior))
            return (StatusAviso.Conflito, null);
        var atual = await ObterAsync(id, ct);
        await tx.CommitAsync(ct);
        return (StatusAviso.Sucesso, atual);
    }

    private async Task<IncidenteAdmin?> BloquearAsync(Guid id, CancellationToken ct)
    {
        if (!await db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] FROM admin.IncidentesPublicos WITH (UPDLOCK,HOLDLOCK) WHERE IncidenteId = {id}
            """).AnyAsync(ct))
            return null;
        return await ObterAsync(id, ct);
    }

    private async Task<bool> PodeGerirAsync(Guid operador, CancellationToken ct)
        => await PodeConsultarAsync(operador, ct) && await PermitidoAsync(operador, Gerir, ct);

    private Task<bool> PermitidoAsync(Guid operador, string permissao, CancellationToken ct)
        => db.Database.SqlQuery<int>($"SELECT Permitido AS [Value] FROM admin.PermissaoAtiva({operador}, {permissao})").AnyAsync(ct);

    private Task AuditarAsync(Guid operador, Guid id, string acao, object dados, CancellationToken ct)
        => db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT admin.AuditoriaAdministrativa (AdministradorUsuarioId, Acao, Modulo, Entidade, EntidadeId, DadosNovos)
            VALUES ({operador}, {acao}, 'SISTEMA', 'INCIDENTE_PUBLICO', {id.ToString("D")}, {JsonSerializer.Serialize(dados)});
            """, ct);

    private IQueryable<IncidenteAdmin> Admin() => db.Database.SqlQueryRaw<IncidenteAdmin>("""
        SELECT IncidenteId, CriadoPor, Titulo, Impacto, Estado, TODATETIMEOFFSET(CriadoEm, '+00:00') AS CriadoEm,
            TODATETIMEOFFSET(AlteradoEm, '+00:00') AS AlteradoEm, TODATETIMEOFFSET(PublicadoEm, '+00:00') AS PublicadoEm,
            TODATETIMEOFFSET(ResolvidoEm, '+00:00') AS ResolvidoEm, VersaoRegistro FROM admin.IncidentesPublicos
        """);

    private IQueryable<IncidentePublico> Publicados() => db.Database.SqlQueryRaw<IncidentePublico>("""
        SELECT IncidenteId, Titulo, Impacto, Estado, TODATETIMEOFFSET(PublicadoEm, '+00:00') AS PublicadoEm,
            TODATETIMEOFFSET(AlteradoEm, '+00:00') AS AlteradoEm, TODATETIMEOFFSET(ResolvidoEm, '+00:00') AS ResolvidoEm
        FROM admin.IncidentesPublicos WHERE PublicadoEm IS NOT NULL
        """);
}
