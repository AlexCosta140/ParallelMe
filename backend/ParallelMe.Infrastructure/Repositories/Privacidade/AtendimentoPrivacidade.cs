using System.Data;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Privacidade;
using ParallelMe.Infrastructure.Data;
using static ParallelMe.Application.Abstractions.Privacidade.StatusAtendimentoPrivacidade;

namespace ParallelMe.Infrastructure.Repositories.Privacidade;

public sealed class AtendimentoPrivacidade(ParallelMeDbContext db) : IAtendimentoPrivacidade
{
    private const string Permissao = "PRIVACIDADE.ATENDER_SOLICITACOES";
    private const int TamanhoPagina = 30;
    private const string EmAnalise = "EM_ANALISE";
    private const string Aguardando = "AGUARDANDO_TITULAR";
    private const string AcaoComplemento = "SOLICITAR_COMPLEMENTO";

    private sealed record Estado(Guid UsuarioId, Guid? ResponsavelUsuarioId, string StatusSolicitacao,
        bool IdentidadeVerificada, byte[] VersaoAtendimento);

    private Task<bool> PermitidoAsync(Guid operador, CancellationToken ct)
        => db.Database.SqlQuery<int>($"""
            SELECT Permitido AS [Value] FROM admin.PermissaoAtiva({operador}, {Permissao})
            """).AnyAsync(ct);

    private IQueryable<SolicitacaoEmAtendimento> Solicitacoes() => db.Database.SqlQueryRaw<SolicitacaoEmAtendimento>("""
        SELECT SolicitacaoPrivacidadeId, UsuarioId, Protocolo, TipoSolicitacao, StatusSolicitacao,
            DescricaoSolicitacao, EscopoSolicitacao, IdentidadeVerificada, DataRecebimento, DataLimiteResposta,
            DataConclusao, RespostaTitular, MotivoIndeferimento, ResponsavelUsuarioId, VersaoAtendimento
        FROM privacidade.SolicitacoesPrivacidade
        """);

