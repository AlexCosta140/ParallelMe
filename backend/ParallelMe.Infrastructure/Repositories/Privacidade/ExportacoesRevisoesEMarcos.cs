using Microsoft.EntityFrameworkCore;

namespace ParallelMe.Infrastructure.Repositories.Privacidade;

public sealed partial class ExportacoesDadosPessoais
{
    private sealed record HistoricoHistoriaExportado(Guid HistoriaId, int Versao, string Titulo, string Conteudo,
        Guid? CategoriaHistoriaId, DateOnly? DataAcontecimento, byte Visibilidade, byte? Classificacao, DateTime DataRegistro);
    private sealed record HistoricoMemoriaExportado(Guid MemoriaId, int Versao, string Titulo, string Conteudo,
        Guid? CategoriaId, byte Importancia, byte Origem, byte Visibilidade, byte? Classificacao, DateTime DataRegistro);
    private sealed record HistoricoBifurcacaoExportado(Guid BifurcacaoId, long RevisaoId, string Titulo, string Decisao, DateTime AlteradaEm);
    private sealed record HistoricoAlternativaExportado(Guid AlternativaId, long RevisaoId, string Titulo, string Consequencia,
        byte Classificacao, DateTime AlteradaEm);
    private sealed record MarcoExportado(Guid MarcoId, Guid VidaId, string Titulo, string? Descricao, DateOnly DataMarco, DateTime AlteradoEm);

    private Task<List<HistoricoHistoriaExportado>> HistoricoHistoriasAsync(Guid usuario, int pagina, CancellationToken ct) =>
        db.Database.SqlQuery<HistoricoHistoriaExportado>($"""
            SELECT r.HistoriaId, r.Versao, r.Titulo, r.Conteudo, r.CategoriaHistoriaId, r.DataAcontecimento,
                r.Visibilidade, r.Classificacao, r.DataRegistro
            FROM vidas.HistoriasHistorico r JOIN vidas.Historias h ON h.HistoriaId = r.HistoriaId
            JOIN vidas.Vidas v ON v.VidaId = h.VidaId AND v.StatusVida = 1
            JOIN vidas.Participantes p ON p.VidaId = v.VidaId AND p.UsuarioId = {usuario} AND p.StatusParticipacao = 1
            WHERE h.CriadoPorUsuarioId = {usuario} AND h.StatusHistoria = 1
            ORDER BY r.DataRegistro DESC, r.HistoriaId, r.Versao
            OFFSET {(pagina - 1) * TamanhoPagina} ROWS FETCH NEXT {TamanhoPagina} ROWS ONLY
            """).ToListAsync(ct);

    private Task<List<HistoricoMemoriaExportado>> HistoricoMemoriasAsync(Guid usuario, int pagina, CancellationToken ct) =>
        db.Database.SqlQuery<HistoricoMemoriaExportado>($"""
            SELECT r.MemoriaId, r.Versao, r.Titulo, r.Conteudo, r.CategoriaId, r.Importancia, r.Origem,
                r.Visibilidade, r.Classificacao, r.DataRegistro
            FROM memorias.MemoriaHistorico r JOIN memorias.Memorias m ON m.MemoriaId = r.MemoriaId
            JOIN vidas.Vidas v ON v.VidaId = m.VidaId AND v.StatusVida = 1
            JOIN vidas.Participantes p ON p.VidaId = v.VidaId AND p.UsuarioId = {usuario} AND p.StatusParticipacao = 1
            WHERE m.CriadoPorUsuarioId = {usuario} AND m.StatusMemoria = 1
            ORDER BY r.DataRegistro DESC, r.MemoriaId, r.Versao
            OFFSET {(pagina - 1) * TamanhoPagina} ROWS FETCH NEXT {TamanhoPagina} ROWS ONLY
            """).ToListAsync(ct);

    private Task<List<HistoricoBifurcacaoExportado>> HistoricoBifurcacoesAsync(Guid usuario, int pagina, CancellationToken ct) =>
        db.Database.SqlQuery<HistoricoBifurcacaoExportado>($"""
            SELECT r.BifurcacaoId, r.RevisaoId, r.Titulo, r.Decisao, r.AlteradaEm
            FROM vidas.RevisoesBifurcacao r JOIN vidas.Bifurcacoes b ON b.BifurcacaoId = r.BifurcacaoId
            WHERE b.UsuarioId = {usuario}
            ORDER BY r.RevisaoId DESC
            OFFSET {(pagina - 1) * TamanhoPagina} ROWS FETCH NEXT {TamanhoPagina} ROWS ONLY
            """).ToListAsync(ct);

    private Task<List<HistoricoAlternativaExportado>> HistoricoAlternativasAsync(Guid usuario, int pagina, CancellationToken ct) =>
        db.Database.SqlQuery<HistoricoAlternativaExportado>($"""
            SELECT r.AlternativaId, r.RevisaoId, r.Titulo, r.Consequencia, r.Classificacao, r.AlteradaEm
            FROM vidas.RevisoesAlternativa r JOIN vidas.AlternativasBifurcacao a ON a.AlternativaId = r.AlternativaId
            WHERE a.UsuarioId = {usuario}
            ORDER BY r.RevisaoId DESC
            OFFSET {(pagina - 1) * TamanhoPagina} ROWS FETCH NEXT {TamanhoPagina} ROWS ONLY
            """).ToListAsync(ct);

    private Task<List<MarcoExportado>> MarcosAsync(Guid usuario, int pagina, CancellationToken ct) =>
        db.Database.SqlQuery<MarcoExportado>($"""
            SELECT MarcoId, VidaId, Titulo, Descricao, DataMarco, AlteradoEm
            FROM vidas.MarcosPessoais WHERE UsuarioId = {usuario}
            ORDER BY DataMarco DESC, MarcoId
            OFFSET {(pagina - 1) * TamanhoPagina} ROWS FETCH NEXT {TamanhoPagina} ROWS ONLY
            """).ToListAsync(ct);
}
