using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Vidas;
using ParallelMe.Application.DTOs.Vidas;

namespace ParallelMe.Infrastructure.Repositories.Vidas;

public sealed partial class HistoriaRepository
{
    public async Task<List<ArquivoVida>?> ListarArquivosAsync(Guid usuario, Guid vida, Guid? historia, int pagina, CancellationToken ct,
        string? nome = null, string? categoria = null, DateTime? desde = null, DateTime? antesDe = null,
        Guid? categoriaHistoriaId = null, bool semCategoria = false)
    {
        if (!await Seguranca.VidasAcessiveis(usuario, vida).AnyAsync(ct) ||
            (historia.HasValue && !await Visiveis(usuario, vida).AnyAsync(h => h.HistoriaId == historia, ct)))
            return null;

        var consulta = ArquivosVisiveis(usuario, vida).Where(a => !historia.HasValue || a.HistoriaId == historia);
        if (!string.IsNullOrWhiteSpace(nome))
        {
            var termo = nome.Trim();
            consulta = consulta.Where(a => a.NomeOriginal.Contains(termo));
        }

        consulta = categoria switch
        {
            "imagem" => consulta.Where(a => a.TipoMime.StartsWith("image/")),
            "audio" => consulta.Where(a => a.TipoMime.StartsWith("audio/")),
            "video" => consulta.Where(a => a.TipoMime.StartsWith("video/")),
            "pdf" => consulta.Where(a => a.TipoMime == "application/pdf"),
            _ => consulta
        };

        if (categoriaHistoriaId is Guid categoriaHistoria)
            consulta = consulta.Where(a => a.CategoriaHistoriaId == categoriaHistoria);
        else if (semCategoria)
            consulta = consulta.Where(a => a.CategoriaHistoriaId == null);

        if (desde is { } inicio)
            consulta = consulta.Where(a => a.DataUpload >= inicio);
        if (antesDe is { } fim)
            consulta = consulta.Where(a => a.DataUpload < fim);

        return await consulta
            .OrderByDescending(a => a.DataUpload).ThenBy(a => a.ArquivoId).ThenBy(a => a.HistoriaId)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);
    }

    public async Task<List<CategoriaArquivosVida>?> ListarCategoriasAsync(Guid usuario, Guid vida, CancellationToken ct)
    {
        if (!await Seguranca.VidasAcessiveis(usuario, vida).AnyAsync(ct))
            return null;

        return await ArquivosVisiveis(usuario, vida)
            .Select(a => new { a.CategoriaHistoriaId, a.NomeCategoriaHistoria })
            .Distinct()
            .OrderBy(c => c.NomeCategoriaHistoria).ThenBy(c => c.CategoriaHistoriaId)
            .Select(c => new CategoriaArquivosVida(c.CategoriaHistoriaId, c.NomeCategoriaHistoria))
            .ToListAsync(ct);
    }

    public async Task<ConteudoAnexoHistoria?> BaixarArquivoAsync(Guid usuario, Guid vida, Guid arquivo, CancellationToken ct)
    {
        var historia = await ArquivosVisiveis(usuario, vida).Where(a => a.ArquivoId == arquivo)
            .OrderBy(a => a.HistoriaId).Select(a => (Guid?)a.HistoriaId).FirstOrDefaultAsync(ct);
        return historia is Guid id ? await BaixarAnexoAsync(usuario, vida, id, arquivo, ct) : null;
    }

    private IQueryable<ArquivoVida> ArquivosVisiveis(Guid usuario, Guid vida)
    {
        var historias = Visiveis(usuario, vida);
        return db.Database.SqlQuery<ArquivoVida>($"""
            SELECT a.ArquivoId, h.HistoriaId, h.Titulo AS Historia, a.NomeOriginal,
                m.TipoMime, a.TamanhoBytes, a.DataUpload, v.Capa,
                g.CategoriaHistoriaId, g.Nome AS NomeCategoriaHistoria
            FROM armazenamento.Arquivos a
            JOIN armazenamento.ConteudosArquivos c ON c.ArquivoId = a.ArquivoId
            JOIN (
                SELECT ArquivoId, RegistroId, CONVERT(bit, MAX(CASE WHEN Finalidade = 'CAPA' THEN 1 ELSE 0 END)) AS Capa
                FROM armazenamento.VinculosArquivos
                WHERE VidaId = {vida} AND TipoRegistro = 'HISTORIA' AND Finalidade IN ('ANEXO','CAPA') AND DataDesvinculo IS NULL
                GROUP BY ArquivoId, RegistroId
            ) v ON v.ArquivoId = a.ArquivoId
            JOIN vidas.Historias h ON h.HistoriaId = v.RegistroId AND h.VidaId = {vida}
            LEFT JOIN vidas.CategoriasHistoria g ON g.CategoriaHistoriaId = h.CategoriaHistoriaId
                AND (g.VidaId IS NULL OR g.VidaId = h.VidaId)
            CROSS APPLY armazenamento.ClassificarMidia(COALESCE(SUBSTRING(c.Conteudo, 1, 16), c.PrefixoMidia)) m
            WHERE a.StatusArquivo = 'ATIVO' AND a.StatusVerificacao IN ('APROVADO','INDEFINIDO')
            """).Where(a => historias.Any(h => h.HistoriaId == a.HistoriaId));
    }
}
