using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Usuarios;
using ParallelMe.Application.DTOs.Usuarios;
using ParallelMe.Domain.Entities.Usuarios;
using ParallelMe.Infrastructure.Data;
namespace ParallelMe.Infrastructure.Repositories.Usuarios;
public sealed class PreferenciasUsuarioRepository(ParallelMeDbContext db) : IPreferenciasUsuarioRepository
{
    private IQueryable<Usuario> Elegiveis(Guid id)
    {
        var agora = DateTime.UtcNow;
        return db.Usuarios.Where(u => u.UsuarioId == id && u.StatusConta == StatusContaEnum.Ativa &&
            u.EmailConfirmado && (u.BloqueadoAte == null || u.BloqueadoAte <= agora) &&
            u.Credencial != null && !u.Credencial.ExigirTrocaSenha);
    }
    public async Task<PreferenciasUsuarioResponse?> ObterAsync(Guid id, CancellationToken ct = default)
    {
        if (!await Elegiveis(id).AnyAsync(ct)) return null;
        return await db.PreferenciasConta.AsNoTracking().Where(p => p.UsuarioId == id)
            .Select(p => new PreferenciasUsuarioResponse(p.TemaAplicativo, p.Idioma, p.FusoHorarioAutomatico, p.FusoHorarioId, p.FormatoData, p.FormatoRelogio, p.AltoContraste, p.MovimentoReduzido, p.EscalaTexto, p.LeitorTelaAprimorado)).SingleOrDefaultAsync(ct)
            ?? PreferenciasUsuarioResponse.Padrao;
    }
    public async Task<bool> AtualizarAsync(Guid id, PreferenciasUsuarioResponse dados, CancellationToken ct = default)
    {
        // Serializa alterações de preferências do mesmo usuário, inclusive a primeira inserção.
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var usuario = await db.Usuarios.FromSqlInterpolated($"SELECT * FROM usuarios.Usuarios WITH (UPDLOCK, HOLDLOCK) WHERE UsuarioId = {id}")
            .AsNoTracking().SingleOrDefaultAsync(ct);
        if (usuario is null || !await Elegiveis(id).AnyAsync(ct)) return false;
        var p = await db.PreferenciasConta.SingleOrDefaultAsync(x => x.UsuarioId == id, ct);
        if (dados == PreferenciasUsuarioResponse.Padrao)
        {
            if (p != null) db.PreferenciasConta.Remove(p);
        }
        else
        {
            if (p == null)
            {
                p = new PreferenciaConta { UsuarioId = id, DataCriacao = DateTime.UtcNow };
                db.PreferenciasConta.Add(p);
            }
            else p.DataAlteracao = DateTime.UtcNow;
            p.TemaAplicativo = dados.TemaAplicativo;
            p.Idioma = dados.Idioma;
            p.FusoHorarioAutomatico = dados.FusoHorarioAutomatico;
            p.FusoHorarioId = dados.FusoHorarioId;
            p.FormatoData = dados.FormatoData;
            p.FormatoRelogio = dados.FormatoRelogio;
            p.AltoContraste = dados.AltoContraste;
            p.MovimentoReduzido = dados.MovimentoReduzido;
            p.EscalaTexto = dados.EscalaTexto;
            p.LeitorTelaAprimorado = dados.LeitorTelaAprimorado;
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return true;
    }
}
