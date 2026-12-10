using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.IA;
using ParallelMe.Domain.Entities.Vidas;

namespace ParallelMe.Infrastructure.Repositories.Vidas;

public sealed partial class ConversasVida
{
    public async Task<OperacaoConversa> ClassificarAsync(Guid usuario, Guid vida, Guid conversa, Guid? categoria,
        CancellationToken ct)
    {
        Seguranca.ValidarTransacao();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await BloquearVidaAsync(usuario, vida, ct) ||
            !await Conversas(usuario, vida).AnyAsync(c => c.ConversaId == conversa && c.CompartilhamentoId == null, ct))
            return OperacaoConversa.NaoEncontrada;

        if (!await Seguranca.Participantes(usuario, vida).AnyAsync(p => p.Papel != PapelParticipanteVidaEnum.Leitor, ct))
            return OperacaoConversa.Proibida;

        if (categoria is Guid id && !await db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] FROM vidas.CategoriasHistoria WHERE CategoriaHistoriaId = {id} AND Ativa = 1
                AND (VidaId = {vida} OR (VidaId IS NULL AND CategoriaSistema = 1))
            """).AnyAsync(ct))
            return OperacaoConversa.CategoriaInvalida;

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE ia.Conversas SET CategoriaHistoriaId = {categoria}
            WHERE ConversaId = {conversa} AND VidaId = {vida} AND IniciadaPorUsuarioId = {usuario};
            """, ct);
        await tx.CommitAsync(ct);
        return OperacaoConversa.Sucesso;
    }
}
