using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Seguranca;
using ParallelMe.Application.Abstractions.Usuarios;
using ParallelMe.Domain.Entities.Seguranca;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Vidas;

namespace ParallelMe.Infrastructure.Repositories.Usuarios;

public sealed class AlteracaoEmail(ParallelMeDbContext db, ConfirmacaoEmail confirmacao, IPasswordHasher hasher,
    IAutenticacaoRepository autenticacao) : IAlteracaoEmail
{
    private const byte Finalidade = 2;

    public async Task<bool> SolicitarAsync(Guid usuario, Guid sessao, string email, string senha, CancellationToken ct)
    {
        email = email.Trim();
        var normalizado = email.ToUpperInvariant();
        var (validade, _, reenvio) = await confirmacao.ObterParametros(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await ReautenticarAsync(usuario, sessao, senha, ct))
            return false;

        var agora = DateTime.UtcNow;
        var anterior = await PendenteAsync(usuario, ct);
        if ((anterior is not null && anterior.DataUltimoEnvio.AddSeconds(reenvio) > agora) ||
            await db.Usuarios.AnyAsync(u => u.EmailNormalizado == normalizado, ct))
            return true;

        await confirmacao.EnfileirarAsync(usuario, email, Finalidade, agora, validade,
            confirmacao.LerChave("ConfirmacaoEmail:ChaveHmac"), confirmacao.LerChave("ConfirmacaoEmail:ChaveOutbox"), ct);
        await tx.CommitAsync(ct);
        return true;
    }

    public async Task<bool?> ConfirmarAsync(Guid usuario, Guid sessao, string email, string senha,
        string codigo, CancellationToken ct)
    {
        var (_, limite, _) = await confirmacao.ObterParametros(ct);
        var chave = confirmacao.LerChave("ConfirmacaoEmail:ChaveHmac");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await ReautenticarAsync(usuario, sessao, senha, ct))
            return null;

        var pendente = await PendenteAsync(usuario, ct);
        var agora = DateTime.UtcNow;
        if (pendente is null || pendente.DataExpiracao <= agora || pendente.Tentativas >= limite)
            return false;

        var normalizado = pendente.EmailDestino.ToUpperInvariant();
        if (normalizado != email.Trim().ToUpperInvariant() || !ConfirmacaoEmail.CodigoValido(pendente, codigo, chave))
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE usuarios.ConfirmacoesEmail SET Tentativas = Tentativas + 1
                WHERE ConfirmacaoEmailId = {pendente.ConfirmacaoEmailId}
                """, ct);
            await tx.CommitAsync(ct);
            return false;
        }

        if (await db.Usuarios.AnyAsync(u => u.EmailNormalizado == normalizado, ct))
            return false;

        try
        {
            await db.Usuarios.Where(u => u.UsuarioId == usuario).ExecuteUpdateAsync(s => s
                .SetProperty(u => u.Email, pendente.EmailDestino)
                .SetProperty(u => u.EmailNormalizado, normalizado)
                .SetProperty(u => u.DataConfirmacaoEmail, agora)
                .SetProperty(u => u.DataAlteracao, agora), ct);
        }
        catch (SqlException ex) when (ex.Number is 2601 or 2627)
        {
            return false;
        }

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE usuarios.ConfirmacoesEmail SET DataUtilizacao = {agora}
            WHERE ConfirmacaoEmailId = {pendente.ConfirmacaoEmailId};

            UPDATE seguranca.TokensRecuperacaoSenha
            SET DataRevogacao = {agora}, MotivoRevogacao = 'ALTERACAO_EMAIL'
            WHERE UsuarioId = {usuario} AND DataUtilizacao IS NULL AND DataRevogacao IS NULL;
            """, ct);
        await autenticacao.EncerrarTodasSessoesAsync(usuario, "ALTERACAO_EMAIL", ct);
        await tx.CommitAsync(ct);
        return true;
    }

    private async Task<bool> ReautenticarAsync(Guid usuario, Guid sessao, string senha, CancellationToken ct)
    {
        if (!await new SegurancaVida(db).BloquearUsuario(usuario, ct) ||
            !await db.Sessoes.AnyAsync(s => s.UsuarioId == usuario && s.SessaoId == sessao &&
                s.StatusSessao == Sessao.StatusAtiva && s.DataExpiracao > DateTime.UtcNow, ct))
            return false;

        var credencial = await db.Credenciais.AsNoTracking().SingleOrDefaultAsync(c => c.UsuarioId == usuario, ct);
        return credencial is not null && hasher.VerificarSenha(senha, credencial.PasswordHash,
            credencial.AlgoritmoHash, credencial.ParametrosHash);
    }

    private Task<ConfirmacaoEmail.CodigoPendente?> PendenteAsync(Guid usuario, CancellationToken ct)
        => db.Database.SqlQuery<ConfirmacaoEmail.CodigoPendente>($"""
            SELECT ConfirmacaoEmailId, EmailDestino, CodigoHash, DataExpiracao, DataUltimoEnvio, Tentativas
            FROM usuarios.ConfirmacoesEmail
            WHERE UsuarioId = {usuario} AND Finalidade = {Finalidade} AND DataUtilizacao IS NULL AND Cancelada = 0
            """).OrderByDescending(c => c.DataUltimoEnvio).ThenByDescending(c => c.ConfirmacaoEmailId).FirstOrDefaultAsync(ct);
}
