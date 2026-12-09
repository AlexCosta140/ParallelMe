using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Seguranca;
using ParallelMe.Domain.Entities.Seguranca;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Seguranca;

public sealed class GestaoSessoes(ParallelMeDbContext db, IAutenticacaoRepository autenticacao) : IGestaoSessoes
{
    private const int TamanhoPagina = 30;

    public async Task<IReadOnlyList<SessaoResumo>> ListarAsync(Guid usuario, Guid atual, int pagina, CancellationToken ct)
    {
        var agora = DateTime.UtcNow;
        return await db.Sessoes.AsNoTracking()
            .Where(s => s.UsuarioId == usuario && s.StatusSessao == Sessao.StatusAtiva && s.DataExpiracao > agora)
            .OrderByDescending(s => s.SessaoId == atual)
            .ThenByDescending(s => s.UltimaAtividade).ThenBy(s => s.SessaoId)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina)
            .Select(s => new SessaoResumo(s.SessaoId, s.DispositivoId, s.UserAgent,
                DateTime.SpecifyKind(s.DataCriacao, DateTimeKind.Utc),
                DateTime.SpecifyKind(s.UltimaAtividade, DateTimeKind.Utc),
                DateTime.SpecifyKind(s.DataExpiracao, DateTimeKind.Utc), s.SessaoId == atual))
            .ToListAsync(ct);
    }

    public async Task<bool> EncerrarAsync(Guid usuario, Guid sessao, CancellationToken ct)
    {
        if (!await db.Sessoes.AsNoTracking().AnyAsync(s => s.UsuarioId == usuario && s.SessaoId == sessao, ct))
            return false;

        await autenticacao.EncerrarSessaoAsync(sessao, "LOGOUT_REMOTO", ct);
        return true;
    }
}
