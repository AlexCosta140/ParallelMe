using System.Data;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Admin;

public sealed record RegistroBackup(Guid BackupId, string Escopo, string Resultado, DateTimeOffset InicioEm,
    DateTimeOffset FimEm, DateTimeOffset? PontoRecuperacaoEm, Guid EvidenciaId, Guid RegistradoPor, DateTimeOffset RegistradoEm);

public sealed record RegistroEnsaio(Guid EnsaioId, Guid BackupId, string Escopo, DateTimeOffset IncidenteSimuladoEm,
    DateTimeOffset InicioEm, string Resultado, DateTimeOffset? FimEm, Guid? EvidenciaId, Guid IniciadoPor, Guid? ConcluidoPor,
    byte[] VersaoRegistro, long PerdaSimuladaMs, long? TempoRestauracaoMs)
{
    public bool? MetasAtendidas => Resultado switch
    {
        "VERIFICADO" => PerdaSimuladaMs <= ContinuidadeOperacional.MetaRpoMs && TempoRestauracaoMs <= ContinuidadeOperacional.MetaRtoMs,
        "FALHOU" => false,
        _ => null
    };
}

public sealed record PontoBackup(string Escopo, Guid? BackupId, DateTimeOffset? PontoRecuperacaoEm);
public sealed record ResumoContinuidade(string Escopo, DateTimeOffset? UltimoBackupConcluidoEm, bool BackupDiarioEmDia,
    int FalhasUltimosSeteDias, int EnsaiosEmCurso, RegistroEnsaio? UltimoEnsaioConcluido);

public enum StatusContinuidade { Sucesso, Proibido, Ausente, Invalido, Conflito }
public sealed record ResultadoContinuidade<T>(StatusContinuidade Status, T? Dados = default);

public sealed class ContinuidadeOperacional(ParallelMeDbContext db, TimeProvider relogio)
{
    internal const long MetaRpoMs = 15 * 60 * 1000;
    internal const long MetaRtoMs = 4 * 60 * 60 * 1000;
    private const string Consultar = "SISTEMA.CONSULTAR_CONTINUIDADE";
    private const string Registrar = "SISTEMA.REGISTRAR_CONTINUIDADE";
    private const int Pagina = 30;
    private static readonly string[] Escopos = ["BANCO", "ARQUIVOS"];

    public Task<ResultadoContinuidade<List<RegistroBackup>>> ListarAsync(Guid operador, string? escopo, string? resultado,
        int pagina, CancellationToken ct)
        => LerAsync(operador, async () => await Backups().Where(b => (escopo == null || b.Escopo == escopo) &&
                (resultado == null || b.Resultado == resultado))
            .OrderByDescending(b => b.FimEm).ThenBy(b => b.BackupId).Skip((pagina - 1) * Pagina).Take(Pagina).ToListAsync(ct), ct);

    public Task<ResultadoContinuidade<RegistroBackup>> ObterAsync(Guid operador, Guid id, CancellationToken ct)
        => LerAsync(operador, () => Backups().SingleOrDefaultAsync(b => b.BackupId == id, ct), ct);

