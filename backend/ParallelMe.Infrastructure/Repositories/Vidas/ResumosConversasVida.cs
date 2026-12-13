using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.IA;

namespace ParallelMe.Infrastructure.Repositories.Vidas;

public sealed partial class ConversasVida
{
    private const int JanelaResumo = 30;
    private const int TrechosPorPapel = 3;
    private const int LimiteTrecho = 400;

    public async Task<ResumoConversa?> ResumirAsync(Guid usuario, Guid vida, Guid conversa, Guid? compartilhamento,
        CancellationToken ct)
    {
        var fontes = Conversas(usuario, vida)
            .Where(c => c.ConversaId == conversa && c.CompartilhamentoId == compartilhamento);
        if (!await fontes.AnyAsync(ct))
            return null;

        var recentes = await MensagensVisiveis(fontes, conversa, compartilhamento)
            .OrderByDescending(m => m.NumeroSequencial).Take(JanelaResumo + 1).ToListAsync(ct);
        var janela = recentes.Take(JanelaResumo).ToArray();

        // A consulta vem da mensagem mais recente para a mais antiga. Uma resposta
        // regenerada substitui as versões anteriores apenas para este resumo.
        var trechos = janela.DistinctBy(m => m.RespostaOriginalId ?? m.MensagemId)
            .Where(m => !string.IsNullOrWhiteSpace(m.Conteudo))
            .GroupBy(m => m.Papel)
            .SelectMany(mensagens => mensagens.Take(TrechosPorPapel))
            .OrderBy(m => m.NumeroSequencial)
            .Select(m => new TrechoResumoConversa(m.MensagemId, m.NumeroSequencial, m.Papel, Abreviar(m.Conteudo)))
            .ToArray();

        return new(janela.Length, recentes.Count > JanelaResumo, trechos);
    }

    private static string Abreviar(string conteudo)
    {
        var trecho = conteudo.Trim();
        if (trecho.Length <= LimiteTrecho)
            return trecho;

        var fim = char.IsHighSurrogate(trecho[LimiteTrecho - 1]) ? LimiteTrecho - 1 : LimiteTrecho;
        return trecho[..fim].TrimEnd() + "…";
    }
}
