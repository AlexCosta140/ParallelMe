using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using ParallelMe.Application.DTOs.Comercial;
using ParallelMe.Application.Exceptions;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Vidas;

namespace ParallelMe.Infrastructure.Repositories.Comercial;

public sealed record SituacaoAppStore(Guid AssinaturaId, string Estado, string Plano, DateTime FimPeriodo);
public sealed record AssinaturaAppStoreVencida(Guid AssinaturaId, Guid UsuarioId);

public sealed class AssinaturasAppStore(ParallelMeDbContext db, VerificacaoAppStore verificacao, IConfiguration config, TimeProvider relogio)
{
    private const string Loja = "APP_STORE";
    private sealed record Vinculo(Guid AssinaturaId, Guid UsuarioId, Guid PlanoId, string Estado, DateTime FimPeriodo);
    private sealed record Ciclo(Guid CicloId, string Estado, DateTime Fim);

    public Task<SituacaoAppStore?> ObterAsync(Guid usuario, CancellationToken ct) =>
        db.Database.SqlQuery<SituacaoAppStore>($"""
            SELECT a.AssinaturaId, a.StatusAssinatura AS Estado, p.CodigoPlano AS Plano, a.DataFimPeriodoAtual AS FimPeriodo
            FROM assinaturas.VinculosAppStore v JOIN assinaturas.Assinaturas a ON a.AssinaturaId = v.AssinaturaId
            JOIN assinaturas.Planos p ON p.PlanoId = a.PlanoId WHERE a.UsuarioId = {usuario}
            """).OrderByDescending(a => a.FimPeriodo).ThenBy(a => a.AssinaturaId).FirstOrDefaultAsync(ct);

