using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.IA;

namespace ParallelMe.Infrastructure.Repositories.Vidas;

public sealed partial class ConversasVida
{
    public async Task<OperacaoConversa> AlterarFavoritoAsync(Guid usuario, Guid vida, Guid conversa,
        Guid? compartilhamento, bool favoritar, CancellationToken ct)
    {
        Seguranca.ValidarTransacao();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await BloquearVidaAsync(usuario, vida, ct) || !await Conversas(usuario, vida)
            .AnyAsync(c => c.ConversaId == conversa && c.CompartilhamentoId == compartilhamento, ct))
            return OperacaoConversa.NaoEncontrada;

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            IF {favoritar} = 1
            BEGIN
                INSERT ia.ConversaFavoritos (UsuarioId, ConversaId, CompartilhamentoId)
                SELECT {usuario}, {conversa}, {compartilhamento}
                WHERE NOT EXISTS (
                    SELECT 1 FROM ia.ConversaFavoritos
                    WHERE UsuarioId = {usuario} AND ConversaId = {conversa}
                        AND (CompartilhamentoId = {compartilhamento} OR
                            (CompartilhamentoId IS NULL AND {compartilhamento} IS NULL)));
            END
            ELSE
                DELETE FROM ia.ConversaFavoritos
                WHERE UsuarioId = {usuario} AND ConversaId = {conversa}
                    AND (CompartilhamentoId = {compartilhamento} OR
                        (CompartilhamentoId IS NULL AND {compartilhamento} IS NULL));
            """, ct);
        await tx.CommitAsync(ct);
        return OperacaoConversa.Sucesso;
    }
}
