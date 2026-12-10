using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.IA;
using ParallelMe.Application.DTOs.IA;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.IA;

public sealed partial class ConsultaAdministrativaIa(ParallelMeDbContext db) : IConsultaAdministrativaIa
{
    private const string Permissao = "IA.CONSULTAR_CONFIGURACOES";

    public async Task<IReadOnlyList<ConfiguracaoIaAdministrativa>?> ListarAsync(Guid operador, string? plano,
        CancellationToken ct)
    {
        var permitido = db.Database.SqlQuery<int>($"""
            SELECT Permitido AS [Value] FROM admin.PermissaoAtiva({operador}, {Permissao})
            """);
        if (!await permitido.AnyAsync(ct))
            return null;

        return await db.Database.SqlQuery<ConfiguracaoIaAdministrativa>($"""
            SELECT planos.Plano, f.Codigo AS Funcao, f.Nome AS NomeFuncao, f.Ativa AS FuncaoAtiva,
                prov.Codigo AS Provedor, prov.Ativo AS ProvedorAtivo, m.CodigoModelo AS Modelo,
                m.Ativo AS ModeloAtivo, c.VersaoConfiguracao,
                TRY_CONVERT(bigint, JSON_VALUE(c.ParametrosJson, '$.creditosPorResposta')) AS CreditosPorResposta,
                TRY_CONVERT(int, JSON_VALUE(c.ParametrosJson, '$.maxTokensSaida')) AS MaxTokensSaida,
                complexo.CodigoModelo AS ModeloComplexo,
                TRY_CONVERT(int, JSON_VALUE(c.ParametrosJson, '$.limiarCaracteres')) AS LimiarCaracteres
            FROM (VALUES ('A'), ('B'), ('C')) planos(Plano)
            CROSS JOIN ia.Funcoes f
            LEFT JOIN ia.ConfiguracoesPlano c ON c.CodigoPlano = planos.Plano AND c.FuncaoId = f.FuncaoId AND c.Ativa = 1
            LEFT JOIN ia.Modelos m ON m.ModeloId = c.ModeloId
            LEFT JOIN ia.Provedores prov ON prov.ProvedorId = m.ProvedorId
            LEFT JOIN ia.Modelos complexo ON complexo.ProvedorId = m.ProvedorId
                AND complexo.CodigoModelo = JSON_VALUE(c.ParametrosJson, '$.modeloComplexo')
            WHERE {plano} IS NULL OR planos.Plano = {plano}
            """).Where(c => permitido.Any()).OrderBy(c => c.Plano).ThenBy(c => c.Funcao).ToListAsync(ct);
    }
}
