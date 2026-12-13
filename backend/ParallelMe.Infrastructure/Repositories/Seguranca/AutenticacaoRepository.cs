using Microsoft.Extensions.Configuration;
using System.Data;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Seguranca;
using ParallelMe.Domain.Entities.Seguranca;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Domain.Entities.Usuarios;

namespace ParallelMe.Infrastructure.Repositories.Seguranca;

public class AutenticacaoRepository : IAutenticacaoRepository
{
    private readonly ParallelMeDbContext _context;

    private readonly IConfiguration? _configuracao;
    private readonly TimeProvider _relogio;

    public AutenticacaoRepository(ParallelMeDbContext context, IConfiguration? configuracao = null, TimeProvider? relogio = null)
    {
        _context = context;
        _configuracao = configuracao;
        _relogio = relogio ?? TimeProvider.System;
    }

    public async Task<bool> ConfirmarLoginAsync(
        CredencialAutenticacao original, Sessao sessao,
        TokenAtualizacao tokenAtualizacao, CancellationToken cancellationToken = default)
        => await ConfirmarLoginComFatorAsync(original, sessao, tokenAtualizacao, null, cancellationToken)
            == ResultadoConfirmacaoLogin.Sucesso;

    public Task<ResultadoConfirmacaoLogin> ConfirmarLoginComFatorAsync(
        CredencialAutenticacao original, Sessao sessao, TokenAtualizacao tokenAtualizacao,
        string? segundoFator, CancellationToken cancellationToken)
        => ConfirmarAsync(original, sessao, tokenAtualizacao, segundoFator, null, cancellationToken);

    internal Task<ResultadoConfirmacaoLogin> ConfirmarLoginExternoAsync(
        CredencialAutenticacao original, Sessao sessao, TokenAtualizacao tokenAtualizacao,
        string? segundoFator, Func<CancellationToken, Task<bool>> autorizarIdentidade, CancellationToken ct)
        => ConfirmarAsync(original, sessao, tokenAtualizacao, segundoFator, autorizarIdentidade, ct);

    private async Task<ResultadoConfirmacaoLogin> ConfirmarAsync(
        CredencialAutenticacao original, Sessao sessao, TokenAtualizacao tokenAtualizacao,
        string? segundoFator, Func<CancellationToken, Task<bool>>? autorizarIdentidade, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(sessao);
        ArgumentNullException.ThrowIfNull(tokenAtualizacao);
        if (original.UsuarioId != sessao.UsuarioId || sessao.SessaoId != tokenAtualizacao.SessaoId)
            throw new ArgumentException("Identificadores incompatíveis.");
        if (_context.ChangeTracker.Entries().Any() || _context.Database.CurrentTransaction is not null ||
            System.Transactions.Transaction.Current is not null)
            throw new InvalidOperationException("A confirmação exige um contexto sem entidades rastreadas e transação própria.");

        await using var transaction = await _context.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted, cancellationToken);
        var usuario = await _context.Usuarios.FromSqlInterpolated($"""
            SELECT * FROM [usuarios].[Usuarios] WITH (UPDLOCK, HOLDLOCK)
            WHERE [UsuarioId] = {original.UsuarioId}
            """).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (usuario is null) return ResultadoConfirmacaoLogin.Invalido;
        var credencial = await _context.Credenciais.FromSqlInterpolated($"""
            SELECT * FROM [usuarios].[Credenciais] WITH (UPDLOCK, HOLDLOCK)
            WHERE [UsuarioId] = {original.UsuarioId}
            """).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        var agora = DateTime.UtcNow;
        if (credencial is null || original != CredencialAutenticacao.Obter(usuario, credencial) ||
            usuario.StatusConta != StatusContaEnum.Ativa || !usuario.EmailConfirmado ||
            usuario.BloqueadoAte > agora || sessao.DataExpiracao <= agora ||
            tokenAtualizacao.DataExpiracao <= agora) return ResultadoConfirmacaoLogin.Invalido;

        if (autorizarIdentidade is not null && !await autorizarIdentidade(cancellationToken))
            return ResultadoConfirmacaoLogin.Invalido;

        var fator = await TotpConta.ValidarLoginAsync(_context, _configuracao, _relogio, original.UsuarioId, segundoFator, cancellationToken);
        if (fator != ResultadoConfirmacaoLogin.Sucesso)
            return fator;

