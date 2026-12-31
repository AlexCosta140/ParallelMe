using Microsoft.EntityFrameworkCore;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Comercial;

public sealed record CotacaoEspaco(int PacoteId, string Nome, long EspacoBytes, decimal ValorMensal, decimal Valor,
    string Moeda, DateTimeOffset ValidaAte);
public sealed record CompraEspaco(Guid TransacaoId, Guid UsuarioId, int PacoteId, string Nome, long EspacoBytes, decimal Valor,
    string Moeda, string Estado, string EstadoPagamento, DateTimeOffset ValidaAte, DateTimeOffset CriadaEm, DateTimeOffset? ConfirmadaEm);
public sealed record EventoCompraEspaco(long Id, string Evento, string? EstadoAnterior, string EstadoNovo, DateTimeOffset DataEvento);
public sealed record ResumoComprasEspaco(int Pendentes, int Vigentes, int AConciliar, int Estornadas);

public sealed class ComprasEspacoWeb(ParallelMeDbContext db)
{
    internal sealed record Oferta(int PacoteId, string Nome, long EspacoBytes, decimal ValorMensal, long CicloId,
        Guid AssinaturaId, DateTime InicioCiclo, DateTime FimCiclo)
    {
        internal CotacaoEspaco Cotacao(DateTime agora)
        {
            var dias = (decimal)Math.Ceiling((FimCiclo - InicioCiclo).TotalDays);
            var restantes = (decimal)Math.Ceiling((FimCiclo - agora).TotalDays);
            var valor = Math.Max(0.01m, decimal.Round(ValorMensal * restantes / dias, 2, MidpointRounding.AwayFromZero));
            return new(PacoteId, Nome, EspacoBytes, ValorMensal, valor, "BRL", new(FimCiclo, TimeSpan.Zero));
        }
    }

    internal static Task<Oferta?> OfertaAsync(ParallelMeDbContext db, Guid usuario, int pacote, DateTime agora, CancellationToken ct)
        => db.Database.SqlQuery<Oferta>($"""
            SELECT p.PacoteEspacoId AS PacoteId, p.Nome, p.EspacoBytes, p.ValorMensal,
                c.CicloArmazenamentoId AS CicloId, a.AssinaturaId, c.InicioCiclo, c.FimCiclo
            FROM armazenamento.CiclosArmazenamento c
            JOIN assinaturas.CiclosAssinatura f ON f.IdentificadorCiclo = TRY_CONVERT(uniqueidentifier, c.IdentificadorCiclo)
            JOIN assinaturas.Assinaturas a ON a.AssinaturaId = f.AssinaturaId AND a.UsuarioId = c.UsuarioId
            CROSS JOIN armazenamento.PacotesEspaco p
            WHERE c.UsuarioId = {usuario} AND c.StatusCiclo = 'ATIVO' AND c.InicioCiclo <= {agora} AND c.FimCiclo > {agora}
                AND f.StatusCiclo = 'PAGO' AND f.DataInicio <= {agora} AND f.DataFim = c.FimCiclo
                AND a.StatusAssinatura = 'ATIVA' AND a.CancelamentoAgendado = 0
                AND p.PacoteEspacoId = {pacote} AND p.Ativo = 1 AND p.DisponivelParaVenda = 1 AND p.ValorMensal > 0
            """).SingleOrDefaultAsync(ct);

    public async Task<CotacaoEspaco?> CotarAsync(Guid usuario, int pacote, CancellationToken ct)
    {
        var agora = DateTime.UtcNow;
        return (await OfertaAsync(db, usuario, pacote, agora, ct))?.Cotacao(agora);
    }

    public Task<List<CompraEspaco>> ListarAsync(Guid? usuario, string? estado, int pagina, CancellationToken ct)
        => Consultas().Where(c => (usuario == null || c.UsuarioId == usuario) && (estado == null || c.Estado == estado))
            .OrderByDescending(c => c.CriadaEm).ThenBy(c => c.TransacaoId).Skip((pagina - 1) * 30).Take(30).ToListAsync(ct);

