using System.Data;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.IA;

namespace ParallelMe.Infrastructure.Repositories.Vidas;

public sealed partial class ConversasVida
{
    private const int MaximoMensagensExportacao = 500;
    private const int MaximoBytesTextoExportacao = 1_000_000;

    public async Task<(ResultadoExportacaoConversa Resultado, ConteudoExportacaoConversa? Conteudo)> ExportarAsync(
        Guid usuario, Guid vida, Guid conversa, Guid? compartilhamento, long? de, long? ate, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var fontes = Conversas(usuario, vida).Where(c => c.ConversaId == conversa && c.CompartilhamentoId == compartilhamento);
        var fonte = await fontes.SingleOrDefaultAsync(ct);
        if (fonte is null)
            return (ResultadoExportacaoConversa.NaoEncontrada, null);

        var mensagens = MensagensVisiveis(fontes, conversa, compartilhamento)
            .Where(m => (!de.HasValue || m.NumeroSequencial >= de) && (!ate.HasValue || m.NumeroSequencial <= ate));

        if (await mensagens.Take(MaximoMensagensExportacao + 1).CountAsync(ct) > MaximoMensagensExportacao ||
            await mensagens.SumAsync(m => (long?)EF.Functions.DataLength(m.Conteudo), ct) > MaximoBytesTextoExportacao)
            return (ResultadoExportacaoConversa.LimiteExcedido, null);

        var dados = await mensagens.OrderBy(m => m.NumeroSequencial).ToListAsync(ct);
        await tx.CommitAsync(ct);
        return (ResultadoExportacaoConversa.Sucesso, new(fonte.Titulo, dados));
    }
}
