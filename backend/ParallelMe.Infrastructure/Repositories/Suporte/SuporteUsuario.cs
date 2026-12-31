using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Suporte;
using ParallelMe.Application.DTOs.Suporte;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Suporte;

public sealed class SuporteUsuario(ParallelMeDbContext db) : ISuporteUsuario
{
    private const int TamanhoPagina = 30;

    public async Task<IReadOnlyList<CategoriaSuporte>> CategoriasAsync(CancellationToken ct) =>
        await db.Database.SqlQueryRaw<CategoriaSuporte>("""
            SELECT CategoriaSuporteId, Codigo, Nome, Descricao FROM suporte.Categorias
            WHERE Ativa = 1 ORDER BY OrdemExibicao, CategoriaSuporteId
            """).ToListAsync(ct);

    public async Task<IReadOnlyList<ArtigoResumo>> ArtigosAsync(short? categoria, int pagina, CancellationToken ct) =>
        await db.Database.SqlQuery<ArtigoResumo>($"""
            SELECT a.Slug, a.TipoConteudo, a.Titulo, a.Resumo FROM suporte.Artigos a
            LEFT JOIN suporte.Categorias c ON c.CategoriaSuporteId = a.CategoriaSuporteId
            WHERE a.StatusPublicacao = 'PUBLICADO' AND a.DataPublicacao <= CONVERT(datetime2(3), SYSUTCDATETIME())
                AND (a.CategoriaSuporteId IS NULL OR c.Ativa = 1)
                AND ({categoria} IS NULL OR a.CategoriaSuporteId = {categoria})
            ORDER BY a.OrdemExibicao, a.Slug OFFSET {(pagina - 1) * TamanhoPagina} ROWS
                FETCH NEXT {TamanhoPagina} ROWS ONLY
            """).ToListAsync(ct);

    public Task<ArtigoPublicado?> ObterArtigoAsync(string slug, CancellationToken ct) =>
        db.Database.SqlQuery<ArtigoPublicado>($"""
            SELECT a.Slug, a.TipoConteudo, a.Titulo, a.Resumo, a.Conteudo FROM suporte.Artigos a
            LEFT JOIN suporte.Categorias c ON c.CategoriaSuporteId = a.CategoriaSuporteId
            WHERE a.Slug = {slug} AND a.StatusPublicacao = 'PUBLICADO'
                AND a.DataPublicacao <= CONVERT(datetime2(3), SYSUTCDATETIME())
                AND (a.CategoriaSuporteId IS NULL OR c.Ativa = 1)
            """).SingleOrDefaultAsync(ct);