    public Task<CompraEspaco?> ObterAsync(Guid? usuario, Guid id, CancellationToken ct)
        => Consultas().SingleOrDefaultAsync(c => c.TransacaoId == id && (usuario == null || c.UsuarioId == usuario), ct);

    public async Task<List<EventoCompraEspaco>?> EventosAsync(Guid usuario, Guid id, int pagina, CancellationToken ct)
    {
        if (!await Consultas().AnyAsync(c => c.TransacaoId == id && c.UsuarioId == usuario, ct))
            return null;
        return await db.Database.SqlQuery<EventoCompraEspaco>($"""
            SELECT HistoricoTransacaoId AS Id, Evento, StatusAnterior AS EstadoAnterior, StatusNovo AS EstadoNovo,
                TODATETIMEOFFSET(DataEvento, '+00:00') AS DataEvento
            FROM pagamentos.HistoricoTransacoes WHERE TransacaoId = {id}
            """).OrderByDescending(e => e.Id).Skip((pagina - 1) * 30).Take(30).ToListAsync(ct);
    }

    public Task<ResumoComprasEspaco> ResumoAsync(CancellationToken ct)
        => db.Database.SqlQueryRaw<ResumoComprasEspaco>("""
            SELECT COUNT(CASE WHEN c.Estado = 'PENDENTE' AND t.DataExpiracao > SYSUTCDATETIME() THEN 1 END) AS Pendentes,
                COUNT(CASE WHEN c.Estado = 'ATIVA' AND c.ValidaAte > SYSUTCDATETIME() AND f.StatusCiclo = 'ATIVO' THEN 1 END) AS Vigentes,
                COUNT(CASE WHEN c.Estado = 'SEM_COTA' THEN 1 END) AS AConciliar,
                COUNT(CASE WHEN c.Estado = 'ESTORNADA' THEN 1 END) AS Estornadas
            FROM armazenamento.ComprasEspacoWeb c JOIN pagamentos.Transacoes t ON t.TransacaoId = c.TransacaoId
            JOIN armazenamento.CiclosArmazenamento f ON f.CicloArmazenamentoId = c.CicloArmazenamentoId
            """).SingleAsync(ct);

    public Task<bool> PodeConsultarAsync(Guid operador, CancellationToken ct)
        => db.Database.SqlQuery<int>($"""
            SELECT Permitido AS [Value] FROM admin.PermissaoAtiva({operador}, 'COMERCIAL.CONSULTAR_COMPRAS_ESPACO')
            """).AnyAsync(ct);

    private IQueryable<CompraEspaco> Consultas() => db.Database.SqlQueryRaw<CompraEspaco>("""
        SELECT c.TransacaoId, t.UsuarioId, c.PacoteEspacoId AS PacoteId, t.Descricao AS Nome, c.EspacoBytes, t.Valor, t.Moeda,
            CASE WHEN c.Estado = 'ATIVA' AND (c.ValidaAte <= SYSUTCDATETIME() OR f.StatusCiclo <> 'ATIVO') THEN 'EXPIRADA'
                WHEN c.Estado = 'PENDENTE' AND t.DataExpiracao <= SYSUTCDATETIME() THEN 'EXPIRADA' ELSE c.Estado END AS Estado,
            t.StatusTransacao AS EstadoPagamento, TODATETIMEOFFSET(c.ValidaAte, '+00:00') AS ValidaAte,
            TODATETIMEOFFSET(t.DataCriacao, '+00:00') AS CriadaEm, TODATETIMEOFFSET(c.ConfirmadaEm, '+00:00') AS ConfirmadaEm
        FROM armazenamento.ComprasEspacoWeb c JOIN pagamentos.Transacoes t ON t.TransacaoId = c.TransacaoId
        JOIN armazenamento.CiclosArmazenamento f ON f.CicloArmazenamentoId = c.CicloArmazenamentoId
        """);

    internal static Task<int> ConcederAsync(ParallelMeDbContext db, Guid usuario, Guid transacao, DateTime agora, CancellationToken ct)
        => db.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @ciclo bigint, @bytes bigint, @validade datetime2(3);
            SELECT @ciclo = c.CicloArmazenamentoId, @bytes = c.EspacoBytes, @validade = c.ValidaAte
            FROM armazenamento.ComprasEspacoWeb c JOIN pagamentos.Transacoes t ON t.TransacaoId = c.TransacaoId
            WHERE c.TransacaoId = {transacao} AND t.UsuarioId = {usuario} AND c.Estado = 'PENDENTE';
            IF @ciclo IS NULL THROW 51014, 'Compra de espaço inconsistente.', 1;

