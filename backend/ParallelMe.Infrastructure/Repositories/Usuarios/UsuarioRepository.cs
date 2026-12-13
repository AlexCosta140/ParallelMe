using ParallelMe.Application.DTOs.Usuarios;
using System.Data;
using ParallelMe.Application.Abstractions.Seguranca;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Usuarios;
using ParallelMe.Application.Exceptions;
using ParallelMe.Domain.Entities.Usuarios;
using ParallelMe.Domain.Entities.Privacidade;
using ParallelMe.Infrastructure.Repositories.Privacidade;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Usuarios;

public class UsuarioRepository : IUsuarioRepository
{
    private readonly ParallelMeDbContext _context;

    private readonly ConfirmacaoEmail? _confirmacaoEmail;

    public UsuarioRepository(ParallelMeDbContext context, ConfirmacaoEmail? confirmacaoEmail = null)
    {
        _context = context;
        _confirmacaoEmail = confirmacaoEmail;
    }


    public async Task<PerfilUsuarioResponse?> ObterPerfilAsync(Guid id, CancellationToken ct = default)
    {
        var agora = DateTime.UtcNow;
        var perfil = await _context.Usuarios.AsNoTracking()
            .Where(u => u.UsuarioId == id && u.StatusConta == StatusContaEnum.Ativa && u.EmailConfirmado && (u.BloqueadoAte == null || u.BloqueadoAte <= agora) && u.Credencial != null && !u.Credencial.ExigirTrocaSenha)
            .Select(u => new PerfilUsuarioResponse(u.UsuarioId, u.Nome, u.Sobrenome, u.Email, u.DataNascimento, u.FotoPerfilUrl, u.EmailConfirmado, u.DataCriacao)).SingleOrDefaultAsync(ct);
        return perfil is null ? null : perfil with { DataCriacao = DateTime.SpecifyKind(perfil.DataCriacao, DateTimeKind.Utc) };
    }

