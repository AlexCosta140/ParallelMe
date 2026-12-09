using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Usuarios;
using ParallelMe.Application.DTOs.Usuarios;
using ParallelMe.Application.Services.Usuarios;
using ParallelMe.Domain.Entities.Usuarios;
using ParallelMe.Infrastructure.Data;
namespace ParallelMe.Infrastructure.Repositories.Usuarios;
public sealed class OnboardingUsuarioRepository(ParallelMeDbContext db) : IOnboardingUsuarioRepository
{
    private IQueryable<Usuario> Elegiveis(Guid id)
    {
        var agora = DateTime.UtcNow;
        return db.Usuarios.Where(u => u.UsuarioId == id && u.StatusConta == StatusContaEnum.Ativa && u.EmailConfirmado &&
            (u.BloqueadoAte == null || u.BloqueadoAte <= agora) && u.Credencial != null && !u.Credencial.ExigirTrocaSenha);
    }
    private static DateTime? Utc(DateTime? d) => d.HasValue ? DateTime.SpecifyKind(d.Value, DateTimeKind.Utc) : null;
    private static JsonElement? Json(string? s)
    {
        if (s is null) return null;
        using var doc = JsonDocument.Parse(s);
        return doc.RootElement.Clone();
    }
    public async Task<OnboardingUsuarioResponse?> ObterAsync(Guid id, CancellationToken ct = default)
    {
        if (!await Elegiveis(id).AnyAsync(ct)) return null;
        var rows = await (from e in db.EtapasOnboarding.AsNoTracking()
                          where e.Ativa
                          join p in db.ProgressoOnboarding.AsNoTracking().Where(p => p.UsuarioId == id)
                          on e.EtapaOnboardingId equals p.EtapaOnboardingId into ps
                          from p in ps.DefaultIfEmpty()
                          orderby e.OrdemExibicao, e.EtapaOnboardingId
                          select new { Etapa = e, Progresso = p }).ToListAsync(ct);
        var etapas = rows.Select(x => { var e = x.Etapa; var p = x.Progresso;
            return new EtapaOnboardingResponse(e.EtapaOnboardingId, e.Codigo, e.Nome, e.Descricao, Json(e.Conteudo), e.Versao, e.OrdemExibicao, e.Obrigatoria, e.PermitePular, p?.Status ?? "NAO_INICIADA", Utc(p?.DataInicio), Utc(p?.DataConclusao), Utc(p?.DataIgnorada), Utc(p?.DataReabertura), p?.QuantidadeReaberturas ?? 0); }).ToList();
        if (etapas.GroupBy(e => e.Codigo, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1))
            throw new InvalidOperationException("Mais de uma versão ativa de uma etapa de onboarding.");
        int obrigatorias = etapas.Count(e => e.Obrigatoria), concluidas = etapas.Count(e => e.Status == "CONCLUIDA"), ignoradas = etapas.Count(e => e.Status == "IGNORADA"), obrigatoriasConcluidas = etapas.Count(e => e.Obrigatoria && e.Status == "CONCLUIDA");
        return new OnboardingUsuarioResponse(obrigatorias == obrigatoriasConcluidas, etapas.Count, obrigatorias, concluidas, ignoradas, obrigatoriasConcluidas, etapas.Count == 0 ? 100 : (int)Math.Round(100m * (concluidas + ignoradas) / etapas.Count), etapas);
    }
    public async Task<ResultadoAcaoOnboarding> AplicarAsync(Guid id, int etapaId, AcaoOnboardingRequest request, CancellationToken ct = default)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var usuario = await db.Usuarios.FromSqlInterpolated($"SELECT * FROM usuarios.Usuarios WITH (UPDLOCK, HOLDLOCK) WHERE UsuarioId = {id}").AsNoTracking().SingleOrDefaultAsync(ct);
        if (usuario is null || !await Elegiveis(id).AnyAsync(ct)) return ResultadoAcaoOnboarding.NaoEncontrado;
        var etapa = await db.EtapasOnboarding.FromSqlInterpolated($"SELECT * FROM usuarios.EtapasOnboarding WITH (HOLDLOCK) WHERE EtapaOnboardingId = {etapaId}").AsNoTracking().SingleOrDefaultAsync(ct);
        if (etapa is null || !etapa.Ativa) return ResultadoAcaoOnboarding.NaoEncontrado;
        if (await db.EtapasOnboarding.FromSqlInterpolated($"SELECT * FROM usuarios.EtapasOnboarding WITH (HOLDLOCK) WHERE Codigo = {etapa.Codigo} AND Ativa = 1").CountAsync(ct) != 1) return ResultadoAcaoOnboarding.Conflito;
        var p = await db.ProgressoOnboarding.SingleOrDefaultAsync(x => x.UsuarioId == id && x.EtapaOnboardingId == etapaId, ct);
        var novo = p is null;
        var agora = DateTime.UtcNow;
        p ??= new ProgressoOnboarding { ProgressoOnboardingId = Guid.NewGuid(), UsuarioId = id, EtapaOnboardingId = etapaId, DataCriacao = agora };
        var mudou = RegrasOnboarding.Aplicar(etapa, p, request, agora);
        if (mudou is null) return ResultadoAcaoOnboarding.Conflito;
        if (mudou.Value)
        {
            if (novo) db.ProgressoOnboarding.Add(p); else p.DataAlteracao = agora;
            await db.SaveChangesAsync(ct);
        }
        await tx.CommitAsync(ct);
        return ResultadoAcaoOnboarding.Sucesso;
    }
}