    public async Task<ResultadoRenovacao<SituacaoAppStore>> SincronizarAsync(Guid usuario, string id, CancellationToken ct)
    {
        if (!bool.TryParse(config["AppStore:AtivacaoHabilitada"], out var habilitada) || !habilitada)
            throw new ParametroSistemaIndisponivelException("A ativação pela App Store está desabilitada.");

        var (resultado, _, prova) = await verificacao.ConsultarAsync(usuario, id, ct);
        if (prova is null)
            return new(resultado);
        if (prova.Ambiente == "Sandbox" && !await db.Database.SqlQueryRaw<int>("""
            SELECT 1 AS [Value] WHERE DB_NAME() IN ('ParallelMe_Dev','ParallelMe_Test')
            """).AnyAsync(ct))
            return new(ResultadoFinanceiro.Conflito);

        var cadeia = Hash(prova, prova.Original);
        var pagamento = Convert.ToHexString(Hash(prova, prova.Transacao));
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
            if (!await new SegurancaVida(db).BloquearUsuario(usuario, ct))
                return new(ResultadoFinanceiro.NaoEncontrado);
            var atual = await db.Database.SqlQuery<Vinculo>($"""
                SELECT a.AssinaturaId, a.UsuarioId, a.PlanoId, a.StatusAssinatura AS Estado, a.DataFimPeriodoAtual AS FimPeriodo
                FROM assinaturas.VinculosAppStore v WITH (UPDLOCK,HOLDLOCK)
                JOIN assinaturas.Assinaturas a ON a.AssinaturaId = v.AssinaturaId WHERE v.ReferenciaOriginal = {cadeia}
                """).SingleOrDefaultAsync(ct);
            if (atual is not null && atual.UsuarioId != usuario)
                return new(ResultadoFinanceiro.NaoEncontrado);

            var ciclo = atual is null ? null : await db.Database.SqlQuery<Ciclo>($"""
                SELECT CicloAssinaturaId AS CicloId, StatusCiclo AS Estado, DataFim AS Fim
                FROM assinaturas.CiclosAssinatura
                WHERE AssinaturaId = {atual.AssinaturaId} AND ProvedorPagamento = {Loja} AND ReferenciaPagamento = {pagamento}
                """).SingleOrDefaultAsync(ct);
            if (atual is not null && ciclo is not null)
            {
                if (prova.Revogada && atual.Estado == "ATIVA" && ciclo.Estado == "PAGO" && ciclo.Fim == atual.FimPeriodo)
                    await EncerrarDentroAsync(atual.AssinaturaId, usuario, relogio.GetUtcNow().UtcDateTime, ciclo.CicloId, ct);
                var existente = await SituacaoAsync(atual.AssinaturaId, ct);
                await tx.CommitAsync(ct);
                return new(ResultadoFinanceiro.Sucesso, existente);
            }

            var compraEm = prova.Inicio?.UtcDateTime;
            var inicio = atual is not null && compraEm < atual.FimPeriodo ? atual.FimPeriodo : compraEm;
            var fim = prova.Fim.UtcDateTime;
            var agora = relogio.GetUtcNow().UtcDateTime;
            if (!prova.Ativa || inicio is null || inicio.Value > agora || fim <= agora || inicio.Value >= fim ||
                prova.Moeda != "BRL" || prova.PrecoMil is null or < 0 or > 9999999999990L || prova.PrecoMil % 10 != 0 ||
                (atual is not null && fim <= atual.FimPeriodo))
                return new(ResultadoFinanceiro.Conflito);

            var atualId = atual?.AssinaturaId;
            if (await db.Assinaturas.AnyAsync(a => a.UsuarioId == usuario &&
                (atualId == null || a.AssinaturaId != atualId) &&
                (a.StatusAssinatura == "ATIVA" || a.StatusAssinatura == "PENDENTE" ||
                    a.StatusAssinatura == "EM_ATRASO" || a.StatusAssinatura == "SUSPENSA"), ct))
                return new(ResultadoFinanceiro.Conflito);

            if (await db.Database.SqlQuery<int>($"""
                SELECT 1 AS [Value] FROM pagamentos.Transacoes
                WHERE UsuarioId = {usuario} AND TipoOrigem = 'ASSINATURA'
                    AND StatusTransacao IN ('CRIADA','AGUARDANDO_PAGAMENTO') AND DataExpiracao > {agora}
                """).AnyAsync(ct))
                return new(ResultadoFinanceiro.Conflito);

            var plano = await db.Database.SqlQuery<Guid>($"""
                SELECT p.PlanoId AS [Value] FROM assinaturas.Planos p JOIN assinaturas.ProdutosLojas l ON l.PlanoId = p.PlanoId
                WHERE l.Loja = {Loja} AND l.Aplicativo = {prova.Aplicativo} AND l.Produto = {prova.Produto}
                    AND l.PlanoBase = '' AND p.CodigoPlano = {prova.Plano}
                    AND ((l.Ativo = 1 AND p.Ativo = 1 AND p.DisponivelParaVenda = 1) OR p.PlanoId = {atual?.PlanoId})
                """).SingleOrDefaultAsync(ct);
            if (plano == Guid.Empty || (atual is not null && atual.PlanoId != plano))
                return new(ResultadoFinanceiro.Conflito);

            var assinatura = atualId ?? Guid.NewGuid();
            var cicloNovo = Guid.NewGuid();
            var valor = prova.PrecoMil.Value / 1000m;
            var evento = atual is null ? "CONTRATACAO" : "RENOVACAO";
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                IF {atualId} IS NULL
                BEGIN
                    INSERT assinaturas.Assinaturas (AssinaturaId, UsuarioId, PlanoId, StatusAssinatura, ProvedorPagamento,
                        DataInicioVigencia, DataFimPeriodoAtual, RenovacaoAutomatica)
                    VALUES ({assinatura}, {usuario}, {plano}, 'ATIVA', {Loja}, {inicio.Value}, {fim}, 1);
                    INSERT assinaturas.VinculosAppStore (ReferenciaOriginal, AssinaturaId, Ambiente)
                    VALUES ({cadeia}, {assinatura}, {prova.Ambiente});
                END
                ELSE
                    UPDATE assinaturas.Assinaturas SET DataInicioVigencia = {inicio.Value}, DataFimPeriodoAtual = {fim},
                        StatusAssinatura = 'ATIVA', DataCancelamentoEfetivo = NULL, DataAlteracao = {agora}
                    WHERE AssinaturaId = {assinatura};

                DECLARE @numero int = 1 + (SELECT COALESCE(MAX(NumeroCiclo), 0) FROM assinaturas.CiclosAssinatura
                    WHERE AssinaturaId = {assinatura});
                INSERT assinaturas.CiclosAssinatura (CicloAssinaturaId, IdentificadorCiclo, AssinaturaId, PlanoId,
                    NumeroCiclo, DataInicio, DataFim, ValorCobrado, Moeda, StatusCiclo, ProvedorPagamento,
                    ReferenciaPagamento, DataPagamento)
                VALUES ({cicloNovo}, {cicloNovo}, {assinatura}, {plano}, @numero, {inicio.Value}, {fim},
                    {valor}, 'BRL', 'PAGO', {Loja}, {pagamento}, {compraEm});

                INSERT assinaturas.HistoricoAssinaturas (AssinaturaId, UsuarioId, TipoEvento, StatusAnterior,
                    StatusNovo, PlanoAnteriorId, PlanoNovoId)
                VALUES ({assinatura}, {usuario}, {evento}, {atual?.Estado}, 'ATIVA', {atual?.PlanoId}, {plano});
                """, ct);

            await EncerramentoCiclosAssinatura.AplicarAsync(db, assinatura, usuario, agora, ct);
            await BeneficiosCiclo.GerarAsync(db, usuario, plano, cicloNovo, inicio.Value, fim, null, true, ct);
            var nova = await SituacaoAsync(assinatura, ct);
            await tx.CommitAsync(ct);
            return new(ResultadoFinanceiro.Sucesso, nova);
        }
        catch (SqlException ex) when (ex.Number is 2601 or 2627 or 1205)
        {
            return new(ResultadoFinanceiro.Conflito);
        }
    }

    public Task<List<AssinaturaAppStoreVencida>> VencidasAsync(CancellationToken ct) =>
        db.Database.SqlQueryRaw<AssinaturaAppStoreVencida>("""
            SELECT TOP (30) a.AssinaturaId, a.UsuarioId FROM assinaturas.VinculosAppStore v
            JOIN assinaturas.Assinaturas a ON a.AssinaturaId = v.AssinaturaId
            WHERE a.StatusAssinatura = 'ATIVA' AND a.DataFimPeriodoAtual <= SYSUTCDATETIME()
            ORDER BY a.DataFimPeriodoAtual, a.AssinaturaId
            """).ToListAsync(ct);

    public async Task ExpirarAsync(AssinaturaAppStoreVencida vencida, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] FROM usuarios.Usuarios WITH (UPDLOCK,HOLDLOCK) WHERE UsuarioId = {vencida.UsuarioId}
            """).AnyAsync(ct))
            return;
        await EncerrarDentroAsync(vencida.AssinaturaId, vencida.UsuarioId, relogio.GetUtcNow().UtcDateTime, null, ct);
        await tx.CommitAsync(ct);
    }

    private async Task EncerrarDentroAsync(Guid assinatura, Guid usuario, DateTime agora, Guid? revogado, CancellationToken ct)
    {
        var encerradas = await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE a SET StatusAssinatura = 'ENCERRADA', DataAlteracao = {agora}
            FROM assinaturas.Assinaturas a JOIN assinaturas.VinculosAppStore v ON v.AssinaturaId = a.AssinaturaId
            WHERE a.AssinaturaId = {assinatura} AND a.UsuarioId = {usuario} AND a.StatusAssinatura = 'ATIVA'
                AND ({revogado} IS NOT NULL OR a.DataFimPeriodoAtual <= {agora});
            """, ct);
        if (encerradas == 0)
            return;

        if (revogado is Guid id)
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE assinaturas.CiclosAssinatura SET StatusCiclo = 'ESTORNADO' WHERE CicloAssinaturaId = {id};
                UPDATE ia.CiclosCreditos SET StatusCiclo = 'ENCERRADO', DataEncerramento = {agora}
                WHERE IdentificadorCiclo = {id} AND UsuarioId = {usuario} AND StatusCiclo = 'ATIVO';
                UPDATE armazenamento.CiclosArmazenamento SET StatusCiclo = 'ENCERRADO'
                WHERE IdentificadorCiclo = {id.ToString("D")} AND UsuarioId = {usuario} AND StatusCiclo = 'ATIVO';
                """, ct);

        var evento = revogado.HasValue ? "REVOGACAO_APP_STORE" : "FIM_PERIODO_PAGO";
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT assinaturas.HistoricoAssinaturas (AssinaturaId, UsuarioId, TipoEvento, StatusAnterior, StatusNovo)
            VALUES ({assinatura}, {usuario}, {evento}, 'ATIVA', 'ENCERRADA');
            """, ct);
        await EncerramentoCiclosAssinatura.AplicarAsync(db, assinatura, usuario, agora, ct);
        await VidasSemAssinatura.InativarAsync(db, usuario, agora, ct);
    }

    private Task<SituacaoAppStore> SituacaoAsync(Guid assinatura, CancellationToken ct) =>
        db.Database.SqlQuery<SituacaoAppStore>($"""
            SELECT a.AssinaturaId, a.StatusAssinatura AS Estado, p.CodigoPlano AS Plano, a.DataFimPeriodoAtual AS FimPeriodo
            FROM assinaturas.Assinaturas a JOIN assinaturas.Planos p ON p.PlanoId = a.PlanoId
            WHERE a.AssinaturaId = {assinatura}
            """).SingleAsync(ct);

    private static byte[] Hash(EvidenciaAppStore prova, string id) =>
        SHA256.HashData(Encoding.UTF8.GetBytes($"{prova.Aplicativo}/{prova.Ambiente}/{id}"));
}
