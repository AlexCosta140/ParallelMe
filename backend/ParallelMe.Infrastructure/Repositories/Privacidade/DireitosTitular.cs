using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Privacidade;
using ParallelMe.Application.DTOs.Privacidade;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Privacidade;

public sealed class DireitosTitular(ParallelMeDbContext db) : IDireitosTitular
{
    private const int TamanhoPagina = 30;

    private IQueryable<SolicitacaoTitular> Solicitacoes(Guid usuario) =>
        db.Database.SqlQuery<SolicitacaoTitular>($"""
            SELECT s.SolicitacaoPrivacidadeId, s.Protocolo, s.TipoSolicitacao, s.StatusSolicitacao,
                s.DescricaoSolicitacao, s.EscopoSolicitacao, s.IdentidadeVerificada,
                s.DataRecebimento, s.DataConclusao, s.RespostaTitular, s.MotivoIndeferimento,
                complemento.HistoricoSolicitacaoId AS EventoComplementoId, complemento.Descricao AS PerguntaComplemento
            FROM privacidade.SolicitacoesPrivacidade s
            OUTER APPLY (
                SELECT TOP (1) h.HistoricoSolicitacaoId, h.Descricao
                FROM privacidade.HistoricoSolicitacoesPrivacidade h
                WHERE h.SolicitacaoPrivacidadeId = s.SolicitacaoPrivacidadeId
                    AND s.StatusSolicitacao = 'AGUARDANDO_TITULAR' AND h.Acao = 'SOLICITAR_COMPLEMENTO'
                ORDER BY h.HistoricoSolicitacaoId DESC
            ) complemento
            WHERE s.UsuarioId = {usuario}
            """);

