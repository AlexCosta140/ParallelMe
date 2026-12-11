using System.Data;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Comercial;
using ParallelMe.Application.Abstractions.Privacidade;
using ParallelMe.Application.Abstractions.Seguranca;
using ParallelMe.Application.Abstractions.Usuarios;
using ParallelMe.Domain.Entities.Seguranca;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Vidas;

namespace ParallelMe.Infrastructure.Repositories.Privacidade;

public sealed class ExportacoesDadosPessoais(ParallelMeDbContext db, IPasswordHasher hasher,
    IUsuarioRepository usuarios, IAceitesPoliticas aceites, IDireitosTitular direitos, IConsultasComerciais comercial)
    : IExportacoesDadosPessoais
{
    private const int TamanhoPagina = 30;
    private const int ValidadeMinutos = 15;

    private sealed record HistoriaExportada(Guid HistoriaId, Guid VidaId, string Titulo, string Conteudo,
        DateTime? DataAcontecimento, byte Visibilidade, DateTime DataCriacao, DateTime? DataAlteracao);
    private sealed record MemoriaExportada(Guid MemoriaId, Guid VidaId, string Titulo, string Conteudo,
        byte Importancia, byte Origem, byte Visibilidade, DateTime DataCriacao, DateTime? DataAlteracao);

    private IQueryable<ExportacaoDadosPessoais> DaConta(Guid usuario, Guid sessao) => db.Database.SqlQuery<ExportacaoDadosPessoais>($"""
        SELECT e.ExportacaoId, e.CriadaEm, e.ExpiraEm, e.RevogadaEm,
            CONVERT(varchar(12), CASE WHEN e.RevogadaEm IS NOT NULL THEN 'REVOGADA'
                WHEN e.ExpiraEm <= SYSUTCDATETIME() OR s.StatusSessao <> {Sessao.StatusAtiva}
                    OR s.DataExpiracao <= SYSUTCDATETIME() THEN 'EXPIRADA' ELSE 'DISPONIVEL' END) AS Status,
            CONVERT(bit, CASE WHEN e.SessaoId = {sessao} THEN 1 ELSE 0 END) AS NestaSessao
        FROM privacidade.ExportacoesDadosPessoais e
        JOIN seguranca.Sessoes s ON s.SessaoId = e.SessaoId AND s.UsuarioId = e.UsuarioId
        WHERE e.UsuarioId = {usuario}
        """);

    public async Task<ExportacaoDadosPessoais?> AutorizarAsync(Guid usuario, Guid sessao, string senha, CancellationToken ct)
    {
        var seguranca = new SegurancaVida(db);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        if (!await seguranca.BloquearUsuario(usuario, ct))
            return null;
        var agora = DateTime.UtcNow;
        var sessaoAtual = await db.Sessoes.AsNoTracking().SingleOrDefaultAsync(s =>
            s.UsuarioId == usuario && s.SessaoId == sessao && s.StatusSessao == Sessao.StatusAtiva &&
            s.DataExpiracao > agora, ct);
        var credencial = await db.Credenciais.AsNoTracking().SingleOrDefaultAsync(c => c.UsuarioId == usuario, ct);
        if (sessaoAtual is null || credencial is null || !hasher.VerificarSenha(senha, credencial.PasswordHash,
            credencial.AlgoritmoHash, credencial.ParametrosHash))
            return null;

        agora = DateTime.UtcNow;
        var validade = agora.AddMinutes(ValidadeMinutos);
        var expira = validade < sessaoAtual.DataExpiracao ? validade : sessaoAtual.DataExpiracao;
        if (expira - agora < TimeSpan.FromSeconds(1))
            return null;

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE privacidade.ExportacoesDadosPessoais SET RevogadaEm = {agora}
            WHERE UsuarioId = {usuario} AND SessaoId = {sessao} AND ExpiraEm > {agora} AND RevogadaEm IS NULL;
            """, ct);
        var id = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT privacidade.ExportacoesDadosPessoais (ExportacaoId, UsuarioId, SessaoId, CriadaEm, ExpiraEm)
            VALUES ({id}, {usuario}, {sessao}, {agora}, {expira});
            """, ct);
        var registrada = await DaConta(usuario, sessao).SingleAsync(e => e.ExportacaoId == id, ct);
        await tx.CommitAsync(ct);
        return registrada;
    }

    public async Task<IReadOnlyList<ExportacaoDadosPessoais>> ListarAsync(Guid usuario, Guid sessao, int pagina, CancellationToken ct)
        => await DaConta(usuario, sessao).OrderByDescending(e => e.CriadaEm).ThenByDescending(e => e.ExportacaoId)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);

    public Task<ExportacaoDadosPessoais?> ObterAsync(Guid usuario, Guid sessao, Guid id, CancellationToken ct)
        => DaConta(usuario, sessao).SingleOrDefaultAsync(e => e.ExportacaoId == id, ct);

    public async Task<bool> RevogarAsync(Guid usuario, Guid id, CancellationToken ct)
        => await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE privacidade.ExportacoesDadosPessoais
            SET RevogadaEm = CASE WHEN ExpiraEm > SYSUTCDATETIME()
                THEN COALESCE(RevogadaEm, SYSUTCDATETIME()) ELSE RevogadaEm END
            WHERE ExportacaoId = {id} AND UsuarioId = {usuario};
            """, ct) == 1;

    public async Task<PaginaDadosPessoais?> ExportarAsync(Guid usuario, Guid sessao, Guid id,
        SecaoDadosPessoais secao, int pagina, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var agora = DateTime.UtcNow;
        if (!await new SegurancaVida(db).Elegiveis(usuario).AnyAsync(ct) ||
            !await db.Database.SqlQuery<int>($"""
                SELECT 1 AS [Value]
                FROM privacidade.ExportacoesDadosPessoais e
                JOIN seguranca.Sessoes s ON s.SessaoId = e.SessaoId AND s.UsuarioId = e.UsuarioId
                WHERE e.ExportacaoId = {id} AND e.UsuarioId = {usuario} AND e.SessaoId = {sessao}
                    AND e.RevogadaEm IS NULL AND e.ExpiraEm > {agora}
                    AND s.StatusSessao = {Sessao.StatusAtiva} AND s.DataExpiracao > {agora}
                """).AnyAsync(ct))
            return null;

        var (nome, dados) = secao switch
        {
            SecaoDadosPessoais.Perfil => ("perfil", await usuarios.ObterPerfilAsync(usuario, ct) as object),
            SecaoDadosPessoais.AceitesConsentimentos => ("aceites-e-consentimentos", (object) new
            {
                aceites = await aceites.HistoricoAsync(usuario, pagina, ct),
                consentimentos = await direitos.ConsentimentosAsync(usuario, pagina, ct)
            }),
            SecaoDadosPessoais.Historias => ("historias", await HistoriasAsync(usuario, pagina, ct)),
            SecaoDadosPessoais.Memorias => ("memorias", await MemoriasAsync(usuario, pagina, ct)),
            SecaoDadosPessoais.Pagamentos => ("pagamentos", await comercial.PagamentosAsync(usuario, pagina, ct)),
            SecaoDadosPessoais.Solicitacoes => ("solicitacoes", await direitos.ListarAsync(usuario, pagina, ct)),
            _ => throw new ArgumentOutOfRangeException(nameof(secao))
        };
        await tx.CommitAsync(ct);
        return dados is null ? null : new(id, nome, pagina, dados);
    }

    private async Task<IReadOnlyList<HistoriaExportada>> HistoriasAsync(Guid usuario, int pagina, CancellationToken ct)
        => await db.Database.SqlQuery<HistoriaExportada>($"""
            SELECT h.HistoriaId, h.VidaId, h.Titulo, h.Conteudo,
                CONVERT(datetime2, h.DataAcontecimento) AS DataAcontecimento, h.Visibilidade, h.DataCriacao, h.DataAlteracao
            FROM vidas.Historias h
            JOIN vidas.Vidas v ON v.VidaId = h.VidaId AND v.StatusVida = 1
            JOIN vidas.Participantes p ON p.VidaId = h.VidaId AND p.UsuarioId = {usuario} AND p.StatusParticipacao = 1
            WHERE h.CriadoPorUsuarioId = {usuario} AND h.StatusHistoria = 1
                AND (h.AlteradoPorUsuarioId IS NULL OR h.AlteradoPorUsuarioId = {usuario})
            ORDER BY h.DataCriacao DESC, h.HistoriaId
            OFFSET {(pagina - 1) * TamanhoPagina} ROWS FETCH NEXT {TamanhoPagina} ROWS ONLY
            """).ToListAsync(ct);

    private async Task<IReadOnlyList<MemoriaExportada>> MemoriasAsync(Guid usuario, int pagina, CancellationToken ct)
        => await db.Database.SqlQuery<MemoriaExportada>($"""
            SELECT m.MemoriaId, m.VidaId, m.Titulo, m.Conteudo, m.Importancia,
                m.Origem, m.Visibilidade, m.DataCriacao, m.DataAlteracao
            FROM memorias.Memorias m
            JOIN vidas.Vidas v ON v.VidaId = m.VidaId AND v.StatusVida = 1
            JOIN vidas.Participantes p ON p.VidaId = m.VidaId AND p.UsuarioId = {usuario} AND p.StatusParticipacao = 1
            WHERE m.CriadoPorUsuarioId = {usuario} AND m.StatusMemoria = 1
                AND (m.AlteradoPorUsuarioId IS NULL OR m.AlteradoPorUsuarioId = {usuario})
            ORDER BY m.DataCriacao DESC, m.MemoriaId
            OFFSET {(pagina - 1) * TamanhoPagina} ROWS FETCH NEXT {TamanhoPagina} ROWS ONLY
            """).ToListAsync(ct);
}