        var afetados = await _context.Usuarios.Where(u => u.UsuarioId == original.UsuarioId)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(u => u.FalhasLoginConsecutivas, (short)0)
                .SetProperty(u => u.BloqueadoAte, (DateTime?)null)
                .SetProperty(u => u.DataUltimoAcesso, agora)
                .SetProperty(u => u.DataAlteracao, agora), cancellationToken);
        if (afetados != 1) throw new InvalidOperationException("Falha ao confirmar login.");
        try
        {
            _context.Sessoes.Add(sessao);
            _context.TokensAtualizacao.Add(tokenAtualizacao);
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return ResultadoConfirmacaoLogin.Sucesso;
        }
        finally
        {
            _context.Entry(tokenAtualizacao).State = EntityState.Detached;
            _context.Entry(sessao).State = EntityState.Detached;
        }
    }

    public async Task CriarSessaoAsync(
        Sessao sessao,
        TokenAtualizacao tokenAtualizacao,
        CancellationToken cancellationToken = default)
    {
        if (sessao is null)
            throw new ArgumentNullException(nameof(sessao));

        if (tokenAtualizacao is null)
            throw new ArgumentNullException(nameof(tokenAtualizacao));

        if (sessao.SessaoId != tokenAtualizacao.SessaoId)
            throw new ArgumentException(
                "A sessão e o token precisam pertencer à mesma sessão.");

        await using var transaction =
            await _context.Database.BeginTransactionAsync(
                IsolationLevel.ReadCommitted,
                cancellationToken);

        var usuario = await _context.Usuarios.FromSqlInterpolated($"SELECT * FROM [usuarios].[Usuarios] WITH (UPDLOCK, HOLDLOCK) WHERE [UsuarioId] = {sessao.UsuarioId}")
            .AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (usuario is null) throw new InvalidOperationException("Usuário inexistente.");
        if (await TotpConta.ValidarLoginAsync(_context, _configuracao, _relogio, sessao.UsuarioId, null, cancellationToken)
                != ResultadoConfirmacaoLogin.Sucesso)
            throw new InvalidOperationException("Use a confirmação transacional de login com o segundo fator.");
        try
        {
            await _context.Sessoes.AddAsync(sessao, cancellationToken);
            await _context.TokensAtualizacao.AddAsync(tokenAtualizacao, cancellationToken);
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        finally
        {
            _context.Entry(tokenAtualizacao).State = EntityState.Detached;
            _context.Entry(sessao).State = EntityState.Detached;
        }
    }

    public async Task<Sessao?> ObterSessaoPorIdAsync(
        Guid sessaoId,
        CancellationToken cancellationToken = default)
    {
        return await _context.Sessoes
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.SessaoId == sessaoId,
                cancellationToken);
    }

    public async Task<Sessao?> ObterSessaoAtivaPorIdAsync(
        Guid sessaoId,
        CancellationToken cancellationToken = default)
    {
        var agora = DateTime.UtcNow;

        return await _context.Sessoes
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x =>
                    x.SessaoId == sessaoId &&
                    x.StatusSessao == Sessao.StatusAtiva &&
                    x.DataExpiracao > agora,
                cancellationToken);
    }

    public async Task EncerrarSessaoAsync(Guid sessaoId, string motivo,
        CancellationToken cancellationToken = default)
    {
        ValidarMotivo(motivo);
        ValidarContextoRevogacao();
        var vinculo = await _context.Sessoes.AsNoTracking()
            .Where(s => s.SessaoId == sessaoId)
            .Select(s => new { s.UsuarioId }).SingleOrDefaultAsync(cancellationToken);
        if (vinculo is null) return;
        await ExecutarRevogacaoAsync(vinculo.UsuarioId, sessaoId, null, motivo, cancellationToken);
    }

    public Task EncerrarTodasSessoesAsync(Guid usuarioId, string motivo,
        CancellationToken cancellationToken = default) =>
        ExecutarRevogacaoAsync(usuarioId, null, null, motivo, cancellationToken);

    public Task EncerrarOutrasSessoesAsync(Guid usuarioId, Guid sessaoPreservadaId,
        string motivo, CancellationToken cancellationToken = default)
    {
        if (sessaoPreservadaId == Guid.Empty)
            throw new ArgumentException("Sessão inválida.", nameof(sessaoPreservadaId));
        return ExecutarRevogacaoAsync(usuarioId, null, sessaoPreservadaId, motivo, cancellationToken);
    }

    private static void ValidarMotivo(string motivo)
    {
        if (string.IsNullOrWhiteSpace(motivo) || motivo.Length > 40)
            throw new ArgumentException("Motivo inválido.", nameof(motivo));
    }

    private void ValidarContextoRevogacao()
    {
        if (_context.ChangeTracker.Entries().Any() || System.Transactions.Transaction.Current is not null)
            throw new InvalidOperationException("A revogação exige contexto sem rastreamento e transação explícita do EF Core.");
    }

    private async Task ExecutarRevogacaoAsync(Guid usuarioId, Guid? somenteSessao,
        Guid? preservarSessao, string motivo, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (usuarioId == Guid.Empty) throw new ArgumentException("Usuário inválido.", nameof(usuarioId));
        ValidarMotivo(motivo);
        ValidarContextoRevogacao();
        if (_context.Database.CurrentTransaction is not null)
        {
            await RevogarInternoAsync(usuarioId, somenteSessao, preservarSessao, motivo, ct);
            return;
        }
        await using var tx = await _context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await RevogarInternoAsync(usuarioId, somenteSessao, preservarSessao, motivo, ct);
        await tx.CommitAsync(ct);
    }

    private async Task RevogarInternoAsync(Guid usuarioId, Guid? somenteSessao,
        Guid? preservarSessao, string motivo, CancellationToken ct)
    {
        var usuario = await _context.Usuarios.FromSqlInterpolated($"SELECT * FROM [usuarios].[Usuarios] WITH (UPDLOCK, HOLDLOCK) WHERE [UsuarioId] = {usuarioId}")
            .AsNoTracking().SingleOrDefaultAsync(ct);
        if (usuario is null) return;
        var sessoes = await _context.Sessoes.FromSqlInterpolated($"SELECT * FROM [seguranca].[Sessoes] WITH (UPDLOCK, HOLDLOCK) WHERE [UsuarioId] = {usuarioId}")
            .AsNoTracking().ToListAsync(ct);
        if (preservarSessao.HasValue && !sessoes.Any(s => s.SessaoId == preservarSessao.Value &&
            s.StatusSessao == Sessao.StatusAtiva && s.DataExpiracao > DateTime.UtcNow))
            throw new InvalidOperationException("Sessão a preservar inválida.");
        var ids = sessoes.Where(s => (!somenteSessao.HasValue || s.SessaoId == somenteSessao.Value) &&
            (!preservarSessao.HasValue || s.SessaoId != preservarSessao.Value)).Select(s => s.SessaoId).ToArray();
        if (ids.Length == 0) return;
        var agora = DateTime.UtcNow;
        await _context.Sessoes.Where(s => ids.Contains(s.SessaoId) && s.StatusSessao == Sessao.StatusAtiva)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.StatusSessao, Sessao.StatusEncerrada)
                .SetProperty(x => x.DataEncerramento, agora).SetProperty(x => x.MotivoEncerramento, motivo), ct);
        await _context.TokensAtualizacao.Where(t => ids.Contains(t.SessaoId) && t.DataRevogacao == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.DataRevogacao, agora)
                .SetProperty(x => x.MotivoRevogacao, motivo), ct);
    }

    public async Task<RotacaoTokenResultado> RotacionarTokenAsync(byte[] hashTokenAtual,
        byte[] novoHashToken, DateTime novaDataExpiracao, CancellationToken cancellationToken = default)
    {
        ValidarContextoRevogacao();
        if (_context.Database.CurrentTransaction is not null)
            throw new InvalidOperationException("A rotação exige transação própria.");
        try
        {
            return await RotacionarInternoAsync(hashTokenAtual, novoHashToken, novaDataExpiracao, cancellationToken);
        }
        finally { _context.ChangeTracker.Clear(); }
    }

    private async Task<RotacaoTokenResultado> RotacionarInternoAsync(
        byte[] hashTokenAtual,
        byte[] novoHashToken,
        DateTime novaDataExpiracao,
        CancellationToken cancellationToken = default)
    {
        if (hashTokenAtual is null || hashTokenAtual.Length != 32)
            throw new ArgumentException(
                "O hash do token atual deve possuir 32 bytes.");

        if (novoHashToken is null || novoHashToken.Length != 32)
            throw new ArgumentException(
                "O hash do novo token deve possuir 32 bytes.");

        if (hashTokenAtual.SequenceEqual(novoHashToken))
            throw new ArgumentException(
                "O novo token não pode possuir o mesmo hash do anterior.");

        // Consulta preliminar, sem bloqueio, para descobrir
        // o usuário e a sessão associados ao token.
        var vinculoInicial = await (
            from token in _context.TokensAtualizacao.AsNoTracking()
            join sessaoInicial in _context.Sessoes.AsNoTracking()
                on token.SessaoId equals sessaoInicial.SessaoId
            where token.HashToken == hashTokenAtual
            select new
            {
                token.SessaoId,
                sessaoInicial.UsuarioId
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (vinculoInicial is null)
        {
            return new RotacaoTokenResultado(
                ResultadoRotacaoToken.TokenInvalido);
        }

        await using var transaction =
            await _context.Database.BeginTransactionAsync(
                IsolationLevel.ReadCommitted,
                cancellationToken);

        // 1. Bloqueia o usuário.
        var usuario = await BloquearUsuarioAsync(
            vinculoInicial.UsuarioId,
            cancellationToken);

        if (usuario is null)
        {
            await transaction.CommitAsync(cancellationToken);

            return new RotacaoTokenResultado(
                ResultadoRotacaoToken.TokenInvalido);
        }

        var agora = DateTime.UtcNow;

        // Verifica se a conta está apta a utilizar a aplicação.
        if (usuario.StatusConta != StatusContaEnum.Ativa ||
            !usuario.EmailConfirmado ||
            (usuario.BloqueadoAte.HasValue &&
             usuario.BloqueadoAte.Value > agora))
        {
            await transaction.CommitAsync(cancellationToken);

            return new RotacaoTokenResultado(
                ResultadoRotacaoToken.TokenInvalido);
        }

        // 2. Bloqueia a credencial.
        var credencial = await BloquearCredencialAsync(
            usuario.UsuarioId,
            cancellationToken);

        if (credencial is null)
        {
            await transaction.CommitAsync(cancellationToken);

            return new RotacaoTokenResultado(
                ResultadoRotacaoToken.TokenInvalido);
        }

        // 3. Bloqueia a sessão.
        var sessao = await BloquearSessaoAsync(
            vinculoInicial.SessaoId,
            cancellationToken);

        if (sessao is null ||
            sessao.UsuarioId != usuario.UsuarioId)
        {
            await transaction.CommitAsync(cancellationToken);

            return new RotacaoTokenResultado(
                ResultadoRotacaoToken.SessaoEncerrada);
        }

        // 4. Bloqueia o token.
        var tokenAtual = await _context.TokensAtualizacao
            .FromSqlInterpolated(
                $"""
                SELECT *
                FROM [seguranca].[TokensAtualizacao]
                    WITH (UPDLOCK, HOLDLOCK)
                WHERE [HashToken] = {hashTokenAtual}
                """)
            .FirstOrDefaultAsync(cancellationToken);

        if (tokenAtual is null ||
            tokenAtual.SessaoId != sessao.SessaoId)
        {
            await transaction.CommitAsync(cancellationToken);

            return new RotacaoTokenResultado(
                ResultadoRotacaoToken.TokenInvalido);
        }

        agora = DateTime.UtcNow;
        if (usuario.BloqueadoAte > agora)
            return new RotacaoTokenResultado(ResultadoRotacaoToken.TokenInvalido);

        // Detecta reutilização de um token já utilizado.
        if (tokenAtual.DataUtilizacao.HasValue)
        {
            if (sessao.StatusSessao == Sessao.StatusAtiva)
                sessao.Encerrar("REUTILIZACAO_TOKEN");

            await RevogarTokensDaSessaoAsync(
                sessao.SessaoId,
                "REUTILIZACAO_TOKEN",
                cancellationToken);

            await _context.SaveChangesAsync(cancellationToken);

            await transaction.CommitAsync(cancellationToken);

            return new RotacaoTokenResultado(
                ResultadoRotacaoToken.TokenReutilizado);
        }

        if (tokenAtual.DataRevogacao.HasValue)
        {
            await transaction.CommitAsync(cancellationToken);

            return new RotacaoTokenResultado(
                ResultadoRotacaoToken.TokenInvalido);
        }

        if (tokenAtual.DataExpiracao <= agora)
        {
            await transaction.CommitAsync(cancellationToken);

            return new RotacaoTokenResultado(
                ResultadoRotacaoToken.TokenExpirado);
        }

        if (sessao.StatusSessao != Sessao.StatusAtiva ||
            sessao.DataExpiracao <= agora)
        {
            await transaction.CommitAsync(cancellationToken);

            return new RotacaoTokenResultado(
                ResultadoRotacaoToken.SessaoEncerrada);
        }

        if (novaDataExpiracao <= agora)
        {
            await transaction.CommitAsync(cancellationToken);

            return new RotacaoTokenResultado(
                ResultadoRotacaoToken.TokenExpirado);
        }

        // O novo token nunca poderá ultrapassar a validade
        // da sessão à qual pertence.
        var expiracaoEfetiva =
            novaDataExpiracao <= sessao.DataExpiracao
                ? novaDataExpiracao
                : sessao.DataExpiracao;

        if (expiracaoEfetiva <= agora)
        {
            await transaction.CommitAsync(cancellationToken);

            return new RotacaoTokenResultado(
                ResultadoRotacaoToken.SessaoEncerrada);
        }

        // Consome o token anterior.
        tokenAtual.RegistrarUtilizacao(agora);

        // Cria o novo token vinculado ao anterior.
        var novoToken = TokenAtualizacao.Criar(
            sessao.SessaoId,
            novoHashToken,
            expiracaoEfetiva,
            tokenAtual.TokenAtualizacaoId);

        await _context.TokensAtualizacao.AddAsync(
            novoToken,
            cancellationToken);

        await _context.SaveChangesAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return new RotacaoTokenResultado(
            ResultadoRotacaoToken.Sucesso,
            usuario.UsuarioId,
            sessao.SessaoId,
            sessao.DataExpiracao,
            credencial.ExigirTrocaSenha);
    }


    private async Task<Sessao?> BloquearSessaoAsync(
        Guid sessaoId,
        CancellationToken cancellationToken)
    {
        return await _context.Sessoes
            .FromSqlInterpolated(
                $"""
                SELECT *
                FROM [seguranca].[Sessoes]
                    WITH (UPDLOCK, HOLDLOCK)
                WHERE [SessaoId] = {sessaoId}
                """)
            .FirstOrDefaultAsync(cancellationToken);
    }

    private async Task RevogarTokensDaSessaoAsync(
        Guid sessaoId,
        string motivo,
        CancellationToken cancellationToken)
    {
        // Bloqueia os tokens ainda não revogados em ordem
        // determinística antes de aplicar as alterações.
        var tokens = await _context.TokensAtualizacao
            .FromSqlInterpolated(
                $"""
                SELECT *
                FROM [seguranca].[TokensAtualizacao]
                    WITH (UPDLOCK, HOLDLOCK)
                WHERE [SessaoId] = {sessaoId}
                  AND [DataRevogacao] IS NULL
                ORDER BY [TokenAtualizacaoId]
                """)
            .ToListAsync(cancellationToken);

        foreach (var token in tokens)
            token.Revogar(motivo);
    }
    
    
    
    private async Task<Usuario?> BloquearUsuarioAsync(
        Guid usuarioId,
        CancellationToken cancellationToken)
    {
        return await _context.Usuarios
            .FromSqlInterpolated(
                $"""
                 SELECT *
                 FROM [usuarios].[Usuarios]
                     WITH (UPDLOCK, HOLDLOCK)
                 WHERE [UsuarioId] = {usuarioId}
                 """)
            .FirstOrDefaultAsync(cancellationToken);
    }

    private async Task<Credencial?> BloquearCredencialAsync(
        Guid usuarioId,
        CancellationToken cancellationToken)
    {
        return await _context.Credenciais
            .FromSqlInterpolated(
                $"""
                 SELECT *
                 FROM [usuarios].[Credenciais]
                     WITH (UPDLOCK, HOLDLOCK)
                 WHERE [UsuarioId] = {usuarioId}
                 """)
            .FirstOrDefaultAsync(cancellationToken);
    }

    
}