            UPDATE c SET CotaAdicionalBytes = c.CotaAdicionalBytes + @bytes
            FROM armazenamento.CiclosArmazenamento c
            JOIN assinaturas.CiclosAssinatura f ON f.IdentificadorCiclo = TRY_CONVERT(uniqueidentifier, c.IdentificadorCiclo)
            JOIN assinaturas.Assinaturas a ON a.AssinaturaId = f.AssinaturaId AND a.UsuarioId = c.UsuarioId
            WHERE c.CicloArmazenamentoId = @ciclo AND c.UsuarioId = {usuario} AND c.StatusCiclo = 'ATIVO'
                AND c.InicioCiclo <= {agora} AND c.FimCiclo = @validade AND @validade > {agora}
                AND f.StatusCiclo = 'PAGO' AND f.DataFim = @validade AND a.StatusAssinatura = 'ATIVA'
                AND EXISTS (SELECT 1 FROM usuarios.Usuarios u WHERE u.UsuarioId = {usuario} AND u.StatusConta = 2 AND u.EmailConfirmado = 1)
                AND c.CotaAdicionalBytes <= 9223372036854775807 - @bytes;
            DECLARE @concedida bit = IIF(@@ROWCOUNT = 1, 1, 0);
            UPDATE armazenamento.ComprasEspacoWeb SET Estado = IIF(@concedida = 1, 'ATIVA', 'SEM_COTA'),
                ConfirmadaEm = {agora} WHERE TransacaoId = {transacao};
            IF @concedida = 1
                INSERT armazenamento.MovimentacoesEspaco (UsuarioId, IdentificadorOperacao, TipoMovimentacao, QuantidadeBytes)
                VALUES ({usuario}, {transacao}, 'COTA_CONCEDIDA', @bytes);
            """, ct);

    internal static Task<int> EstornarAsync(ParallelMeDbContext db, Guid usuario, Guid transacao, DateTime agora, CancellationToken ct)
        => db.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @ciclo bigint, @bytes bigint, @estado varchar(12);
            SELECT @ciclo = c.CicloArmazenamentoId, @bytes = c.EspacoBytes, @estado = c.Estado
            FROM armazenamento.ComprasEspacoWeb c JOIN pagamentos.Transacoes t ON t.TransacaoId = c.TransacaoId
            WHERE c.TransacaoId = {transacao} AND t.UsuarioId = {usuario} AND c.Estado IN ('ATIVA','SEM_COTA');
            IF @ciclo IS NULL THROW 51015, 'Estorno de espaço inconsistente.', 1;
            IF @estado = 'ATIVA' AND EXISTS (SELECT 1 FROM armazenamento.CiclosArmazenamento WITH (UPDLOCK,HOLDLOCK)
                WHERE CicloArmazenamentoId = @ciclo AND UsuarioId = {usuario} AND StatusCiclo = 'ATIVO' AND FimCiclo > {agora})
            BEGIN
                UPDATE armazenamento.CiclosArmazenamento SET CotaAdicionalBytes = CotaAdicionalBytes - @bytes
                WHERE CicloArmazenamentoId = @ciclo AND UsuarioId = {usuario} AND CotaAdicionalBytes >= @bytes;
                IF @@ROWCOUNT <> 1 THROW 51016, 'Saldo de espaço exige conciliação.', 1;
                INSERT armazenamento.MovimentacoesEspaco (UsuarioId, IdentificadorOperacao, TipoMovimentacao, QuantidadeBytes)
                VALUES ({usuario}, {transacao}, 'COTA_REMOVIDA', @bytes);
            END;
            UPDATE armazenamento.ComprasEspacoWeb SET Estado = 'ESTORNADA', EstornadaEm = {agora}
            WHERE TransacaoId = {transacao};
            """, ct);
}
