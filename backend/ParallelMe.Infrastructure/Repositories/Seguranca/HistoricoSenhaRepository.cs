using System.Data;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Seguranca;
using ParallelMe.Application.DTOs.Seguranca;
using ParallelMe.Application.Exceptions;
using ParallelMe.Domain.Entities.Usuarios;
using ParallelMe.Infrastructure.Data;
namespace ParallelMe.Infrastructure.Repositories.Seguranca;
public sealed class HistoricoSenhaRepository(ParallelMeDbContext context) : IHistoricoSenhaRepository
{
    private static CredencialHistorico Dados(Credencial c) => new(c.PasswordHash, c.AlgoritmoHash,
        c.ParametrosHash, c.DataUltimaAlteracaoSenha, c.DataAlteracao, c.ExigirTrocaSenha);
    private static SenhaAnterior Dados(HistoricoSenha h) => new(h.HistoricoSenhaId, h.PasswordHash,
        h.AlgoritmoHash, h.ParametrosHash, h.DataRegistro);
    private static void ValidarLimite(int limite)
    {
        if (limite is < 5 or > 24) throw new ArgumentOutOfRangeException(nameof(limite));
    }
    public async Task<HistoricoSenhaDados?> ObterAsync(Guid usuarioId, int limite, CancellationToken ct = default)
    {
        ValidarLimite(limite);
        var c = await context.Credenciais.AsNoTracking().SingleOrDefaultAsync(x => x.UsuarioId == usuarioId, ct);
        if (c is null) return null;
        var anteriores = await context.HistoricoSenhas.AsNoTracking().Where(x => x.UsuarioId == usuarioId)
            .OrderByDescending(x => x.DataRegistro).ThenByDescending(x => x.HistoricoSenhaId).Take(limite).ToListAsync(ct);
        return new(usuarioId, Dados(c), Array.AsReadOnly(anteriores.Select(Dados).ToArray()));
    }
    public async Task AplicarAsync(AlteracaoSenhaPreparada alteracao, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        ValidarLimite(alteracao.Limite);
        // O contexto deve estar livre de alterações pendentes; a operação não pode
        // persistir inadvertidamente outras entidades via SaveChanges.
        if (context.ChangeTracker.HasChanges()) throw new InvalidOperationException("Existem alterações pendentes no contexto.");
        if (context.Database.CurrentTransaction is not null)
        {
            await AplicarInternoAsync(alteracao, ct);
            return;
        }
        if (System.Transactions.Transaction.Current is not null)
            throw new InvalidOperationException("Utilize uma transação explícita do EF Core.");
        await using var tx = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await AplicarInternoAsync(alteracao, ct);
        await tx.CommitAsync(ct);
    }
    private async Task AplicarInternoAsync(AlteracaoSenhaPreparada a, CancellationToken ct)
    {
        var id = a.Original.UsuarioId;
        var usuario = await context.Usuarios.FromSqlInterpolated($"SELECT * FROM [usuarios].[Usuarios] WITH (UPDLOCK, HOLDLOCK) WHERE [UsuarioId] = {id}")
            .AsNoTracking().SingleOrDefaultAsync(ct);
        var credencial = await context.Credenciais.FromSqlInterpolated($"SELECT * FROM [usuarios].[Credenciais] WITH (UPDLOCK, HOLDLOCK) WHERE [UsuarioId] = {id}")
            .AsNoTracking().SingleOrDefaultAsync(ct);
        if (usuario is null || credencial is null || Dados(credencial) != a.Original.Credencial)
            throw new AlteracaoSenhaConcorrenteException();
        var historico = await context.HistoricoSenhas.FromSqlInterpolated($"SELECT * FROM [usuarios].[HistoricoSenhas] WITH (UPDLOCK, HOLDLOCK) WHERE [UsuarioId] = {id}")
            .AsNoTracking().OrderByDescending(x => x.DataRegistro).ThenByDescending(x => x.HistoricoSenhaId).ToListAsync(ct);
        if (!historico.Take(a.Limite).Select(Dados).SequenceEqual(a.Original.Anteriores))
            throw new AlteracaoSenhaConcorrenteException();
        // Evita entidades rastreadas obsoletas após operações diretas no banco.
        if (context.ChangeTracker.Entries<Credencial>().Any(e => e.Entity.UsuarioId == id) ||
            context.ChangeTracker.Entries<HistoricoSenha>().Any(e => e.Entity.UsuarioId == id))
            throw new InvalidOperationException("A credencial e o histórico devem estar sem rastreamento.");
        var anterior = HistoricoSenha.Criar(id, credencial.PasswordHash, credencial.AlgoritmoHash, credencial.ParametrosHash);
        var registro = historico.Count > 0 && historico[0].DataRegistro > anterior.DataRegistro
            ? historico[0].DataRegistro : anterior.DataRegistro;
        credencial.AlterarSenha(a.NovoHash.PasswordHash, a.NovoHash.AlgoritmoHash, a.NovoHash.ParametrosHash);
        // SQL parametrizado, sem expor os valores em mensagens de erro.
        await context.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO [usuarios].[HistoricoSenhas] ([UsuarioId],[PasswordHash],[AlgoritmoHash],[ParametrosHash],[DataRegistro]) VALUES ({id},{anterior.PasswordHash},{anterior.AlgoritmoHash},{anterior.ParametrosHash},{registro})", ct);
        var linhas = await context.Credenciais.Where(x => x.UsuarioId == id).ExecuteUpdateAsync(s => s
            .SetProperty(x => x.PasswordHash, credencial.PasswordHash)
            .SetProperty(x => x.AlgoritmoHash, credencial.AlgoritmoHash)
            .SetProperty(x => x.ParametrosHash, credencial.ParametrosHash)
            .SetProperty(x => x.DataAlteracao, credencial.DataAlteracao)
            .SetProperty(x => x.DataUltimaAlteracaoSenha, credencial.DataUltimaAlteracaoSenha)
            .SetProperty(x => x.ExigirTrocaSenha, false), ct);
        if (linhas != 1) throw new AlteracaoSenhaConcorrenteException();
        // Mantém a credencial recém-arquivada mesmo se o relógio retroceder:
        // remove apenas registros antigos que excedem as vagas restantes.
        var excluir = historico.Skip(a.Limite - 1).Select(x => x.HistoricoSenhaId).ToArray();
        if (excluir.Length > 0)
            await context.HistoricoSenhas.Where(x => x.UsuarioId == id && excluir.Contains(x.HistoricoSenhaId)).ExecuteDeleteAsync(ct);
    }
}
