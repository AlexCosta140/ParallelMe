using System.Data;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.IA;

namespace ParallelMe.Infrastructure.Repositories.IA;

public sealed partial class ConsultaAdministrativaIa
{
    private const string PermissaoEdicao = "IA.GERIR_CONFIGURACOES";
    private sealed record ConfiguracaoEditavel(Guid ConfiguracaoPlanoId, Guid ModeloId, int VersaoConfiguracao, string? ParametrosJson);
    private sealed record ModeloEditavel(Guid ModeloId, Guid ProvedorId, string CodigoModelo);

    public async Task<(ResultadoEdicaoIa Resultado, int Versao)> EditarAsync(Guid operador, string plano, string funcao,
        EditarConfiguracaoIa dados, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (!await db.Database.SqlQuery<int>($"""
            SELECT Permitido AS [Value] FROM admin.PermissaoAtiva({operador}, {PermissaoEdicao})
            """).AnyAsync(ct))
            return (ResultadoEdicaoIa.Proibido, 0);

        if (plano is not ("A" or "B" or "C") || funcao.Length is 0 or > 80 ||
            dados.VersaoAtual is null or < 0 || dados.CreditosPorResposta is < 1 or > 1000000 ||
            dados.MaxTokensSaida is < 256 or > 4096 || dados.Provedor?.Trim().Length is null or 0 or > 50 ||
            dados.Modelo?.Trim().Length is null or 0 or > 150 || dados.Motivo?.Length > 500 ||
            (dados.ModeloComplexo is null) != (dados.LimiarCaracteres is null) ||
            (dados.ModeloComplexo is not null && (plano != "C" || funcao != "CONVERSA" ||
                dados.ModeloComplexo.Trim().Length is 0 or > 150 || dados.LimiarCaracteres is < 1 or > 16000)))
            return (ResultadoEdicaoIa.Invalido, 0);

        var funcaoId = await db.Database.SqlQuery<Guid>($"""
            SELECT FuncaoId AS [Value] FROM ia.Funcoes WHERE Codigo = {funcao} AND Ativa = 1
            """).SingleOrDefaultAsync(ct);
        if (funcaoId == Guid.Empty)
            return (ResultadoEdicaoIa.Invalido, 0);

        var modelo = await db.Database.SqlQuery<ModeloEditavel>($"""
            SELECT m.ModeloId, m.ProvedorId, m.CodigoModelo FROM ia.Modelos m
            JOIN ia.Provedores p ON p.ProvedorId = m.ProvedorId
            WHERE p.Codigo = {dados.Provedor.Trim()} AND m.CodigoModelo = {dados.Modelo.Trim()}
                AND p.Ativo = 1 AND m.Ativo = 1
                AND (({funcao} = N'AVATAR' AND p.Codigo = N'OPENAI' AND m.SuportaImagem = 1)
                    OR ({funcao} <> N'AVATAR' AND m.SuportaTexto = 1))
            """).SingleOrDefaultAsync(ct);
        if (modelo is null)
            return (ResultadoEdicaoIa.Invalido, 0);

        string? complexo = null;
        if (dados.ModeloComplexo is string codigo)
        {
            complexo = await db.Database.SqlQuery<string>($"""
                SELECT CodigoModelo AS [Value] FROM ia.Modelos
                WHERE ProvedorId = {modelo.ProvedorId} AND CodigoModelo = {codigo.Trim()} AND ModeloId <> {modelo.ModeloId}
                    AND Ativo = 1 AND SuportaTexto = 1
                """).SingleOrDefaultAsync(ct);
            if (complexo is null)
                return (ResultadoEdicaoIa.Invalido, 0);
        }

        var atual = await db.Database.SqlQuery<ConfiguracaoEditavel>($"""
            SELECT ConfiguracaoPlanoId, ModeloId, VersaoConfiguracao, ParametrosJson
            FROM ia.ConfiguracoesPlano WITH (UPDLOCK,HOLDLOCK)
            WHERE CodigoPlano = CONVERT(char(1), {plano}) AND FuncaoId = {funcaoId} AND Ativa = 1
            """).SingleOrDefaultAsync(ct);
        if ((atual?.VersaoConfiguracao ?? 0) != dados.VersaoAtual)
            return (ResultadoEdicaoIa.Conflito, atual?.VersaoConfiguracao ?? 0);

        var ultima = await db.Database.SqlQuery<int>($"""
            SELECT COALESCE(MAX(VersaoConfiguracao), 0) AS [Value]
            FROM ia.ConfiguracoesPlano WITH (UPDLOCK,HOLDLOCK)
            WHERE CodigoPlano = CONVERT(char(1), {plano}) AND FuncaoId = {funcaoId}
            """).SingleAsync(ct);
        if (ultima == int.MaxValue)
            return (ResultadoEdicaoIa.Conflito, atual?.VersaoConfiguracao ?? 0);

        var parametros = atual?.ParametrosJson is string json ? JsonNode.Parse(json) as JsonObject : new JsonObject();
        if (parametros is null)
            return (ResultadoEdicaoIa.Invalido, 0);
        parametros["creditosPorResposta"] = dados.CreditosPorResposta;
        parametros["maxTokensSaida"] = dados.MaxTokensSaida;
        if (complexo is null)
        {
            parametros.Remove("modeloComplexo");
            parametros.Remove("limiarCaracteres");
        }
        else
        {
            parametros["modeloComplexo"] = complexo;
            parametros["limiarCaracteres"] = dados.LimiarCaracteres;
        }

        var novosParametros = parametros.ToJsonString();
        var versao = ultima + 1;
        var id = atual?.ConfiguracaoPlanoId ?? Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            IF {atual?.ConfiguracaoPlanoId} IS NULL
                INSERT ia.ConfiguracoesPlano (ConfiguracaoPlanoId, CodigoPlano, FuncaoId, ModeloId,
                    ParametrosJson, VersaoConfiguracao, AlteradaPorUsuarioId)
                VALUES ({id}, {plano}, {funcaoId}, {modelo.ModeloId}, {novosParametros}, {versao}, {operador});
            ELSE
                UPDATE ia.ConfiguracoesPlano SET ModeloId = {modelo.ModeloId}, ParametrosJson = {novosParametros},
                    VersaoConfiguracao = {versao}, AlteradaPorUsuarioId = {operador}, DataAlteracao = SYSUTCDATETIME()
                WHERE ConfiguracaoPlanoId = {id};

            INSERT ia.HistoricoConfiguracoes (ConfiguracaoPlanoId, VersaoConfiguracao, ModeloAnteriorId,
                ModeloNovoId, ParametrosAnterioresJson, ParametrosNovosJson, AlteradoPorUsuarioId, Motivo)
            VALUES ({id}, {versao}, {atual?.ModeloId}, {modelo.ModeloId}, {atual?.ParametrosJson},
                {novosParametros}, {operador}, {dados.Motivo?.Trim()});
            """, ct);
        await tx.CommitAsync(ct);
        return (ResultadoEdicaoIa.Sucesso, versao);
    }

    public async Task<IReadOnlyList<RevisaoConfiguracaoIa>?> HistoricoAsync(Guid operador, string plano, string funcao,
        int pagina, CancellationToken ct)
    {
        var permitido = db.Database.SqlQuery<int>($"""
            SELECT Permitido AS [Value] FROM admin.PermissaoAtiva({operador}, {Permissao})
            """);
        if (!await permitido.AnyAsync(ct))
            return null;

        const int tamanho = 30;
        return await db.Database.SqlQuery<RevisaoConfiguracaoIa>($"""
            SELECT h.VersaoConfiguracao, p.Codigo AS Provedor, m.CodigoModelo AS Modelo, h.DataAlteracao,
                TRY_CONVERT(bigint, JSON_VALUE(h.ParametrosNovosJson, '$.creditosPorResposta')) AS CreditosPorResposta,
                TRY_CONVERT(int, JSON_VALUE(h.ParametrosNovosJson, '$.maxTokensSaida')) AS MaxTokensSaida
            FROM ia.HistoricoConfiguracoes h JOIN ia.ConfiguracoesPlano c ON c.ConfiguracaoPlanoId = h.ConfiguracaoPlanoId
            JOIN ia.Funcoes f ON f.FuncaoId = c.FuncaoId
            JOIN ia.Modelos m ON m.ModeloId = h.ModeloNovoId JOIN ia.Provedores p ON p.ProvedorId = m.ProvedorId
            WHERE c.CodigoPlano = {plano} AND f.Codigo = {funcao}
            """).Where(h => permitido.Any()).OrderByDescending(h => h.VersaoConfiguracao)
            .ThenByDescending(h => h.DataAlteracao).Skip((pagina - 1) * tamanho).Take(tamanho).ToListAsync(ct);
    }
}