    public async Task<IReadOnlyList<ChamadoResumo>> ListarAsync(Guid usuario, int pagina, CancellationToken ct) =>
        await db.Database.SqlQuery<ChamadoResumo>($"""
            SELECT c.ChamadoId, c.NumeroProtocolo, s.Codigo AS Status, c.Assunto, c.DataAtualizacao
            FROM suporte.Chamados c JOIN suporte.StatusChamado s ON s.StatusChamadoId = c.StatusChamadoId
            WHERE c.UsuarioSolicitanteId = {usuario}
            """).OrderByDescending(c => c.DataAtualizacao).ThenByDescending(c => c.NumeroProtocolo)
        .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);

    public Task<ChamadoDetalhe?> ObterAsync(Guid usuario, Guid chamado, CancellationToken ct) =>
        db.Database.SqlQuery<ChamadoDetalhe>($"""
            SELECT c.ChamadoId, c.NumeroProtocolo, s.Codigo AS Status, c.Assunto,
                   c.DescricaoInicial, c.CategoriaSuporteId, c.DataCriacao, c.DataAtualizacao
            FROM suporte.Chamados c JOIN suporte.StatusChamado s ON s.StatusChamadoId = c.StatusChamadoId
            WHERE c.UsuarioSolicitanteId = {usuario} AND c.ChamadoId = {chamado}
            """).SingleOrDefaultAsync(ct);

    public async Task<Guid?> AbrirAsync(Guid usuario, AbrirChamadoRequest dados, CancellationToken ct)
    {
        var chamado = Guid.NewGuid();
        var agora = DateTime.UtcNow;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var inseridos = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT suporte.Chamados (ChamadoId, UsuarioSolicitanteId, CategoriaSuporteId, StatusChamadoId,
                Assunto, DescricaoInicial, DataCriacao, DataAtualizacao)
            SELECT {chamado}, {usuario}, c.CategoriaSuporteId, s.StatusChamadoId,
                {dados.Assunto.Trim()}, {dados.Descricao.Trim()}, {agora}, {agora}
            FROM suporte.Categorias c CROSS JOIN suporte.StatusChamado s
            WHERE c.CategoriaSuporteId = {dados.CategoriaSuporteId} AND c.Ativa = 1
                AND s.Codigo = 'ABERTO' AND s.Ativo = 1;
            """, ct);
        if (inseridos != 1)
            return null;

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT suporte.HistoricoChamado (ChamadoId, UsuarioResponsavelId, TipoEvento, StatusNovoId, DataEvento)
            SELECT ChamadoId, {usuario}, 'CRIACAO', StatusChamadoId, {agora}
            FROM suporte.Chamados WHERE ChamadoId = {chamado};
            """, ct);
        await tx.CommitAsync(ct);
        return chamado;
    }

    public async Task<IReadOnlyList<MensagemChamado>?> MensagensAsync(Guid usuario, Guid chamado,
        int pagina, CancellationToken ct)
    {
        if (await ObterAsync(usuario, chamado, ct) is null)
            return null;

        return await db.Database.SqlQuery<MensagemChamado>($"""
            SELECT m.MensagemChamadoId, m.TipoAutor, m.Mensagem, m.DataCriacao
            FROM suporte.MensagensChamado m JOIN suporte.Chamados c ON c.ChamadoId = m.ChamadoId
            WHERE c.ChamadoId = {chamado} AND c.UsuarioSolicitanteId = {usuario} AND m.NotaInterna = 0
            """).OrderBy(m => m.DataCriacao).ThenBy(m => m.MensagemChamadoId)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<EventoChamado>?> HistoricoAsync(Guid usuario, Guid chamado,
        int pagina, CancellationToken ct)
    {
        if (await ObterAsync(usuario, chamado, ct) is null)
            return null;

        // Eventos internos de resposta, atribuição e prioridade não fazem parte do histórico do solicitante.
        return await db.Database.SqlQuery<EventoChamado>($"""
            SELECT h.TipoEvento, anterior.Codigo AS StatusAnterior, atual.Codigo AS StatusNovo, h.DataEvento
            FROM suporte.HistoricoChamado h
            JOIN suporte.Chamados c ON c.ChamadoId = h.ChamadoId
            LEFT JOIN suporte.StatusChamado anterior ON anterior.StatusChamadoId = h.StatusAnteriorId
            LEFT JOIN suporte.StatusChamado atual ON atual.StatusChamadoId = h.StatusNovoId
            WHERE c.ChamadoId = {chamado} AND c.UsuarioSolicitanteId = {usuario}
                AND h.TipoEvento IN ('CRIACAO','ALTERACAO_STATUS','REABERTURA','ENCERRAMENTO')
            ORDER BY h.HistoricoChamadoId OFFSET {(pagina - 1) * TamanhoPagina} ROWS
                FETCH NEXT {TamanhoPagina} ROWS ONLY
            """).ToListAsync(ct);
    }

    public async Task<ResultadoMensagemChamado> ResponderAsync(Guid usuario, Guid chamado,
        string mensagem, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var estado = await db.Database.SqlQuery<string>($"""
            SELECT s.Codigo AS [Value]
            FROM suporte.Chamados c WITH (UPDLOCK, HOLDLOCK)
            JOIN suporte.StatusChamado s ON s.StatusChamadoId = c.StatusChamadoId
            WHERE c.ChamadoId = {chamado} AND c.UsuarioSolicitanteId = {usuario}
            """).SingleOrDefaultAsync(ct);
        if (estado is null)
            return ResultadoMensagemChamado.NaoEncontrado;
        if (estado is not ("ABERTO" or "EM_ATENDIMENTO" or "AGUARDANDO_USUARIO"))
            return ResultadoMensagemChamado.Finalizado;

        var agora = DateTime.UtcNow;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT suporte.MensagensChamado (ChamadoId, AutorUsuarioId, TipoAutor, Mensagem, DataCriacao)
            VALUES ({chamado}, {usuario}, 'USUARIO', {mensagem.Trim()}, {agora});
            UPDATE suporte.Chamados SET DataAtualizacao = {agora}
            WHERE ChamadoId = {chamado} AND UsuarioSolicitanteId = {usuario};
            INSERT suporte.HistoricoChamado (ChamadoId, UsuarioResponsavelId, TipoEvento, DataEvento)
            VALUES ({chamado}, {usuario}, 'MENSAGEM', {agora});

            IF {estado} = 'AGUARDANDO_USUARIO'
            BEGIN
                DECLARE @atual tinyint = (SELECT StatusChamadoId FROM suporte.StatusChamado
                    WHERE Codigo = 'EM_ATENDIMENTO' AND Ativo = 1);
                IF @atual IS NOT NULL
                BEGIN
                    INSERT suporte.HistoricoChamado
                        (ChamadoId, UsuarioResponsavelId, TipoEvento, StatusAnteriorId, StatusNovoId, DataEvento)
                    SELECT ChamadoId, {usuario}, 'ALTERACAO_STATUS', StatusChamadoId, @atual, {agora}
                    FROM suporte.Chamados WHERE ChamadoId = {chamado} AND UsuarioSolicitanteId = {usuario};

                    UPDATE suporte.Chamados SET StatusChamadoId = @atual
                    WHERE ChamadoId = {chamado} AND UsuarioSolicitanteId = {usuario};
                END;
            END;
            """, ct);
        await tx.CommitAsync(ct);
        return ResultadoMensagemChamado.Sucesso;
    }
}