    public Task<ResultadoAtendimentoPrivacidade<IReadOnlyList<SolicitacaoEmAtendimento>>> ListarAsync(
        Guid operador, string? status, int pagina, CancellationToken ct)
        => ConsultarAsync<IReadOnlyList<SolicitacaoEmAtendimento>>(operador, async () =>
        {
            var itens = await Solicitacoes().Where(s => status == null || s.StatusSolicitacao == status)
                .OrderByDescending(s => s.DataRecebimento).ThenBy(s => s.SolicitacaoPrivacidadeId)
                .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);
            return new(Sucesso, itens);
        }, ct);

    public Task<ResultadoAtendimentoPrivacidade<SolicitacaoEmAtendimento>> ObterAsync(Guid operador, Guid id, CancellationToken ct)
        => ConsultarAsync<SolicitacaoEmAtendimento>(operador, async () =>
        {
            var item = await Solicitacoes().SingleOrDefaultAsync(s => s.SolicitacaoPrivacidadeId == id, ct);
            return item is null ? new(NaoEncontrado) : new(Sucesso, item);
        }, ct);

    public Task<ResultadoAtendimentoPrivacidade<IReadOnlyList<EventoSolicitacao>>> HistoricoAsync(
        Guid operador, Guid id, int pagina, CancellationToken ct)
        => ConsultarAsync<IReadOnlyList<EventoSolicitacao>>(operador, async () =>
        {
            if (!await Solicitacoes().AnyAsync(s => s.SolicitacaoPrivacidadeId == id, ct))
                return new(NaoEncontrado);

            var itens = await db.Database.SqlQuery<EventoSolicitacao>($"""
                SELECT HistoricoSolicitacaoId, StatusAnterior, StatusNovo, Acao, Descricao, RealizadoPorUsuarioId, DataEvento
                FROM privacidade.HistoricoSolicitacoesPrivacidade WHERE SolicitacaoPrivacidadeId = {id}
                ORDER BY HistoricoSolicitacaoId OFFSET {(pagina - 1) * TamanhoPagina} ROWS
                    FETCH NEXT {TamanhoPagina} ROWS ONLY
                """).ToListAsync(ct);
            return new(Sucesso, itens);
        }, ct);

    public Task<StatusAtendimentoPrivacidade> AssumirAsync(Guid operador, Guid id, AssumirSolicitacao dados, CancellationToken ct)
        => AlterarAsync(operador, id, dados.VersaoAtendimento, async atual =>
        {
            if (atual.StatusSolicitacao is not ("RECEBIDA" or EmAnalise or Aguardando))
                return Conflito;
            if (atual.ResponsavelUsuarioId == operador && atual.StatusSolicitacao != "RECEBIDA")
                return Sucesso;
            if (atual.ResponsavelUsuarioId is Guid responsavel && responsavel != operador &&
                await PermitidoAsync(responsavel, ct))
                return Conflito;

            var novo = atual.StatusSolicitacao == Aguardando ? Aguardando : EmAnalise;
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE privacidade.SolicitacoesPrivacidade
                SET StatusSolicitacao = {novo}, ResponsavelUsuarioId = {operador}
                WHERE SolicitacaoPrivacidadeId = {id}
                """, ct);
            await RegistrarAsync(id, operador, atual.StatusSolicitacao, novo, "ASSUMIR_ATENDIMENTO", null, ct);
            return Sucesso;
        }, ct);

    public Task<StatusAtendimentoPrivacidade> SolicitarComplementoAsync(Guid operador, Guid id, PedirComplemento dados, CancellationToken ct)
        => AlterarAsync(operador, id, dados.VersaoAtendimento, async atual =>
        {
            if (atual.ResponsavelUsuarioId != operador || atual.StatusSolicitacao != EmAnalise)
                return Conflito;
            var pergunta = dados.Pergunta.Trim();
            if (pergunta.Length is 0 or > 1500)
                return Invalido;

            await AtualizarStatusAsync(id, Aguardando, ct);
            await RegistrarAsync(id, operador, EmAnalise, Aguardando, AcaoComplemento, pergunta, ct);
            return Sucesso;
        }, ct);

    public Task<StatusAtendimentoPrivacidade> DecidirAsync(Guid operador, Guid id, DecidirSolicitacao dados, CancellationToken ct)
        => AlterarAsync(operador, id, dados.VersaoAtendimento, async atual =>
        {
            if (atual.ResponsavelUsuarioId != operador || atual.StatusSolicitacao != EmAnalise)
                return Conflito;
            var texto = dados.Fundamentacao.Trim();
            if (texto.Length is 0 or > 1000 || dados.Decisao is not ("DEFERIDA" or "PARCIALMENTE_DEFERIDA" or "INDEFERIDA"))
                return Invalido;
            var indeferida = dados.Decisao == "INDEFERIDA";
            if (!indeferida && !dados.IdentidadeVerificada && !atual.IdentidadeVerificada)
                return Invalido;

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE privacidade.SolicitacoesPrivacidade
                SET StatusSolicitacao = {dados.Decisao}, DataConclusao = SYSUTCDATETIME(),
                    RespostaTitular = CASE WHEN {indeferida} = 0 THEN {texto} ELSE NULL END,
                    MotivoIndeferimento = CASE WHEN {indeferida} = 1 THEN {texto} ELSE NULL END,
                    IdentidadeVerificada = CASE WHEN {dados.IdentidadeVerificada} = 1 THEN 1 ELSE IdentidadeVerificada END,
                    DataVerificacaoIdentidade = CASE WHEN {dados.IdentidadeVerificada} = 1
                        THEN COALESCE(DataVerificacaoIdentidade, SYSUTCDATETIME()) ELSE DataVerificacaoIdentidade END
                WHERE SolicitacaoPrivacidadeId = {id}
                """, ct);
            await RegistrarAsync(id, operador, EmAnalise, dados.Decisao, "REGISTRAR_DECISAO", null, ct);
            return Sucesso;
        }, ct);

    public async Task<StatusAtendimentoPrivacidade> ComplementarAsync(Guid usuario, Guid id, ResponderComplemento dados, CancellationToken ct)
    {
        var resposta = dados.Resposta.Trim();
        if (resposta.Length is 0 or > 1500 || dados.EventoId < 1)
            return Invalido;

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var atual = await BloquearAsync(id, usuario, ct);
        if (atual is null)
            return NaoEncontrado;
        if (atual.StatusSolicitacao != Aguardando)
            return Conflito;

        var evento = await db.Database.SqlQuery<long>($"""
            SELECT TOP (1) HistoricoSolicitacaoId AS [Value] FROM privacidade.HistoricoSolicitacoesPrivacidade
            WHERE SolicitacaoPrivacidadeId = {id} AND Acao = {AcaoComplemento}
            ORDER BY HistoricoSolicitacaoId DESC
            """).ToListAsync(ct);
        if (evento.Count == 0 || evento[0] != dados.EventoId)
            return Conflito;

        await AtualizarStatusAsync(id, EmAnalise, ct);
        await RegistrarAsync(id, usuario, Aguardando, EmAnalise, "RESPONDER_COMPLEMENTO", resposta, ct);
        await tx.CommitAsync(ct);
        return Sucesso;
    }

    private async Task<ResultadoAtendimentoPrivacidade<T>> ConsultarAsync<T>(Guid operador,
        Func<Task<ResultadoAtendimentoPrivacidade<T>>> consultar, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        if (!await PermitidoAsync(operador, ct))
            return new(Proibido);
        var resultado = await consultar();
        await tx.CommitAsync(ct);
        return resultado;
    }

    private async Task<StatusAtendimentoPrivacidade> AlterarAsync(Guid operador, Guid id, byte[] versao,
        Func<Estado, Task<StatusAtendimentoPrivacidade>> alterar, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (!await PermitidoAsync(operador, ct))
            return Proibido;
        var atual = await BloquearAsync(id, null, ct);
        if (atual is null)
            return NaoEncontrado;
        if (atual.UsuarioId == operador)
            return Proibido;
        if (!atual.VersaoAtendimento.AsSpan().SequenceEqual(versao))
            return Conflito;
        var resultado = await alterar(atual);
        if (resultado == Sucesso)
            await tx.CommitAsync(ct);
        return resultado;
    }

    private Task<Estado?> BloquearAsync(Guid id, Guid? titular, CancellationToken ct)
        => db.Database.SqlQuery<Estado>($"""
            SELECT UsuarioId, ResponsavelUsuarioId, StatusSolicitacao, IdentidadeVerificada, VersaoAtendimento
            FROM privacidade.SolicitacoesPrivacidade WITH (UPDLOCK,HOLDLOCK)
            WHERE SolicitacaoPrivacidadeId = {id} AND ({titular} IS NULL OR UsuarioId = {titular})
            """).SingleOrDefaultAsync(ct);

    private Task AtualizarStatusAsync(Guid id, string status, CancellationToken ct) => db.Database.ExecuteSqlInterpolatedAsync($"""
        UPDATE privacidade.SolicitacoesPrivacidade SET StatusSolicitacao = {status} WHERE SolicitacaoPrivacidadeId = {id}
        """, ct);

    private Task RegistrarAsync(Guid id, Guid autor, string anterior, string novo, string acao, string? descricao,
        CancellationToken ct) => db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT privacidade.HistoricoSolicitacoesPrivacidade
                (SolicitacaoPrivacidadeId, StatusAnterior, StatusNovo, Acao, Descricao, RealizadoPorUsuarioId)
            VALUES ({id}, {anterior}, {novo}, {acao}, {descricao}, {autor})
            """, ct);
}
