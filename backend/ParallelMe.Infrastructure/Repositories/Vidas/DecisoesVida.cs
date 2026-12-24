using System.Data;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Vidas;
using ParallelMe.Application.DTOs.Vidas;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Vidas;

public sealed partial class DecisoesVida(ParallelMeDbContext db) : IDecisoesVida
{
    private const int TamanhoPagina = 30;
    private const byte Pendente = 1;
    private const byte EmAndamento = 2;
    private const byte Concluida = 3;
    private const byte Cancelada = 4;
    private SegurancaVida Seguranca => new(db);

    private IQueryable<BifurcacaoResponse> Bifurcacoes(Guid usuario, Guid vida) =>
        db.Database.SqlQuery<BifurcacaoResponse>($"""
            SELECT BifurcacaoId, Titulo, Decisao, Classificacao, DataCriacao, VersaoRegistro
            FROM vidas.Bifurcacoes WHERE VidaId = {vida} AND UsuarioId = {usuario}
            """).Where(b => Seguranca.VidasAcessiveis(usuario, vida).Any());

    public async Task<IReadOnlyList<BifurcacaoResponse>?> ListarBifurcacoesAsync(Guid usuario, Guid vida,
        int pagina, CancellationToken ct)
    {
        if (!await Seguranca.VidasAcessiveis(usuario, vida).AnyAsync(ct))
            return null;

        return await Bifurcacoes(usuario, vida).OrderByDescending(b => b.DataCriacao).ThenBy(b => b.BifurcacaoId)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);
    }

    public Task<BifurcacaoResponse?> ObterBifurcacaoAsync(Guid usuario, Guid vida, Guid bifurcacao, CancellationToken ct) =>
        Bifurcacoes(usuario, vida).SingleOrDefaultAsync(b => b.BifurcacaoId == bifurcacao, ct);

    public async Task<(ResultadoDecisao Resultado, Guid Id)> CriarBifurcacaoAsync(Guid usuario, Guid vida,
        BifurcacaoRequest dados, CancellationToken ct)
    {
        Seguranca.ValidarTransacao();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var acesso = await BloquearVidaAsync(usuario, vida, ct);
        if (acesso != ResultadoDecisao.Sucesso)
            return (acesso, Guid.Empty);

        var id = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT vidas.Bifurcacoes (BifurcacaoId, VidaId, UsuarioId, Titulo, Decisao)
            VALUES ({id}, {vida}, {usuario}, {dados.Titulo.Trim()}, {dados.Decisao.Trim()});
            """, ct);
        await tx.CommitAsync(ct);
        return (ResultadoDecisao.Sucesso, id);
    }

    public async Task<IReadOnlyList<AlternativaResponse>?> ListarAlternativasAsync(Guid usuario, Guid vida,
        Guid bifurcacao, int pagina, CancellationToken ct)
    {
        var origem = Bifurcacoes(usuario, vida).Where(b => b.BifurcacaoId == bifurcacao);
        if (!await origem.AnyAsync(ct))
            return null;

        return await Alternativas(usuario, vida, bifurcacao).OrderBy(a => a.DataCriacao).ThenBy(a => a.AlternativaId)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);
    }

    private IQueryable<AlternativaResponse> Alternativas(Guid usuario, Guid vida, Guid bifurcacao)
    {
        var origem = Bifurcacoes(usuario, vida).Where(b => b.BifurcacaoId == bifurcacao);
        return db.Database.SqlQuery<AlternativaResponse>($"""
            SELECT AlternativaId, Titulo, Consequencia, Classificacao, DataCriacao, VersaoRegistro
            FROM vidas.AlternativasBifurcacao WHERE BifurcacaoId = {bifurcacao} AND UsuarioId = {usuario}
            """).Where(a => origem.Any());
    }

    public Task<AlternativaResponse?> ObterAlternativaAsync(Guid usuario, Guid vida, Guid bifurcacao,
        Guid alternativa, CancellationToken ct) => Alternativas(usuario, vida, bifurcacao)
        .SingleOrDefaultAsync(a => a.AlternativaId == alternativa, ct);

    public async Task<(ResultadoDecisao Resultado, Guid Id)> AdicionarAlternativaAsync(Guid usuario, Guid vida,
        Guid bifurcacao, AlternativaRequest dados, CancellationToken ct)
    {
        Seguranca.ValidarTransacao();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var acesso = await BloquearVidaAsync(usuario, vida, ct);
        if (acesso != ResultadoDecisao.Sucesso)
            return (acesso, Guid.Empty);

        var id = Guid.NewGuid();
        var inseridas = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT vidas.AlternativasBifurcacao
                (AlternativaId, BifurcacaoId, UsuarioId, Titulo, Consequencia, Classificacao)
            SELECT {id}, BifurcacaoId, UsuarioId, {dados.Titulo.Trim()}, {dados.Consequencia.Trim()}, {dados.Classificacao}
            FROM vidas.Bifurcacoes WHERE BifurcacaoId = {bifurcacao} AND UsuarioId = {usuario} AND VidaId = {vida};
            """, ct);
        if (inseridas != 1)
            return (ResultadoDecisao.NaoEncontrado, Guid.Empty);

        await tx.CommitAsync(ct);
        return (ResultadoDecisao.Sucesso, id);
    }

    private async Task<ResultadoDecisao> BloquearVidaAsync(Guid usuario, Guid vida, CancellationToken ct)
    {
        if (!await Seguranca.BloquearUsuario(usuario, ct) ||
            (await Seguranca.BloquearVida(vida, ct))?.StatusVida != StatusVidaEnum.Ativa)
            return ResultadoDecisao.NaoEncontrado;

        var papel = await Seguranca.Participantes(usuario, vida)
            .Select(p => (PapelParticipanteVidaEnum?)p.Papel).SingleOrDefaultAsync(ct);
        return papel switch
        {
            PapelParticipanteVidaEnum.Proprietario or PapelParticipanteVidaEnum.Editor => ResultadoDecisao.Sucesso,
            PapelParticipanteVidaEnum.Leitor => ResultadoDecisao.Proibido,
            _ => ResultadoDecisao.NaoEncontrado
        };
    }

    private IQueryable<MissaoResponse> Missoes(Guid usuario) =>
        db.Database.SqlQuery<MissaoResponse>($"""
            SELECT MissaoId, AlternativaOrigemId, Titulo, AcaoPlanejada, Prazo, StatusMissao,
                DataCriacao, DataConclusao, VersaoRegistro
            FROM usuarios.MissoesReais WHERE UsuarioId = {usuario}
            """).Where(m => Seguranca.Elegiveis(usuario).Any());

    public async Task<IReadOnlyList<MissaoResponse>> ListarMissoesAsync(Guid usuario, byte? status, int pagina,
        CancellationToken ct, string? filtroPrazo = null, DateTime? conclusaoDe = null, DateTime? conclusaoAntesDe = null)
    {
        var missoes = Missoes(usuario).Where(m => status == null || m.StatusMissao == status);
        if (conclusaoDe is { } de && conclusaoAntesDe is { } antesDe)
            return await missoes.Where(m => m.DataConclusao >= de && m.DataConclusao < antesDe)
                .OrderByDescending(m => m.DataConclusao).ThenBy(m => m.MissaoId)
                .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);

        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);
        var ate = hoje.AddDays(7);
        var ordenadas = filtroPrazo switch
        {
            "VENCIDO" => missoes
                .Where(m => (m.StatusMissao == Pendente || m.StatusMissao == EmAndamento) && m.Prazo < hoje)
                .OrderBy(m => m.Prazo).ThenBy(m => m.MissaoId),
            "PROXIMOS_7_DIAS" => missoes
                .Where(m => (m.StatusMissao == Pendente || m.StatusMissao == EmAndamento) &&
                    m.Prazo >= hoje && m.Prazo < ate)
                .OrderBy(m => m.Prazo).ThenBy(m => m.MissaoId),
            _ => missoes.OrderByDescending(m => m.DataCriacao).ThenBy(m => m.MissaoId)
        };
        return await ordenadas.Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);
    }

    public Task<MissaoResponse?> ObterMissaoAsync(Guid usuario, Guid missao, CancellationToken ct) =>
        Missoes(usuario).SingleOrDefaultAsync(m => m.MissaoId == missao, ct);

    public async Task<(ResultadoDecisao Resultado, Guid Id)> CriarMissaoAsync(Guid usuario, MissaoRequest dados,
        CancellationToken ct)
    {
        Seguranca.ValidarTransacao();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (!await Seguranca.BloquearUsuario(usuario, ct))
            return (ResultadoDecisao.NaoEncontrado, Guid.Empty);

        if (dados.AlternativaOrigemId is Guid alternativa)
        {
            var vidasOrigem = db.Database.SqlQuery<Guid>($"""
                SELECT b.VidaId AS [Value] FROM vidas.AlternativasBifurcacao a
                JOIN vidas.Bifurcacoes b ON b.BifurcacaoId = a.BifurcacaoId AND b.UsuarioId = a.UsuarioId
                WHERE a.AlternativaId = {alternativa} AND a.UsuarioId = {usuario}
                """);
            var participacoes = Seguranca.Participacoes(usuario);
            if (!await vidasOrigem.AnyAsync(id => db.Vidas.Any(v => v.VidaId == id &&
                v.StatusVida == StatusVidaEnum.Ativa && participacoes.Any(p => p.VidaId == id)), ct))
                return (ResultadoDecisao.NaoEncontrado, Guid.Empty);
        }

        var id = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT usuarios.MissoesReais (MissaoId, UsuarioId, AlternativaOrigemId, Titulo, AcaoPlanejada, Prazo)
            VALUES ({id}, {usuario}, {dados.AlternativaOrigemId}, {dados.Titulo.Trim()}, {dados.AcaoPlanejada.Trim()}, {dados.Prazo});
            """, ct);
        await tx.CommitAsync(ct);
        return (ResultadoDecisao.Sucesso, id);
    }

    public async Task<ResultadoDecisao> AlterarStatusMissaoAsync(Guid usuario, Guid missao,
        AlterarStatusMissaoRequest dados, CancellationToken ct)
    {
        Seguranca.ValidarTransacao();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await Seguranca.BloquearUsuario(usuario, ct))
            return ResultadoDecisao.NaoEncontrado;

        var atual = await ObterMissaoAsync(usuario, missao, ct);
        if (atual is null)
            return ResultadoDecisao.NaoEncontrado;
        if (!atual.VersaoRegistro.AsSpan().SequenceEqual(dados.VersaoRegistro))
            return ResultadoDecisao.Conflito;
        if (atual.StatusMissao == dados.StatusMissao)
            return ResultadoDecisao.Sucesso;
        if (!PermiteTransicao(atual.StatusMissao, dados.StatusMissao))
            return ResultadoDecisao.TransicaoInvalida;

        var agora = DateTime.UtcNow;
        DateTime? conclusao = dados.StatusMissao == Concluida ? agora : null;
        var linhas = await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE usuarios.MissoesReais
            SET StatusMissao = {dados.StatusMissao}, DataAlteracao = {agora}, DataConclusao = {conclusao}
            WHERE MissaoId = {missao} AND UsuarioId = {usuario} AND VersaoRegistro = {dados.VersaoRegistro};
            """, ct);
        if (linhas != 1)
            return ResultadoDecisao.Conflito;

        await tx.CommitAsync(ct);
        return ResultadoDecisao.Sucesso;
    }

    private static bool PermiteTransicao(byte anterior, byte proximo) => (anterior, proximo) switch
    {
        (Pendente, EmAndamento or Concluida or Cancelada) => true,
        (EmAndamento, Pendente or Concluida or Cancelada) => true,
        _ => false
    };
}
