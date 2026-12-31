using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Vidas;

namespace ParallelMe.Infrastructure.Repositories.Vidas;

public sealed partial class HistoriaRepository
{
    private IQueryable<MidiaHistoria> MidiasVisiveis(Guid usuario, Guid vida, Guid historia)
        => db.Database.SqlQuery<MidiaHistoria>($"""
            SELECT a.ArquivoId, a.NomeOriginal, m.TipoMime, a.TamanhoBytes, a.DataUpload,
                CONVERT(bit, CASE WHEN v.Finalidade = 'CAPA' THEN 1 ELSE 0 END) AS Capa
            FROM armazenamento.Arquivos a
            JOIN armazenamento.ConteudosArquivos c ON a.ArquivoId = c.ArquivoId
            CROSS APPLY (
                SELECT TOP (1) v.Finalidade FROM armazenamento.VinculosArquivos v
                WHERE v.ArquivoId = a.ArquivoId AND v.VidaId = {vida} AND v.RegistroId = {historia}
                    AND v.TipoRegistro = 'HISTORIA' AND v.Finalidade IN ('ANEXO','CAPA') AND v.DataDesvinculo IS NULL
                ORDER BY CASE WHEN v.Finalidade = 'CAPA' THEN 0 ELSE 1 END, v.VinculoArquivoId
            ) v
            CROSS APPLY armazenamento.ClassificarMidia(COALESCE(SUBSTRING(c.Conteudo, 1, 16), c.PrefixoMidia)) m
            WHERE a.StatusArquivo = 'ATIVO'
                AND a.StatusVerificacao IN ('APROVADO','INDEFINIDO')
            """).Where(_ => Visiveis(usuario, vida).Any(h => h.HistoriaId == historia));

    public async Task<IReadOnlyList<MidiaHistoria>?> ListarMidiasAsync(Guid usuario, Guid vida, Guid historia, string? categoria,
        int pagina, CancellationToken ct)
    {
        if (!await Visiveis(usuario, vida).AnyAsync(h => h.HistoriaId == historia, ct))
            return null;

        var consulta = MidiasVisiveis(usuario, vida, historia);
        if (categoria is not null)
        {
            var tipos = categoria == "outro"
                ? [FormatosMidiaHistoria.Binario]
                : FormatosMidiaHistoria.Reconhecidos.Where(f => f.Categoria == categoria).Select(f => f.TipoMime).ToArray();
            consulta = consulta.Where(m => tipos.Contains(m.TipoMime));
        }

        return await consulta.OrderByDescending(m => m.DataUpload).ThenBy(m => m.ArquivoId)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);
    }

    public Task<MidiaHistoria?> ObterMidiaAsync(Guid usuario, Guid vida, Guid historia, Guid arquivo, CancellationToken ct)
        => MidiasVisiveis(usuario, vida, historia).SingleOrDefaultAsync(m => m.ArquivoId == arquivo, ct);

    public async Task<VisualizacaoMidiaHistoria?> VisualizarMidiaAsync(Guid usuario, Guid vida, Guid historia, Guid arquivo,
        CancellationToken ct)
    {
        var midia = await ObterMidiaAsync(usuario, vida, historia, arquivo, ct);
        if (midia is null || !midia.Visualizavel)
            return midia is null ? null : new(midia.TipoMime, null);

        var anexo = await BaixarAnexoAsync(usuario, vida, historia, arquivo, ct);
        return anexo is null ? null : new(midia.TipoMime, anexo.Conteudo);
    }
}
