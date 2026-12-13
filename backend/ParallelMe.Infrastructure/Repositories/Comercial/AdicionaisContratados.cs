using Microsoft.EntityFrameworkCore;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Vidas;

namespace ParallelMe.Infrastructure.Repositories.Comercial;

public sealed record VidaAdicionalContratada(Guid Id, Guid AssinaturaId, string Status, decimal ValorMensal,
    string Moeda, DateTime? Inicio, DateTime? Fim, bool CancelamentoAgendado, DateTime? CancelamentoEfetivo,
    DateTime ContratadaEm);
public sealed record EspacoAdicionalContratado(long Id, int PacoteId, string NomePacote, long BytesPacote, string Status,
    DateTime Inicio, DateTime? Fim, DateTime? Cancelamento, DateTime? ProximaRenovacao, DateTime ContratadoEm);

public sealed class AdicionaisContratados(ParallelMeDbContext db)
{
    public Task<List<VidaAdicionalContratada>> VidasAsync(Guid usuario, string? status, int pagina, CancellationToken ct) =>
        Vidas(usuario).Where(a => status == null || a.Status == status).OrderByDescending(a => a.ContratadaEm)
            .ThenBy(a => a.Id).Skip((pagina - 1) * 30).Take(30).ToListAsync(ct);

    public Task<VidaAdicionalContratada?> VidaAsync(Guid usuario, Guid id, CancellationToken ct) =>
        Vidas(usuario).SingleOrDefaultAsync(a => a.Id == id, ct);

    public Task<List<EspacoAdicionalContratado>> EspacosAsync(Guid usuario, string? status, int pagina, CancellationToken ct) =>
        Espacos(usuario).Where(a => status == null || a.Status == status).OrderByDescending(a => a.ContratadoEm)
            .ThenBy(a => a.Id).Skip((pagina - 1) * 30).Take(30).ToListAsync(ct);

    public Task<EspacoAdicionalContratado?> EspacoAsync(Guid usuario, long id, CancellationToken ct) =>
        Espacos(usuario).SingleOrDefaultAsync(a => a.Id == id, ct);

    private IQueryable<VidaAdicionalContratada> Vidas(Guid usuario)
    {
        var elegiveis = new SegurancaVida(db).Elegiveis(usuario);
        return db.Database.SqlQuery<VidaAdicionalContratada>($"""
            SELECT v.AssinaturaVidaAdicionalId AS Id, v.AssinaturaId, v.StatusAdicional AS Status,
                v.ValorMensal, v.Moeda, v.DataInicioVigencia AS Inicio, v.DataFimVigencia AS Fim,
                v.CancelamentoAgendado, v.DataCancelamentoEfetivo AS CancelamentoEfetivo, v.DataCriacao AS ContratadaEm
            FROM assinaturas.AssinaturasVidasAdicionais v
            JOIN assinaturas.Assinaturas a ON a.AssinaturaId = v.AssinaturaId
            WHERE a.UsuarioId = {usuario}
            """).Where(_ => elegiveis.Any());
    }

    private IQueryable<EspacoAdicionalContratado> Espacos(Guid usuario)
    {
        var elegiveis = new SegurancaVida(db).Elegiveis(usuario);
        return db.Database.SqlQuery<EspacoAdicionalContratado>($"""
            SELECT a.AssinaturaEspacoId AS Id, a.PacoteEspacoId AS PacoteId, p.Nome AS NomePacote,
                p.EspacoBytes AS BytesPacote, a.StatusAssinatura AS Status, a.DataInicio AS Inicio,
                a.DataFimPeriodo AS Fim, a.DataCancelamento AS Cancelamento, a.ProximaRenovacao, a.DataCriacao AS ContratadoEm
            FROM armazenamento.AssinaturasEspaco a JOIN armazenamento.PacotesEspaco p ON p.PacoteEspacoId = a.PacoteEspacoId
            WHERE a.UsuarioId = {usuario}
            """).Where(_ => elegiveis.Any());
    }
}
