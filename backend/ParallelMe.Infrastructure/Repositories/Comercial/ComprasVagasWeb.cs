using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.Comercial;
using ParallelMe.Application.Exceptions;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Vidas;

namespace ParallelMe.Infrastructure.Repositories.Comercial;

public sealed record PrecoVagasWeb(Guid PlanoId, decimal ValorMensal, bool Habilitado, byte[] VersaoRegistro);
public sealed record CotacaoVagasWeb(int Vagas, decimal ValorMensalPorVaga, decimal Valor, string Moeda, DateTimeOffset ValidaAte);
public sealed record CompraVagasWeb(Guid TransacaoId, Guid UsuarioId, short Vagas, decimal Valor, string Moeda, string Estado,
    string EstadoPagamento, DateTimeOffset ValidaAte, DateTimeOffset CriadaEm);
public sealed record EventoCompraVagasWeb(long Id, string Evento, string StatusNovo, DateTimeOffset DataEvento);

public sealed class ComprasVagasWeb(ParallelMeDbContext db, TimeProvider relogio)
{
    internal sealed record Oferta(Guid AssinaturaId, Guid CicloId, decimal ValorMensal, DateTime Inicio, DateTime Fim)
    {
        internal CotacaoVagasWeb Cotar(int vagas, DateTime agora)
        {
            var dias = (decimal)Math.Ceiling((Fim - Inicio).TotalDays);
            var restantes = (decimal)Math.Ceiling((Fim - agora).TotalDays);
            return new(vagas, ValorMensal, Math.Max(0.01m,
                decimal.Round(ValorMensal * vagas * restantes / dias, 2, MidpointRounding.AwayFromZero)), "BRL", new(Fim, TimeSpan.Zero));
        }
    }

    internal static Task<Oferta?> ObterOfertaAsync(ParallelMeDbContext db, Guid usuario, DateTime agora, CancellationToken ct)
        => db.Database.SqlQuery<Oferta>($"""
            SELECT a.AssinaturaId, f.CicloAssinaturaId AS CicloId, p.ValorMensal, f.DataInicio AS Inicio, f.DataFim AS Fim
            FROM assinaturas.Assinaturas a
            JOIN assinaturas.CiclosAssinatura f ON f.AssinaturaId = a.AssinaturaId
            JOIN assinaturas.PrecosVagasWeb p ON p.PlanoId = f.PlanoId AND p.Habilitado = 1
            WHERE a.UsuarioId = {usuario} AND a.StatusAssinatura = 'ATIVA' AND a.CancelamentoAgendado = 0
                AND a.RenovacaoAutomatica = 0 AND a.ProvedorPagamento IN ('MERCADO_PAGO','PROMOCIONAL','FAKE')
                AND f.StatusCiclo = 'PAGO' AND f.Moeda = 'BRL' AND f.DataInicio <= {agora} AND f.DataFim > {agora}
            """).SingleOrDefaultAsync(ct);

    public async Task<CotacaoVagasWeb?> CotarAsync(Guid usuario, int vagas, CancellationToken ct)
    {
        var agora = relogio.GetUtcNow().UtcDateTime;
        return (await ObterOfertaAsync(db, usuario, agora, ct))?.Cotar(vagas, agora);
    }

    public Task<List<CompraVagasWeb>> ListarAsync(Guid? usuario, string? estado, int pagina, CancellationToken ct)
        => Compras().Where(c => (usuario == null || c.UsuarioId == usuario) && (estado == null || c.Estado == estado))
            .OrderByDescending(c => c.CriadaEm).ThenBy(c => c.TransacaoId).Skip((pagina - 1) * 30).Take(30).ToListAsync(ct);

    public Task<CompraVagasWeb?> ObterAsync(Guid usuario, Guid id, CancellationToken ct)
        => Compras().SingleOrDefaultAsync(c => c.UsuarioId == usuario && c.TransacaoId == id, ct);

    public async Task<List<EventoCompraVagasWeb>?> EventosAsync(Guid usuario, Guid id, int pagina, CancellationToken ct)
    {
        if (!await Compras().AnyAsync(c => c.UsuarioId == usuario && c.TransacaoId == id, ct))
            return null;
        return await db.Database.SqlQuery<EventoCompraVagasWeb>($"""
            SELECT HistoricoTransacaoId AS Id, Evento, StatusNovo, TODATETIMEOFFSET(DataEvento, '+00:00') AS DataEvento
            FROM pagamentos.HistoricoTransacoes WHERE TransacaoId = {id}
            """).OrderByDescending(e => e.Id).Skip((pagina - 1) * 30).Take(30).ToListAsync(ct);
    }

    public Task<bool> PodeConsultarAsync(Guid operador, CancellationToken ct)
        => PermitidoAsync(operador, "COMERCIAL.CONSULTAR_VAGAS_WEB", ct);

    public Task<PrecoVagasWeb?> PrecoAsync(Guid plano, CancellationToken ct)
        => Precos(false).SingleOrDefaultAsync(p => p.PlanoId == plano, ct);

