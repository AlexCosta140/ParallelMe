using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Suporte;
using ParallelMe.Application.DTOs.Suporte;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Suporte;

public sealed class AtendimentoSuporte(ParallelMeDbContext db) : IAtendimentoSuporte
{
    private const string Permissao = "SUPORTE.ATENDER";
    private const int TamanhoPagina = 30;

    private IQueryable<int> Permitido(Guid operador) => db.Database.SqlQuery<int>($"""
        SELECT Permitido AS [Value] FROM admin.PermissaoAtiva({operador}, {Permissao})
        """);

    public async Task<IReadOnlyList<ChamadoAtendimento>?> ListarAsync(
        Guid operador, string? status, int pagina, CancellationToken ct)
    {
        var permitido = Permitido(operador);
        if (!await permitido.AnyAsync(ct))
            return null;

        return await db.Database.SqlQuery<ChamadoAtendimento>($"""
            SELECT c.ChamadoId, c.NumeroProtocolo, s.Codigo AS Status, c.UsuarioSolicitanteId,
                c.Assunto, c.DescricaoInicial, c.DataAtualizacao
            FROM suporte.Chamados c JOIN suporte.StatusChamado s ON s.StatusChamadoId = c.StatusChamadoId
            WHERE {status} IS NULL OR s.Codigo = {status}
            """).Where(c => permitido.Any()).OrderByDescending(c => c.DataAtualizacao)
            .ThenByDescending(c => c.NumeroProtocolo).Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina)
            .ToListAsync(ct);
    }

    public async Task<(ResultadoAtendimento Resultado, IReadOnlyList<MensagemAtendimento> Mensagens)> MensagensAsync(
        Guid operador, Guid chamado, int pagina, CancellationToken ct)
    {
        var permitido = Permitido(operador);
        if (!await permitido.AnyAsync(ct))
            return (ResultadoAtendimento.Proibido, []);

        if (!await db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] FROM suporte.Chamados WHERE ChamadoId = {chamado}
            """).AnyAsync(ct))
            return (ResultadoAtendimento.NaoEncontrado, []);

        var mensagens = await db.Database.SqlQuery<MensagemAtendimento>($"""
            SELECT MensagemChamadoId, AutorUsuarioId, TipoAutor, Mensagem, NotaInterna, DataCriacao
            FROM suporte.MensagensChamado WHERE ChamadoId = {chamado}
            """).Where(m => permitido.Any()).OrderBy(m => m.DataCriacao).ThenBy(m => m.MensagemChamadoId)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);
        return (ResultadoAtendimento.Sucesso, mensagens);
    }

    public async Task<ResultadoAtendimento> AtenderAsync(Guid operador, Guid chamado,
        AtenderChamadoRequest dados, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (!await Permitido(operador).AnyAsync(ct))
            return ResultadoAtendimento.Proibido;

        var atual = await db.Database.SqlQuery<string>($"""
            SELECT s.Codigo AS [Value] FROM suporte.Chamados c WITH (UPDLOCK,HOLDLOCK)
            JOIN suporte.StatusChamado s ON s.StatusChamadoId = c.StatusChamadoId
            WHERE c.ChamadoId = {chamado}
            """).SingleOrDefaultAsync(ct);
        if (atual is null)
            return ResultadoAtendimento.NaoEncontrado;

        var mensagem = string.IsNullOrWhiteSpace(dados.Mensagem) ? null : dados.Mensagem.Trim();
        var novo = dados.NovoStatus;
        if ((mensagem is null && novo is null) || (atual == "ENCERRADO" && mensagem is not null) ||
            (novo is not null && !TransicaoValida(atual, novo)))
            return ResultadoAtendimento.TransicaoInvalida;

        var agora = DateTime.UtcNow;
        if (novo is not null && novo != atual)
        {
            var alterados = await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE c SET StatusChamadoId = s.StatusChamadoId, DataAtualizacao = {agora},
                    DataResolucao = CASE WHEN s.Codigo = 'RESOLVIDO' THEN {agora}
                        WHEN s.Codigo = 'EM_ATENDIMENTO' THEN NULL ELSE c.DataResolucao END,
                    DataEncerramento = CASE WHEN s.Codigo = 'ENCERRADO' THEN {agora} ELSE c.DataEncerramento END
                FROM suporte.Chamados c JOIN suporte.StatusChamado s ON s.Codigo = {novo}
                WHERE c.ChamadoId = {chamado} AND s.Ativo = 1;
                """, ct);
            if (alterados != 1)
                return ResultadoAtendimento.TransicaoInvalida;

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT suporte.HistoricoChamado
                    (ChamadoId, UsuarioResponsavelId, TipoEvento, StatusAnteriorId, StatusNovoId, DataEvento)
                SELECT {chamado}, {operador}, 'ALTERACAO_STATUS', p.StatusChamadoId, n.StatusChamadoId, {agora}
                FROM suporte.StatusChamado p CROSS JOIN suporte.StatusChamado n WHERE p.Codigo = {atual} AND n.Codigo = {novo};
                """, ct);
        }

        if (mensagem is not null)
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT suporte.MensagensChamado (ChamadoId, AutorUsuarioId, TipoAutor, Mensagem, NotaInterna, DataCriacao)
                VALUES ({chamado}, {operador}, 'SUPORTE', {mensagem}, {dados.NotaInterna}, {agora});
                UPDATE suporte.Chamados SET DataAtualizacao = {agora} WHERE ChamadoId = {chamado};
                INSERT suporte.HistoricoChamado (ChamadoId, UsuarioResponsavelId, TipoEvento, DataEvento)
                VALUES ({chamado}, {operador}, 'MENSAGEM', {agora});
                """, ct);

        var dadosAuditoria = JsonSerializer.Serialize(new { status = novo ?? atual, temMensagem = mensagem is not null, dados.NotaInterna });
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT admin.AuditoriaAdministrativa (AdministradorUsuarioId, Acao, Modulo, Entidade, EntidadeId, DadosNovos)
            VALUES ({operador}, 'ATENDIMENTO_CHAMADO', 'SUPORTE', 'CHAMADO', {chamado.ToString("D")}, {dadosAuditoria});
            """, ct);
        await tx.CommitAsync(ct);
        return ResultadoAtendimento.Sucesso;
    }

    private static bool TransicaoValida(string atual, string novo) => atual == novo || (atual, novo) switch
    {
        ("ABERTO", "EM_ATENDIMENTO") => true,
        ("EM_ATENDIMENTO", "AGUARDANDO_USUARIO" or "RESOLVIDO") => true,
        ("AGUARDANDO_USUARIO", "EM_ATENDIMENTO" or "RESOLVIDO") => true,
        ("RESOLVIDO", "EM_ATENDIMENTO" or "ENCERRADO") => true,
        _ => false
    };
}