    public async Task<bool> AtualizarPerfilAsync(PerfilUsuarioResponse original, AtualizarPerfilUsuarioRequest request, CancellationToken ct = default)
    {
        var agora = DateTime.UtcNow;
        return await _context.Usuarios.Where(u => u.UsuarioId == original.UsuarioId && u.Nome == original.Nome && u.Sobrenome == original.Sobrenome && u.DataNascimento == original.DataNascimento && u.StatusConta == StatusContaEnum.Ativa && u.EmailConfirmado && (u.BloqueadoAte == null || u.BloqueadoAte <= agora) && u.Credencial != null && !u.Credencial.ExigirTrocaSenha)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.Nome, request.Nome).SetProperty(u => u.Sobrenome, request.Sobrenome).SetProperty(u => u.DataNascimento, request.DataNascimento).SetProperty(u => u.DataAlteracao, agora), ct) == 1;
    }

    public async Task<Usuario?> ObterPorIdAsync(
        Guid usuarioId,
        CancellationToken cancellationToken = default)
    {
        return await _context.Usuarios
            .AsNoTracking()
            .Include(u => u.Credencial)
            .FirstOrDefaultAsync(
                u => u.UsuarioId == usuarioId,
                cancellationToken);
    }


    public async Task<Usuario?> ObterPorEmailNormalizadoAsync(
        string emailNormalizado,
        CancellationToken cancellationToken = default)
    {
        return await _context.Usuarios
            .AsNoTracking()
            .Include(u => u.Credencial)
            .FirstOrDefaultAsync(
                u => u.EmailNormalizado == emailNormalizado,
                cancellationToken);
    }

    public async Task<bool> EmailExisteAsync(
        string emailNormalizado,
        CancellationToken cancellationToken = default)
    {
        return await _context.Usuarios
            .AnyAsync(
                u => u.EmailNormalizado == emailNormalizado,
                cancellationToken);
    }

    public async Task AdicionarAsync(
        Usuario usuario,
        CancellationToken cancellationToken = default)
    {
        await _context.Usuarios.AddAsync(
            usuario,
            cancellationToken);
    }

    public async Task SalvarAlteracoesAsync(
        CancellationToken cancellationToken = default)
    {
        try
        {
            var novos = _context.ChangeTracker.Entries<Usuario>()
                .Where(e => e.State == EntityState.Added && e.Entity.StatusConta == StatusContaEnum.PendenteConfirmacao)
                .Select(e => e.Entity).ToArray();
            var aceites = _context.ChangeTracker.Entries<AceitePolitica>()
                .Where(e => e.State == EntityState.Added).Select(e => e.Entity)
                .ToLookup(a => a.UsuarioId);
            var validarPoliticas = novos.Any(n => aceites.Contains(n.UsuarioId));
            var enfileirarEmail = novos.Length > 0 && _confirmacaoEmail?.Configurada == true;
            if (!validarPoliticas && !enfileirarEmail)
            {
                await _context.SaveChangesAsync(cancellationToken);
                return;
            }

            if (_context.Database.CurrentTransaction is not null)
            {
                await SalvarCadastroAsync();
                return;
            }

            await using var tx = await _context.Database.BeginTransactionAsync(
                validarPoliticas ? IsolationLevel.Serializable : IsolationLevel.ReadCommitted, cancellationToken);
            await SalvarCadastroAsync();
            await tx.CommitAsync(cancellationToken);

            async Task SalvarCadastroAsync()
            {
                if (validarPoliticas)
                {
                    var vigentes = await PoliticaPrivacidadeRepository.Vigentes(_context, DateTime.UtcNow)
                        .Where(p => p.Obrigatoria).Select(p => p.PoliticaPrivacidadeId).ToListAsync(cancellationToken);
                    var idsVigentes = vigentes.ToHashSet();
                    if (novos.Any(n => aceites.Contains(n.UsuarioId) &&
                        !idsVigentes.SetEquals(aceites[n.UsuarioId].Where(a => a.Aceito).Select(a => a.PoliticaPrivacidadeId))))
                        throw new DadosInvalidosException("Os documentos obrigatórios mudaram. Consulte as versões vigentes e confirme os aceites.");
                }
                await _context.SaveChangesAsync(cancellationToken);
                if (enfileirarEmail)
                    foreach (var usuario in novos)
                        await _confirmacaoEmail!.EnfileirarCadastroAsync(usuario, cancellationToken);
            }
        }
        catch (DbUpdateException ex) when (EhEmailDuplicado(ex))
        {
            throw new EmailJaCadastradoException();
        }
    }

    public async Task<DateTime?> RegistrarFalhaLoginAsync(
        CredencialAutenticacao original, short limiteTentativas,
        int duracaoBloqueioMinutos, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(original);
        if (original.UsuarioId == Guid.Empty) throw new ArgumentException("Usuário inválido.");
        if (limiteTentativas <= 0) throw new ArgumentOutOfRangeException(nameof(limiteTentativas));
        if (duracaoBloqueioMinutos <= 0) throw new ArgumentOutOfRangeException(nameof(duracaoBloqueioMinutos));
        if (_context.Database.CurrentTransaction is not null ||
            System.Transactions.Transaction.Current is not null || _context.ChangeTracker.Entries().Any())
            throw new InvalidOperationException("O registro exige contexto sem rastreamento e transação própria.");
        await using var tx = await _context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        var usuario = await _context.Usuarios.FromSqlInterpolated($"SELECT * FROM [usuarios].[Usuarios] WITH (UPDLOCK, HOLDLOCK) WHERE [UsuarioId] = {original.UsuarioId}")
            .AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (usuario is null) return null;
        var credencial = await _context.Credenciais.FromSqlInterpolated($"SELECT * FROM [usuarios].[Credenciais] WITH (UPDLOCK, HOLDLOCK) WHERE [UsuarioId] = {original.UsuarioId}")
            .AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        var agora = DateTime.UtcNow;
        if (credencial is null || original != CredencialAutenticacao.Obter(usuario, credencial) ||
            usuario.StatusConta != StatusContaEnum.Ativa || !usuario.EmailConfirmado || usuario.BloqueadoAte > agora)
            return null;
        var bloquear = usuario.FalhasLoginConsecutivas >= limiteTentativas - 1;
        short falhas = bloquear ? (short)0 : (short)(usuario.FalhasLoginConsecutivas + 1);
        DateTime? ate = bloquear ? agora.AddMinutes(duracaoBloqueioMinutos) : null;
        var linhas = await _context.Usuarios.Where(u => u.UsuarioId == original.UsuarioId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.FalhasLoginConsecutivas, falhas)
                .SetProperty(u => u.BloqueadoAte, ate).SetProperty(u => u.DataAlteracao, agora), cancellationToken);
        if (linhas != 1) throw new InvalidOperationException("Falha ao registrar tentativa.");
        await tx.CommitAsync(cancellationToken);
        return ate;
    }

    public async Task<DateTime?> RegistrarFalhaLoginAsync(
        Guid usuarioId,
        short limiteTentativas,
        int duracaoBloqueioMinutos,
        CancellationToken cancellationToken = default)
    {
        if (usuarioId == Guid.Empty)
            throw new ArgumentException("Usuário inválido.", nameof(usuarioId));

        if (limiteTentativas <= 0)
            throw new ArgumentOutOfRangeException(nameof(limiteTentativas));

        if (duracaoBloqueioMinutos <= 0)
            throw new ArgumentOutOfRangeException(nameof(duracaoBloqueioMinutos));

        var agora = DateTime.UtcNow;

        var bloqueadoAte = agora.AddMinutes(duracaoBloqueioMinutos);

        var linhasAfetadas = await _context.Usuarios
            .Where(u =>
                u.UsuarioId == usuarioId &&
                u.StatusConta == StatusContaEnum.Ativa &&
                (u.BloqueadoAte == null || u.BloqueadoAte <= agora))
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(
                        u => u.FalhasLoginConsecutivas,
                        u => u.FalhasLoginConsecutivas >= limiteTentativas - 1
                            ? (short)0
                            : (short)(u.FalhasLoginConsecutivas + 1))
                    .SetProperty(
                        u => u.BloqueadoAte,
                        u => u.FalhasLoginConsecutivas >= limiteTentativas - 1
                            ? bloqueadoAte
                            : null)
                    .SetProperty(
                        u => u.DataAlteracao,
                        agora),
                cancellationToken);

        if (linhasAfetadas == 0)
            return null;

        return await _context.Usuarios
            .AsNoTracking()
            .Where(u =>
                u.UsuarioId == usuarioId &&
                u.BloqueadoAte != null &&
                u.BloqueadoAte > agora)
            .Select(u => u.BloqueadoAte)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<bool> RegistrarLoginBemSucedidoAsync(
        Guid usuarioId,
        CancellationToken cancellationToken = default)
    {
        if (usuarioId == Guid.Empty)
            throw new ArgumentException(
                "Usuário inválido.",
                nameof(usuarioId));

        var agora = DateTime.UtcNow;

        var linhasAfetadas = await _context.Usuarios
            .Where(u =>
                u.UsuarioId == usuarioId &&
                u.StatusConta == StatusContaEnum.Ativa &&
                u.EmailConfirmado &&
                (u.BloqueadoAte == null || u.BloqueadoAte <= agora))
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(
                        u => u.FalhasLoginConsecutivas,
                        (short)0)
                    .SetProperty(
                        u => u.BloqueadoAte,
                        (DateTime?)null)
                    .SetProperty(
                        u => u.DataUltimoAcesso,
                        agora)
                    .SetProperty(
                        u => u.DataAlteracao,
                        agora),
                cancellationToken);

        return linhasAfetadas == 1;
    }

    private static bool EhEmailDuplicado(DbUpdateException exception)
    {
        var sqlException = exception.GetBaseException() as SqlException;

        return sqlException is { Number: 2601 or 2627 }
            && sqlException.Message.Contains(
                "UQ_Usuarios_EmailNormalizado",
                StringComparison.OrdinalIgnoreCase);
    }
}