    public async Task<(ResultadoFinanceiro, PrecoVagasWeb?)> AlterarPrecoAsync(Guid operador, Guid plano, decimal valor,
        bool habilitado, byte[]? versao, string motivo, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await PodeConsultarAsync(operador, ct) || !await PermitidoAsync(operador, "COMERCIAL.GERIR_PRECO_VAGAS_WEB", ct))
            return (ResultadoFinanceiro.Proibido, null);
        if (!await db.Planos.AnyAsync(p => p.PlanoId == plano, ct))
            return (ResultadoFinanceiro.NaoEncontrado, null);
        var anterior = await Precos(true).SingleOrDefaultAsync(p => p.PlanoId == plano, ct);
        if (anterior is null ? versao is not null : versao is null || !anterior.VersaoRegistro.AsSpan().SequenceEqual(versao))
            return (ResultadoFinanceiro.Conflito, null);
        if (anterior is not null && anterior.ValorMensal == valor && anterior.Habilitado == habilitado)
            return (ResultadoFinanceiro.Sucesso, anterior);
        var jsonAnterior = anterior is null ? null : System.Text.Json.JsonSerializer.Serialize(new { anterior.ValorMensal, anterior.Habilitado });
        var jsonNovo = System.Text.Json.JsonSerializer.Serialize(new { ValorMensal = valor, Habilitado = habilitado });
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE assinaturas.PrecosVagasWeb SET ValorMensal = {valor}, Habilitado = {habilitado} WHERE PlanoId = {plano};
            IF @@ROWCOUNT = 0 INSERT assinaturas.PrecosVagasWeb (PlanoId, ValorMensal, Habilitado)
                VALUES ({plano}, {valor}, {habilitado});
            INSERT admin.AuditoriaAdministrativa (AdministradorUsuarioId, Acao, Modulo, Entidade, EntidadeId,
                Descricao, DadosAnteriores, DadosNovos)
            VALUES ({operador}, 'ALTERAR_PRECO_VAGAS_WEB', 'COMERCIAL', 'PRECO_VAGA_WEB', {plano.ToString("D")}, {motivo},
                {jsonAnterior}, {jsonNovo});
            """, ct);
        var novo = await Precos(false).SingleAsync(p => p.PlanoId == plano, ct);
        await tx.CommitAsync(ct);
        return (ResultadoFinanceiro.Sucesso, novo);
    }

    public Task<List<Guid>> ContasComExpiracaoAsync(CancellationToken ct)
        => db.Database.SqlQueryRaw<Guid>("""
            SELECT TOP (30) vencidas.UsuarioId AS [Value]
            FROM (
                SELECT t.UsuarioId, c.ValidaAte AS Fim
                FROM assinaturas.ComprasVagasWeb c JOIN pagamentos.Transacoes t ON t.TransacaoId = c.TransacaoId
                JOIN assinaturas.CiclosAssinatura f ON f.CicloAssinaturaId = c.CicloAssinaturaId
                WHERE c.Estado = 'ATIVA' AND (c.ValidaAte <= SYSUTCDATETIME() OR f.StatusCiclo <> 'PAGO')
                UNION ALL
                SELECT t.UsuarioId, f.DataFim
                FROM assinaturas.AdicionaisPagosRenovacao r JOIN pagamentos.Transacoes t ON t.TransacaoId = r.TransacaoId
                JOIN assinaturas.CiclosAssinatura f ON f.CicloAssinaturaId = t.CicloAssinaturaId
                WHERE r.Vagas > 0 AND r.CapacidadeReajustada = 0
                    AND (f.DataFim <= SYSUTCDATETIME() OR f.StatusCiclo <> 'PAGO')
            ) vencidas GROUP BY vencidas.UsuarioId ORDER BY MIN(vencidas.Fim), vencidas.UsuarioId
            """).ToListAsync(ct);

    public async Task ExpirarAsync(Guid usuario, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] FROM usuarios.Usuarios WITH (UPDLOCK,HOLDLOCK) WHERE UsuarioId = {usuario}
            """).AnyAsync(ct))
            return;
        var agora = relogio.GetUtcNow().UtcDateTime;
        var qtd = await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE c SET Estado = 'EXPIRADA'
            FROM assinaturas.ComprasVagasWeb c JOIN pagamentos.Transacoes t ON t.TransacaoId = c.TransacaoId
            JOIN assinaturas.CiclosAssinatura f ON f.CicloAssinaturaId = c.CicloAssinaturaId
            WHERE t.UsuarioId = {usuario} AND c.Estado = 'ATIVA' AND (c.ValidaAte <= {agora} OR f.StatusCiclo <> 'PAGO')
            """, ct);
        qtd += await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE r SET CapacidadeReajustada = 1
            FROM assinaturas.AdicionaisPagosRenovacao r JOIN pagamentos.Transacoes t ON t.TransacaoId = r.TransacaoId
            JOIN assinaturas.CiclosAssinatura f ON f.CicloAssinaturaId = t.CicloAssinaturaId
            WHERE t.UsuarioId = {usuario} AND r.Vagas > 0 AND r.CapacidadeReajustada = 0
                AND (f.DataFim <= {agora} OR f.StatusCiclo <> 'PAGO')
            """, ct);
        if (qtd > 0)
            await ReajustarVidasAsync(db, usuario, agora, ct);
        await tx.CommitAsync(ct);
    }

    internal static Task<int> ConcederAsync(ParallelMeDbContext db, Guid usuario, Guid id, DateTime agora, CancellationToken ct)
        => db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE c SET Estado = CASE WHEN c.ValidaAte > {agora} AND f.StatusCiclo = 'PAGO'
                AND a.StatusAssinatura = 'ATIVA' AND u.StatusConta = 2 AND u.EmailConfirmado = 1 THEN 'ATIVA' ELSE 'SEM_VAGAS' END,
                ConfirmadaEm = {agora}
            FROM assinaturas.ComprasVagasWeb c JOIN pagamentos.Transacoes t ON t.TransacaoId = c.TransacaoId
            JOIN assinaturas.CiclosAssinatura f ON f.CicloAssinaturaId = c.CicloAssinaturaId
            JOIN assinaturas.Assinaturas a ON a.AssinaturaId = f.AssinaturaId AND a.UsuarioId = t.UsuarioId
            JOIN usuarios.Usuarios u ON u.UsuarioId = t.UsuarioId
            WHERE c.TransacaoId = {id} AND t.UsuarioId = {usuario} AND c.Estado = 'PENDENTE';
            IF @@ROWCOUNT <> 1 THROW 51017, 'Compra de vagas inconsistente.', 1;
            """, ct);

    internal static async Task EstornarAsync(ParallelMeDbContext db, Guid usuario, Guid id, DateTime agora, CancellationToken ct)
    {
        var anterior = await db.Database.SqlQuery<string>($"""
            SELECT Estado AS [Value] FROM assinaturas.ComprasVagasWeb WHERE TransacaoId = {id}
            """).SingleAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE assinaturas.ComprasVagasWeb SET Estado = 'ESTORNADA'
            WHERE TransacaoId = {id} AND Estado IN ('ATIVA','EXPIRADA','SEM_VAGAS');
            IF @@ROWCOUNT <> 1 THROW 51018, 'Estorno de vagas inconsistente.', 1;
            """, ct);
        if (anterior == "ATIVA")
            await ReajustarVidasAsync(db, usuario, agora, ct);
    }

    private static async Task ReajustarVidasAsync(ParallelMeDbContext db, Guid usuario, DateTime agora, CancellationToken ct)
    {
        var capacidade = await new CalculadorCapacidadeVida(db).CalcularAsync(usuario, ct);
        if (!capacidade.Disponivel || capacidade.LimiteTotal is not int limite)
            throw new ParametroSistemaIndisponivelException("Capacidade de vidas indisponível para ajuste.");
        await VidasSemAssinatura.InativarExcedentesAsync(db, usuario, limite, agora, ct);
    }

    private Task<bool> PermitidoAsync(Guid operador, string permissao, CancellationToken ct)
        => db.Database.SqlQuery<int>($"SELECT Permitido AS [Value] FROM admin.PermissaoAtiva({operador}, {permissao})").AnyAsync(ct);

    private IQueryable<PrecoVagasWeb> Precos(bool bloquear) => db.Database.SqlQueryRaw<PrecoVagasWeb>(bloquear
        ? "SELECT PlanoId, ValorMensal, Habilitado, VersaoRegistro FROM assinaturas.PrecosVagasWeb WITH (UPDLOCK,HOLDLOCK)"
        : "SELECT PlanoId, ValorMensal, Habilitado, VersaoRegistro FROM assinaturas.PrecosVagasWeb");

    private IQueryable<CompraVagasWeb> Compras() => db.Database.SqlQueryRaw<CompraVagasWeb>("""
        SELECT c.TransacaoId, t.UsuarioId, c.Vagas, t.Valor, t.Moeda,
            CASE WHEN c.Estado = 'ATIVA' AND (c.ValidaAte <= SYSUTCDATETIME() OR f.StatusCiclo <> 'PAGO') THEN 'EXPIRADA'
                WHEN c.Estado = 'PENDENTE' AND t.DataExpiracao <= SYSUTCDATETIME() THEN 'EXPIRADA' ELSE c.Estado END AS Estado,
            t.StatusTransacao AS EstadoPagamento, TODATETIMEOFFSET(c.ValidaAte, '+00:00') AS ValidaAte,
            TODATETIMEOFFSET(t.DataCriacao, '+00:00') AS CriadaEm
        FROM assinaturas.ComprasVagasWeb c JOIN pagamentos.Transacoes t ON t.TransacaoId = c.TransacaoId
        JOIN assinaturas.CiclosAssinatura f ON f.CicloAssinaturaId = c.CicloAssinaturaId
        """);
}