    public async Task<IReadOnlyList<SolicitacaoTitular>> ListarAsync(Guid usuario, int pagina, CancellationToken ct) =>
        await Solicitacoes(usuario).OrderByDescending(s => s.DataRecebimento)
            .ThenBy(s => s.SolicitacaoPrivacidadeId).Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina)
            .ToListAsync(ct);

    public Task<SolicitacaoTitular?> ObterAsync(Guid usuario, Guid id, CancellationToken ct) =>
        Solicitacoes(usuario).SingleOrDefaultAsync(s => s.SolicitacaoPrivacidadeId == id, ct);

    public async Task<Guid> AbrirAsync(Guid usuario, SolicitarDireitoRequest dados, CancellationToken ct)
    {
        var id = Guid.NewGuid();
        var protocolo = $"PM-{Convert.ToHexString(RandomNumberGenerator.GetBytes(12))}";
        var agora = DateTime.UtcNow;

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT privacidade.SolicitacoesPrivacidade (SolicitacaoPrivacidadeId, UsuarioId, Protocolo,
                TipoSolicitacao, DescricaoSolicitacao, EscopoSolicitacao, DataRecebimento)
            VALUES ({id}, {usuario}, {protocolo}, {dados.Tipo}, {dados.Descricao?.Trim()}, {dados.Escopo?.Trim()}, {agora});

            INSERT privacidade.HistoricoSolicitacoesPrivacidade
                (SolicitacaoPrivacidadeId, StatusNovo, Acao, RealizadoPorUsuarioId, DataEvento)
            VALUES ({id}, 'RECEBIDA', 'ABERTURA_TITULAR', {usuario}, {agora});
            """, ct);
        await tx.CommitAsync(ct);
        return id;
    }

    public async Task<ResultadoDireito> CancelarAsync(Guid usuario, Guid id, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var atual = await db.Database.SqlQuery<string>($"""
            SELECT StatusSolicitacao AS [Value]
            FROM privacidade.SolicitacoesPrivacidade WITH (UPDLOCK, HOLDLOCK)
            WHERE UsuarioId = {usuario} AND SolicitacaoPrivacidadeId = {id}
            """).SingleOrDefaultAsync(ct);
        if (atual is null)
            return ResultadoDireito.NaoEncontrado;
        if (atual == "CANCELADA")
            return ResultadoDireito.Sucesso;
        if (atual is not ("RECEBIDA" or "AGUARDANDO_TITULAR"))
            return ResultadoDireito.Conflito;

        var agora = DateTime.UtcNow;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE privacidade.SolicitacoesPrivacidade SET StatusSolicitacao = 'CANCELADA', DataConclusao = {agora}
            WHERE SolicitacaoPrivacidadeId = {id} AND UsuarioId = {usuario};

            INSERT privacidade.HistoricoSolicitacoesPrivacidade
                (SolicitacaoPrivacidadeId, StatusAnterior, StatusNovo, Acao, RealizadoPorUsuarioId, DataEvento)
            VALUES ({id}, {atual}, 'CANCELADA', 'CANCELAMENTO_TITULAR', {usuario}, {agora});
            """, ct);
        await tx.CommitAsync(ct);
        return ResultadoDireito.Sucesso;
    }

    public async Task<IReadOnlyList<ConsentimentoTitular>> ConsentimentosAsync(Guid usuario, int pagina, CancellationToken ct) =>
        await db.Database.SqlQuery<ConsentimentoTitular>($"""
            SELECT c.ConsentimentoId, t.Codigo, t.Nome, c.StatusConsentimento, c.BaseLegal,
                c.VersaoAviso, c.DataConcessao, c.DataRevogacao, c.DataExpiracao,
                CONVERT(bit, CASE WHEN t.PermiteRevogacao = 1 AND c.BaseLegal = 'CONSENTIMENTO'
                    AND c.StatusConsentimento = 'CONCEDIDO'
                    AND (c.DataExpiracao IS NULL OR c.DataExpiracao > SYSUTCDATETIME())
                    THEN 1 ELSE 0 END) AS Revogavel
            FROM privacidade.Consentimentos c JOIN privacidade.TiposConsentimento t
                ON t.TipoConsentimentoId = c.TipoConsentimentoId
            WHERE c.UsuarioId = {usuario}
            """).OrderByDescending(c => c.DataConcessao).ThenBy(c => c.ConsentimentoId)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);

    public async Task<ResultadoDireito> RevogarAsync(Guid usuario, Guid id, CancellationToken ct)
    {
        var agora = DateTime.UtcNow;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var alterados = await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE c SET StatusConsentimento = 'REVOGADO', DataRevogacao = {agora}, DataAlteracao = {agora}
            FROM privacidade.Consentimentos c JOIN privacidade.TiposConsentimento t
                ON t.TipoConsentimentoId = c.TipoConsentimentoId
            WHERE c.ConsentimentoId = {id} AND c.UsuarioId = {usuario}
                AND c.BaseLegal = 'CONSENTIMENTO' AND c.StatusConsentimento = 'CONCEDIDO'
                AND (c.DataExpiracao IS NULL OR c.DataExpiracao > {agora}) AND t.PermiteRevogacao = 1;
            """, ct);

        if (alterados == 0)
        {
            var estado = await db.Database.SqlQuery<string>($"""
                SELECT StatusConsentimento AS [Value] FROM privacidade.Consentimentos
                WHERE ConsentimentoId = {id} AND UsuarioId = {usuario}
                """).SingleOrDefaultAsync(ct);
            return estado switch
            {
                null => ResultadoDireito.NaoEncontrado,
                "REVOGADO" => ResultadoDireito.Sucesso,
                _ => ResultadoDireito.Conflito
            };
        }

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT privacidade.HistoricoConsentimentos (ConsentimentoId, UsuarioId, Acao, StatusAnterior,
                StatusNovo, BaseLegal, VersaoAviso, Origem, RealizadoPorUsuarioId, DataEvento)
            SELECT ConsentimentoId, UsuarioId, 'REVOGADO', 'CONCEDIDO', 'REVOGADO',
                BaseLegal, VersaoAviso, 'CONFIGURACAO', {usuario}, {agora}
            FROM privacidade.Consentimentos WHERE ConsentimentoId = {id} AND UsuarioId = {usuario};
            """, ct);
        await tx.CommitAsync(ct);
        return ResultadoDireito.Sucesso;
    }
}