    public async Task<ResultadoContinuidade<RegistroBackup>> RegistrarAsync(Guid operador, string escopo, string resultado,
        DateTimeOffset inicio, DateTimeOffset fim, DateTimeOffset? ponto, Guid evidencia, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (!await PodeRegistrarAsync(operador, ct))
            return new(StatusContinuidade.Proibido);

        if (!Escopos.Contains(escopo) || resultado is not ("CONCLUIDO" or "FALHOU") || evidencia == Guid.Empty ||
            inicio > fim || fim > relogio.GetUtcNow() ||
            (resultado == "CONCLUIDO" && (ponto is null || ponto > fim)) ||
            (resultado == "FALHOU" && ponto is not null))
            return new(StatusContinuidade.Invalido);

        inicio = Milissegundos(inicio);
        fim = Milissegundos(fim);
        ponto = ponto.HasValue ? Milissegundos(ponto.Value) : null;
        var anterior = await db.Database.SqlQuery<RegistroBackup>($"""
            SELECT * FROM admin.ExecucoesBackup WITH (UPDLOCK,HOLDLOCK) WHERE Escopo = {escopo} AND EvidenciaId = {evidencia}
            """).SingleOrDefaultAsync(ct);
        if (anterior is not null)
            return anterior.Resultado == resultado && anterior.InicioEm == inicio && anterior.FimEm == fim &&
                anterior.PontoRecuperacaoEm == ponto ? new(StatusContinuidade.Sucesso, anterior) : new(StatusContinuidade.Conflito);

        var id = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT admin.ExecucoesBackup (BackupId, Escopo, Resultado, InicioEm, FimEm, PontoRecuperacaoEm, EvidenciaId, RegistradoPor)
            VALUES ({id}, {escopo}, {resultado}, {inicio}, {fim}, {ponto}, {evidencia}, {operador})
            """, ct);
        var criado = await Backups().SingleAsync(b => b.BackupId == id, ct);
        await tx.CommitAsync(ct);
        return new(StatusContinuidade.Sucesso, criado);
    }

    public Task<ResultadoContinuidade<RegistroEnsaio>> ObterEnsaioAsync(Guid operador, Guid backup, Guid id, CancellationToken ct)
        => LerAsync(operador, () => Ensaios().SingleOrDefaultAsync(e => e.BackupId == backup && e.EnsaioId == id, ct), ct);

    public async Task<ResultadoContinuidade<List<RegistroEnsaio>>> EnsaiosBackupAsync(Guid operador, Guid backup, int pagina,
        CancellationToken ct)
    {
        if (!await PermitidoAsync(operador, Consultar, ct))
            return new(StatusContinuidade.Proibido);
        if (!await Backups().AnyAsync(b => b.BackupId == backup, ct))
            return new(StatusContinuidade.Ausente);
        return new(StatusContinuidade.Sucesso, await Ensaios().Where(e => e.BackupId == backup)
            .OrderByDescending(e => e.InicioEm).ThenBy(e => e.EnsaioId).Skip((pagina - 1) * Pagina).Take(Pagina).ToListAsync(ct));
    }

    public async Task<ResultadoContinuidade<RegistroEnsaio>> IniciarAsync(Guid operador, Guid backup, Guid ensaio,
        DateTimeOffset incidente, DateTimeOffset inicio, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (!await PodeRegistrarAsync(operador, ct))
            return new(StatusContinuidade.Proibido);
        if (ensaio == Guid.Empty || incidente > inicio || inicio > relogio.GetUtcNow())
            return new(StatusContinuidade.Invalido);
        var registro = await Backups().SingleOrDefaultAsync(b => b.BackupId == backup, ct);
        if (registro is null)
            return new(StatusContinuidade.Ausente);
        if (registro.PontoRecuperacaoEm is not { } ponto || incidente < ponto || inicio < registro.FimEm)
            return new(StatusContinuidade.Conflito);

        incidente = Milissegundos(incidente);
        inicio = Milissegundos(inicio);
        var anterior = await Ensaios(bloquear: true).SingleOrDefaultAsync(e => e.EnsaioId == ensaio, ct);
        if (anterior is not null)
            return anterior.BackupId == backup && anterior.IncidenteSimuladoEm == incidente && anterior.InicioEm == inicio
                ? new(StatusContinuidade.Sucesso, anterior) : new(StatusContinuidade.Conflito);

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT admin.EnsaiosRestauracao (EnsaioId, BackupId, IncidenteSimuladoEm, InicioEm, IniciadoPor)
            VALUES ({ensaio}, {backup}, {incidente}, {inicio}, {operador})
            """, ct);
        var criado = await Ensaios().SingleAsync(e => e.EnsaioId == ensaio, ct);
        await tx.CommitAsync(ct);
        return new(StatusContinuidade.Sucesso, criado);
    }

    public async Task<ResultadoContinuidade<RegistroEnsaio>> ConcluirAsync(Guid operador, Guid backup, Guid id,
        string resultado, DateTimeOffset fim, Guid evidencia, byte[] versao, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (!await PodeRegistrarAsync(operador, ct))
            return new(StatusContinuidade.Proibido);
        if (resultado is not ("VERIFICADO" or "FALHOU") || evidencia == Guid.Empty ||
            versao is not { Length: 8 } || fim > relogio.GetUtcNow())
            return new(StatusContinuidade.Invalido);

        var ensaio = await Ensaios(bloquear: true).SingleOrDefaultAsync(e => e.BackupId == backup && e.EnsaioId == id, ct);
        if (ensaio is null)
            return new(StatusContinuidade.Ausente);
        if (fim < ensaio.InicioEm)
            return new(StatusContinuidade.Invalido);
        fim = Milissegundos(fim);
        if (ensaio.Resultado != "EM_CURSO")
            return ensaio.Resultado == resultado && ensaio.FimEm == fim && ensaio.EvidenciaId == evidencia
                ? new(StatusContinuidade.Sucesso, ensaio) : new(StatusContinuidade.Conflito);
        if (!ensaio.VersaoRegistro.AsSpan().SequenceEqual(versao))
            return new(StatusContinuidade.Conflito);

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE admin.EnsaiosRestauracao SET Resultado = {resultado}, FimEm = {fim},
                EvidenciaId = {evidencia}, ConcluidoPor = {operador}
            WHERE EnsaioId = {id}
            """, ct);
        var concluido = await Ensaios().SingleAsync(e => e.EnsaioId == id, ct);
        await tx.CommitAsync(ct);
        return new(StatusContinuidade.Sucesso, concluido);
    }

    public Task<ResultadoContinuidade<List<RegistroEnsaio>>> PendentesAsync(Guid operador, string? escopo, int pagina, CancellationToken ct)
        => LerAsync(operador, async () => await Ensaios().Where(e => e.Resultado == "EM_CURSO" && (escopo == null || e.Escopo == escopo))
            .OrderBy(e => e.InicioEm).ThenBy(e => e.EnsaioId).Skip((pagina - 1) * Pagina).Take(Pagina).ToListAsync(ct), ct);

    public Task<ResultadoContinuidade<List<PontoBackup>>> PontosAsync(Guid operador, CancellationToken ct)
        => LerAsync(operador, async () => await db.Database.SqlQueryRaw<PontoBackup>("""
            SELECT s.Escopo, p.BackupId, p.PontoRecuperacaoEm
            FROM (VALUES ('BANCO'), ('ARQUIVOS')) s(Escopo)
            OUTER APPLY (SELECT TOP (1) b.BackupId, b.PontoRecuperacaoEm FROM admin.ExecucoesBackup b
                WHERE b.Escopo = s.Escopo AND b.Resultado = 'CONCLUIDO'
                ORDER BY b.PontoRecuperacaoEm DESC, b.FimEm DESC, b.BackupId) p
            ORDER BY s.Escopo
            """).ToListAsync(ct), ct);

    public Task<ResultadoContinuidade<List<ResumoContinuidade>>> ResumoAsync(Guid operador, CancellationToken ct)
        => LerAsync(operador, async () =>
        {
            var agora = relogio.GetUtcNow();
            var semana = agora.AddDays(-7);
            var linhas = new List<ResumoContinuidade>();
            foreach (var escopo in Escopos)
            {
                var backups = Backups().Where(b => b.Escopo == escopo);
                var ultimo = await backups.Where(b => b.Resultado == "CONCLUIDO").MaxAsync(b => (DateTimeOffset?)b.FimEm, ct);
                var falhas = await backups.CountAsync(b => b.Resultado == "FALHOU" && b.FimEm >= semana, ct);
                var ensaios = Ensaios().Where(e => e.Escopo == escopo);
                var pendentes = await ensaios.CountAsync(e => e.Resultado == "EM_CURSO", ct);
                var ultimoEnsaio = await ensaios.Where(e => e.FimEm != null).OrderByDescending(e => e.FimEm)
                    .ThenBy(e => e.EnsaioId).FirstOrDefaultAsync(ct);
                linhas.Add(new(escopo, ultimo, ultimo >= agora.AddDays(-1), falhas, pendentes, ultimoEnsaio));
            }
            return linhas;
        }, ct);

    private async Task<ResultadoContinuidade<T>> LerAsync<T>(Guid operador, Func<Task<T?>> consulta, CancellationToken ct) where T : class
    {
        if (!await PermitidoAsync(operador, Consultar, ct))
            return new(StatusContinuidade.Proibido);
        var dados = await consulta();
        return dados is null ? new(StatusContinuidade.Ausente) : new(StatusContinuidade.Sucesso, dados);
    }

    private static DateTimeOffset Milissegundos(DateTimeOffset data)
        => DateTimeOffset.FromUnixTimeMilliseconds(data.ToUnixTimeMilliseconds());

    private async Task<bool> PodeRegistrarAsync(Guid operador, CancellationToken ct)
        => await PermitidoAsync(operador, Consultar, ct) && await PermitidoAsync(operador, Registrar, ct);

    private Task<bool> PermitidoAsync(Guid operador, string perm, CancellationToken ct)
        => db.Database.SqlQuery<int>($"SELECT Permitido AS [Value] FROM admin.PermissaoAtiva({operador}, {perm})").AnyAsync(ct);

    private IQueryable<RegistroBackup> Backups()
        => db.Database.SqlQueryRaw<RegistroBackup>("SELECT * FROM admin.ExecucoesBackup");

    private IQueryable<RegistroEnsaio> Ensaios(bool bloquear = false)
    {
        var tabela = bloquear ? "admin.EnsaiosRestauracao e WITH (UPDLOCK,HOLDLOCK)" : "admin.EnsaiosRestauracao e";
        var sql = $"""
            SELECT e.EnsaioId, e.BackupId, b.Escopo, e.IncidenteSimuladoEm, e.InicioEm, e.Resultado, e.FimEm,
                e.EvidenciaId, e.IniciadoPor, e.ConcluidoPor, e.VersaoRegistro,
                DATEDIFF_BIG(millisecond, b.PontoRecuperacaoEm, e.IncidenteSimuladoEm) AS PerdaSimuladaMs,
                DATEDIFF_BIG(millisecond, e.IncidenteSimuladoEm, e.FimEm) AS TempoRestauracaoMs
            FROM {tabela} JOIN admin.ExecucoesBackup b ON b.BackupId = e.BackupId
            """;
        return db.Database.SqlQueryRaw<RegistroEnsaio>(sql);
    }
}
