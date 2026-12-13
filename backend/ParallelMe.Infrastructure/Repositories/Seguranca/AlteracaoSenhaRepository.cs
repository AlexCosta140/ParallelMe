using ParallelMe.Infrastructure.Repositories.Notificacoes;
using System.Data;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Seguranca;
using ParallelMe.Application.DTOs.Seguranca;
using ParallelMe.Domain.Entities.Seguranca;
using ParallelMe.Domain.Entities.Usuarios;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Seguranca;

public sealed class AlteracaoSenhaRepository(
    ParallelMeDbContext db,
    IHistoricoSenhaRepository historico,
    IAutenticacaoRepository autenticacao) : IAlteracaoSenhaRepository
{
    public async Task<bool> AplicarComRevogacaoAsync(
        Guid sessaoId, AlteracaoSenhaPreparada alteracao, CancellationToken ct)
    {
        var usuarioId = alteracao.Original.UsuarioId;
        await using var transacao = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var usuario = await db.Usuarios.FromSqlInterpolated(
                $"SELECT * FROM [usuarios].[Usuarios] WITH (UPDLOCK, HOLDLOCK) WHERE [UsuarioId] = {usuarioId}")
            .AsNoTracking().SingleOrDefaultAsync(ct);
        var agora = DateTime.UtcNow;
        if (usuario is null || usuario.StatusConta != StatusContaEnum.Ativa || !usuario.EmailConfirmado ||
            usuario.BloqueadoAte > agora)
            return false;

        // Login, rotação e encerramento de sessões usam o mesmo bloqueio por usuário.
        var sessaoAtiva = await db.Sessoes.AsNoTracking().AnyAsync(
            s => s.UsuarioId == usuarioId && s.SessaoId == sessaoId &&
                 s.StatusSessao == Sessao.StatusAtiva && s.DataExpiracao > agora, ct);
        if (!sessaoAtiva)
            return false;

        await historico.AplicarAsync(alteracao, ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE seguranca.TokensRecuperacaoSenha
            SET DataRevogacao = SYSUTCDATETIME(), MotivoRevogacao = 'ALTERACAO_SENHA'
            WHERE UsuarioId = {usuarioId} AND DataUtilizacao IS NULL AND DataRevogacao IS NULL;
            """, ct);
        await autenticacao.EncerrarTodasSessoesAsync(usuarioId, "ALTERACAO_SENHA", ct);
        await NotificacaoInterna.CriarAsync(db, usuarioId, "ALTERACAO_SENHA", "Senha alterada",
            "A senha da sua conta foi alterada e as sessões anteriores foram encerradas.",
            $"senha:{sessaoId:N}", ct);
        await transacao.CommitAsync(ct);
        return true;
    }
}
