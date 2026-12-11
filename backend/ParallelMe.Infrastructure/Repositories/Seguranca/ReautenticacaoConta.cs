using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Seguranca;
using ParallelMe.Domain.Entities.Seguranca;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Vidas;

namespace ParallelMe.Infrastructure.Repositories.Seguranca;

internal static class ReautenticacaoConta
{
    internal static async Task<Sessao?> VerificarAsync(ParallelMeDbContext db, IPasswordHasher hasher,
        Guid usuario, Guid sessao, string senha, CancellationToken ct)
    {
        if (!await new SegurancaVida(db).BloquearUsuario(usuario, ct))
            return null;

        var agora = DateTime.UtcNow;
        var sessaoAtual = await db.Sessoes.AsNoTracking().SingleOrDefaultAsync(s =>
            s.UsuarioId == usuario && s.SessaoId == sessao && s.StatusSessao == Sessao.StatusAtiva &&
            s.DataExpiracao > agora, ct);
        var credencial = await db.Credenciais.AsNoTracking().SingleOrDefaultAsync(c => c.UsuarioId == usuario, ct);
        return sessaoAtual is not null && credencial is not null && hasher.VerificarSenha(senha, credencial.PasswordHash,
            credencial.AlgoritmoHash, credencial.ParametrosHash) ? sessaoAtual : null;
    }
}
