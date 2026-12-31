using Microsoft.EntityFrameworkCore;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Comercial;

internal static class EncerramentoCiclosAssinatura
{
    internal static Task<int> AplicarAsync(ParallelMeDbContext db, Guid assinatura, Guid usuario, DateTime agora, CancellationToken ct)
        => db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE assinaturas.CiclosAssinatura SET StatusCiclo = 'ENCERRADO'
            WHERE AssinaturaId = {assinatura} AND StatusCiclo = 'PAGO' AND DataFim <= {agora};

            UPDATE c SET StatusCiclo = 'ENCERRADO', DataEncerramento = {agora}
            FROM ia.CiclosCreditos c JOIN assinaturas.CiclosAssinatura a ON a.IdentificadorCiclo = c.IdentificadorCiclo
            WHERE a.AssinaturaId = {assinatura} AND c.UsuarioId = {usuario} AND c.StatusCiclo = 'ATIVO' AND c.DataFim <= {agora};

            UPDATE c SET StatusCiclo = 'ENCERRADO'
            FROM armazenamento.CiclosArmazenamento c JOIN assinaturas.CiclosAssinatura a
                ON TRY_CONVERT(uniqueidentifier, c.IdentificadorCiclo) = a.IdentificadorCiclo
            WHERE a.AssinaturaId = {assinatura} AND c.UsuarioId = {usuario} AND c.StatusCiclo = 'ATIVO' AND c.FimCiclo <= {agora};
            """, ct);
}
