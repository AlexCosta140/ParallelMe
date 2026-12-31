using Microsoft.EntityFrameworkCore;

namespace ParallelMe.Infrastructure.Repositories.Privacidade;

public sealed partial class ExportacoesDadosPessoais
{
    private sealed record MissaoExportada(Guid MissaoId, Guid? AlternativaOrigemId, string Titulo, string AcaoPlanejada,
        DateOnly? Prazo, byte StatusMissao, DateTime DataCriacao, DateTime? DataConclusao);
    private sealed record EtapaExportada(Guid EtapaId, Guid MissaoId, string Titulo, int Ordem, DateOnly? Prazo,
        DateTime CriadaEm, DateTime? ConcluidaEm);
    private sealed record BifurcacaoExportada(Guid BifurcacaoId, Guid VidaId, string Titulo, string Decisao,
        byte Classificacao, DateTime DataCriacao);
    private sealed record AlternativaExportada(Guid AlternativaId, Guid BifurcacaoId, string Titulo, string Consequencia,
        byte Classificacao, DateTime DataCriacao);
    private sealed record ColecaoExportada(Guid ColecaoId, Guid VidaId, string Nome, string? Descricao, DateTime AlteradaEm);
    private sealed record ItemColecaoExportado(Guid ColecaoId, string Tipo, Guid ConteudoId, int Ordem, DateTime AdicionadoEm);

    private Task<List<MissaoExportada>> MissoesAsync(Guid usuario, int pagina, CancellationToken ct) =>
        db.Database.SqlQuery<MissaoExportada>($"""
            SELECT MissaoId, AlternativaOrigemId, Titulo, AcaoPlanejada, Prazo, StatusMissao, DataCriacao, DataConclusao
            FROM usuarios.MissoesReais WHERE UsuarioId = {usuario}
            ORDER BY DataCriacao DESC, MissaoId
            OFFSET {(pagina - 1) * TamanhoPagina} ROWS FETCH NEXT {TamanhoPagina} ROWS ONLY
            """).ToListAsync(ct);

    private Task<List<EtapaExportada>> EtapasMissoesAsync(Guid usuario, int pagina, CancellationToken ct) =>
        db.Database.SqlQuery<EtapaExportada>($"""
            SELECT e.EtapaId, e.MissaoId, e.Titulo, e.Ordem, e.Prazo, e.CriadaEm, e.ConcluidaEm
            FROM usuarios.EtapasMissao e JOIN usuarios.MissoesReais m ON m.MissaoId = e.MissaoId
            WHERE m.UsuarioId = {usuario}
            ORDER BY e.CriadaEm DESC, e.EtapaId
            OFFSET {(pagina - 1) * TamanhoPagina} ROWS FETCH NEXT {TamanhoPagina} ROWS ONLY
            """).ToListAsync(ct);

    private Task<List<BifurcacaoExportada>> BifurcacoesAsync(Guid usuario, int pagina, CancellationToken ct) =>
        db.Database.SqlQuery<BifurcacaoExportada>($"""
            SELECT BifurcacaoId, VidaId, Titulo, Decisao, Classificacao, DataCriacao
            FROM vidas.Bifurcacoes WHERE UsuarioId = {usuario}
            ORDER BY DataCriacao DESC, BifurcacaoId
            OFFSET {(pagina - 1) * TamanhoPagina} ROWS FETCH NEXT {TamanhoPagina} ROWS ONLY
            """).ToListAsync(ct);

    private Task<List<AlternativaExportada>> AlternativasAsync(Guid usuario, int pagina, CancellationToken ct) =>
        db.Database.SqlQuery<AlternativaExportada>($"""
            SELECT AlternativaId, BifurcacaoId, Titulo, Consequencia, Classificacao, DataCriacao
            FROM vidas.AlternativasBifurcacao WHERE UsuarioId = {usuario}
            ORDER BY DataCriacao DESC, AlternativaId
            OFFSET {(pagina - 1) * TamanhoPagina} ROWS FETCH NEXT {TamanhoPagina} ROWS ONLY
            """).ToListAsync(ct);

    private Task<List<ColecaoExportada>> ColecoesAsync(Guid usuario, int pagina, CancellationToken ct) =>
        db.Database.SqlQuery<ColecaoExportada>($"""
            SELECT ColecaoId, VidaId, Nome, Descricao, AlteradaEm
            FROM vidas.ColecoesPrivadas WHERE UsuarioId = {usuario}
            ORDER BY AlteradaEm DESC, ColecaoId
            OFFSET {(pagina - 1) * TamanhoPagina} ROWS FETCH NEXT {TamanhoPagina} ROWS ONLY
            """).ToListAsync(ct);

    private Task<List<ItemColecaoExportado>> ItensColecoesAsync(Guid usuario, int pagina, CancellationToken ct) =>
        db.Database.SqlQuery<ItemColecaoExportado>($"""
            SELECT i.ColecaoId, i.Tipo, i.ConteudoId, i.Ordem, i.AdicionadoEm
            FROM vidas.ItensColecaoPrivada i JOIN vidas.ColecoesPrivadas c ON c.ColecaoId = i.ColecaoId
            JOIN vidas.Vidas v ON v.VidaId = c.VidaId AND v.StatusVida = 1
            JOIN vidas.Participantes p ON p.VidaId = c.VidaId AND p.UsuarioId = c.UsuarioId AND p.StatusParticipacao = 1
            JOIN vidas.ConteudosColecionaveis x ON x.VidaId = c.VidaId AND x.ConteudoId = i.ConteudoId AND x.Tipo = i.Tipo
            WHERE c.UsuarioId = {usuario} AND (x.Visibilidade = 1 OR x.CriadoPorUsuarioId = {usuario})
            ORDER BY i.AdicionadoEm DESC, i.ColecaoId, i.Tipo, i.ConteudoId
            OFFSET {(pagina - 1) * TamanhoPagina} ROWS FETCH NEXT {TamanhoPagina} ROWS ONLY
            """).ToListAsync(ct);
}
