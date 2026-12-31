using System.Data;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Privacidade;
using ParallelMe.Infrastructure.Data;
using static ParallelMe.Application.Abstractions.Privacidade.StatusDesidentificacao;

namespace ParallelMe.Infrastructure.Repositories.Privacidade;

public sealed class RevisoesRetencaoConta(ParallelMeDbContext db)
{
    private const string Preparar = "PRIVACIDADE.PREPARAR_DESIDENTIFICACAO";
    private const string Revisar = "PRIVACIDADE.REVISAR_DESIDENTIFICACAO";
    private static readonly string[] Escopos = ["TEXTOS_LIVRES", "BACKUPS", "FORNECEDORES"];

    private sealed record Pedido(Guid UsuarioId, Guid SolicitadoPor, string Status);
    public sealed record Revisao(long RevisaoId, string Escopo, string Estado, DateOnly? RevisarEm,
        string ReferenciaEvidencia, Guid OperadorId, DateTime CriadoEm);
    public sealed record Situacao(string Escopo, string Estado, bool RevisaoVencida, Revisao? Revisao);
    public sealed record Alteracao(long Versao, string Estado, DateOnly? RevisarEm, string ReferenciaEvidencia);

    public async Task<ResultadoDesidentificacao<IReadOnlyList<Situacao>>> ConsultarAsync(Guid operador, Guid id, CancellationToken ct)
    {
        if (!await PodeConsultarAsync(operador, ct))
            return new(Proibido);
        if (!await db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] FROM privacidade.DesidentificacoesConta WHERE PedidoId = {id}
            """).AnyAsync(ct))
            return new(NaoEncontrado);

        var atuais = await db.Database.SqlQuery<Revisao>($"""
            SELECT r.RevisaoId, r.Escopo, r.Estado, r.RevisarEm, r.ReferenciaEvidencia, r.OperadorId, r.CriadoEm
            FROM (SELECT *, ROW_NUMBER() OVER (PARTITION BY Escopo ORDER BY RevisaoId DESC) AS Ordem
                FROM privacidade.RevisoesRetencaoConta WHERE PedidoId = {id}) r WHERE r.Ordem = 1
            """).ToListAsync(ct);
        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);
        return new(Sucesso, Escopos.Select(e =>
        {
            var atual = atuais.SingleOrDefault(r => r.Escopo == e);
            return new Situacao(e, atual?.Estado ?? "PENDENTE", atual?.RevisarEm <= hoje, atual);
        }).ToArray());
    }

    public async Task<ResultadoDesidentificacao<IReadOnlyList<Revisao>>> HistoricoAsync(Guid operador, Guid id,
        int pagina, CancellationToken ct)
    {
        if (!await PodeConsultarAsync(operador, ct))
            return new(Proibido);
        if (!await db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] FROM privacidade.DesidentificacoesConta WHERE PedidoId = {id}
            """).AnyAsync(ct))
            return new(NaoEncontrado);

        return new(Sucesso, await Revisoes(id).OrderByDescending(r => r.RevisaoId)
            .Skip((pagina - 1) * 30).Take(30).ToListAsync(ct));
    }

    public async Task<ResultadoDesidentificacao<Revisao>> AtualizarAsync(Guid operador, Guid id, string escopo,
        Alteracao dados, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (!await PermitidoAsync(operador, Revisar, ct))
            return new(Proibido);
        if (!Escopos.Contains(escopo))
            return new(NaoEncontrado);
        if (dados.Estado is not ("RETIDO" or "TRATADO") ||
            (dados.Estado == "RETIDO" && (dados.RevisarEm is null || dados.RevisarEm <= DateOnly.FromDateTime(DateTime.UtcNow))) ||
            (dados.Estado == "TRATADO" && dados.RevisarEm is not null))
            return new(Invalido);

        var pedido = await db.Database.SqlQuery<Pedido>($"""
            SELECT UsuarioId, SolicitadoPor, Status FROM privacidade.DesidentificacoesConta WITH (UPDLOCK,HOLDLOCK)
            WHERE PedidoId = {id}
            """).SingleOrDefaultAsync(ct);
        if (pedido is null)
            return new(NaoEncontrado);
        if (pedido.SolicitadoPor == operador || pedido.UsuarioId == operador)
            return new(Proibido);
        if (pedido.Status is not ("APROVADO" or "APLICADO"))
            return new(Conflito);

        var atual = await Revisoes(id).Where(r => r.Escopo == escopo)
            .OrderByDescending(r => r.RevisaoId).FirstOrDefaultAsync(ct);
        if ((atual?.RevisaoId ?? 0) != dados.Versao)
            return new(Conflito);

        var novas = await db.Database.SqlQuery<Revisao>($"""
            INSERT privacidade.RevisoesRetencaoConta (PedidoId, Escopo, Estado, RevisarEm, ReferenciaEvidencia, OperadorId)
            OUTPUT inserted.RevisaoId, inserted.Escopo, inserted.Estado, inserted.RevisarEm,
                inserted.ReferenciaEvidencia, inserted.OperadorId, inserted.CriadoEm
            VALUES ({id}, {escopo}, {dados.Estado}, {dados.RevisarEm}, {dados.ReferenciaEvidencia}, {operador})
            """).ToListAsync(ct);
        await tx.CommitAsync(ct);
        return new(Sucesso, novas.Single());
    }

    private IQueryable<Revisao> Revisoes(Guid id) => db.Database.SqlQuery<Revisao>($"""
        SELECT RevisaoId, Escopo, Estado, RevisarEm, ReferenciaEvidencia, OperadorId, CriadoEm
        FROM privacidade.RevisoesRetencaoConta WHERE PedidoId = {id}
        """);

    private async Task<bool> PodeConsultarAsync(Guid operador, CancellationToken ct)
        => await PermitidoAsync(operador, Revisar, ct) || await PermitidoAsync(operador, Preparar, ct);

    private Task<bool> PermitidoAsync(Guid operador, string permissao, CancellationToken ct)
        => db.Database.SqlQuery<int>($"SELECT Permitido AS [Value] FROM admin.PermissaoAtiva({operador}, {permissao})")
            .AnyAsync(ct);
}
