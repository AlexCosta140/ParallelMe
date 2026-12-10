using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Suporte;
using ParallelMe.Application.DTOs.Suporte;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Suporte;

public sealed class EditorialSuporte(ParallelMeDbContext db) : IEditorialSuporte
{
    private const string Permissao = "SUPORTE.GERIR_CONTEUDO";
    private const int TamanhoPagina = 30;

    private IQueryable<int> Permitido(Guid operador) => db.Database.SqlQuery<int>($"""
        SELECT Permitido AS [Value] FROM admin.PermissaoAtiva({operador}, {Permissao})
        """);

    public async Task<IReadOnlyList<ArtigoEditorialResumo>?> ListarAsync(Guid operador, string? status, int pagina,
        CancellationToken ct)
    {
        var permitido = Permitido(operador);
        if (!await permitido.AnyAsync(ct))
            return null;

        return await db.Database.SqlQuery<ArtigoEditorialResumo>($"""
            SELECT ArtigoId, Slug, TipoConteudo, Titulo, StatusPublicacao, VersaoAtual, DataCriacao, DataAlteracao
            FROM suporte.Artigos WHERE {status} IS NULL OR StatusPublicacao = {status}
            """).Where(a => permitido.Any()).OrderByDescending(a => a.DataAlteracao ?? a.DataCriacao)
            .ThenBy(a => a.ArtigoId).Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);
    }

    public async Task<(ResultadoEditorial Resultado, ArtigoEditorial? Artigo)> ObterAsync(
        Guid operador, Guid id, CancellationToken ct)
    {
        var permitido = Permitido(operador);
        if (!await permitido.AnyAsync(ct))
            return (ResultadoEditorial.Proibido, null);

        var artigo = await db.Database.SqlQuery<ArtigoEditorial>($"""
            SELECT ArtigoId, Slug, TipoConteudo, Titulo, Resumo, Conteudo, CategoriaSuporteId,
                OrdemExibicao, StatusPublicacao, VersaoAtual, DataCriacao, DataAlteracao, DataPublicacao
            FROM suporte.Artigos WHERE ArtigoId = {id}
            """).Where(a => permitido.Any()).SingleOrDefaultAsync(ct);
        return artigo is null ? (ResultadoEditorial.NaoEncontrado, null) : (ResultadoEditorial.Sucesso, artigo);
    }

    public async Task<(ResultadoEditorial Resultado, IReadOnlyList<RevisaoAjuda> Revisoes)> HistoricoAsync(
        Guid operador, Guid id, int pagina, CancellationToken ct)
    {
        var (resultado, _) = await ObterAsync(operador, id, ct);
        if (resultado != ResultadoEditorial.Sucesso)
            return (resultado, []);

        var permitido = Permitido(operador);
        var revisoes = await db.Database.SqlQuery<RevisaoAjuda>($"""
            SELECT NumeroVersao, TipoConteudo, Titulo, Resumo, Conteudo, CategoriaSuporteId, OrdemExibicao,
                StatusPublicacao, AlteradoPorUsuarioId, MotivoAlteracao, DataRegistro
            FROM suporte.HistoricoArtigos WHERE ArtigoId = {id}
            """).Where(r => permitido.Any()).OrderByDescending(r => r.NumeroVersao)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);
        return (ResultadoEditorial.Sucesso, revisoes);
    }

    public async Task<(ResultadoEditorial Resultado, Guid Id)> CriarAsync(
        Guid operador, CriarArtigoAjudaRequest dados, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (!await Permitido(operador).AnyAsync(ct))
            return (ResultadoEditorial.Proibido, Guid.Empty);
        if (!await CategoriaValidaAsync(dados.CategoriaSuporteId, ct))
            return (ResultadoEditorial.CategoriaInvalida, Guid.Empty);

        if (await db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] FROM suporte.Artigos WITH (UPDLOCK,HOLDLOCK)
            WHERE Slug = CONVERT(varchar(180), {dados.Slug})
            """).AnyAsync(ct))
            return (ResultadoEditorial.Conflito, Guid.Empty);

        var id = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT suporte.Artigos (ArtigoId, CategoriaSuporteId, TipoConteudo, Slug, Titulo, Resumo,
                Conteudo, OrdemExibicao, AutorUsuarioId)
            VALUES ({id}, {dados.CategoriaSuporteId}, {dados.TipoConteudo}, {dados.Slug}, {dados.Titulo.Trim()},
                {Resumo(dados.Resumo)}, {dados.Conteudo.Trim()}, {dados.OrdemExibicao}, {operador});
            """, ct);
        await AuditarAsync(operador, id, "CRIAR_ARTIGO", 1, "RASCUNHO", ct);
        await tx.CommitAsync(ct);
        return (ResultadoEditorial.Sucesso, id);
    }

    public async Task<ResultadoEditorial> EditarAsync(Guid operador, Guid id, EditarArtigoAjudaRequest dados,
        CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var (resultado, atual) = await BloquearAsync(operador, id, dados.VersaoAtual, ct);
        if (atual is null)
            return resultado;
        if (!await CategoriaValidaAsync(dados.CategoriaSuporteId, ct))
            return ResultadoEditorial.CategoriaInvalida;

        var titulo = dados.Titulo.Trim();
        var resumo = Resumo(dados.Resumo);
        var conteudo = dados.Conteudo.Trim();
        if (atual.TipoConteudo == dados.TipoConteudo && atual.Titulo == titulo && atual.Resumo == resumo &&
            atual.Conteudo == conteudo && atual.CategoriaSuporteId == dados.CategoriaSuporteId &&
            atual.OrdemExibicao == dados.OrdemExibicao)
            return ResultadoEditorial.Sucesso;

        await RegistrarRevisaoAsync(id, operador, "CONTEUDO_EDITADO", ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE suporte.Artigos SET CategoriaSuporteId = {dados.CategoriaSuporteId}, TipoConteudo = {dados.TipoConteudo},
                Titulo = {titulo}, Resumo = {resumo}, Conteudo = {conteudo}, OrdemExibicao = {dados.OrdemExibicao},
                VersaoAtual = VersaoAtual + 1, DataAlteracao = SYSUTCDATETIME()
            WHERE ArtigoId = {id};
            """, ct);
        await AuditarAsync(operador, id, "EDITAR_ARTIGO", atual.VersaoAtual + 1, atual.StatusPublicacao, ct);
        await tx.CommitAsync(ct);
        return ResultadoEditorial.Sucesso;
    }

    public async Task<ResultadoEditorial> AlterarPublicacaoAsync(Guid operador, Guid id, PublicacaoAjudaRequest dados,
        CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var (resultado, atual) = await BloquearAsync(operador, id, dados.VersaoAtual, ct);
        if (atual is null)
            return resultado;

        var novo = dados.StatusPublicacao;
        if (novo == atual.StatusPublicacao)
            return ResultadoEditorial.Sucesso;
        if (!TransicaoValida(atual.StatusPublicacao, novo))
            return ResultadoEditorial.TransicaoInvalida;
        if (novo == "PUBLICADO" && !await CategoriaValidaAsync(atual.CategoriaSuporteId, ct))
            return ResultadoEditorial.CategoriaInvalida;

        await RegistrarRevisaoAsync(id, operador, "PUBLICACAO_ALTERADA", ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE suporte.Artigos SET StatusPublicacao = {novo}, VersaoAtual = VersaoAtual + 1,
                DataAlteracao = SYSUTCDATETIME(),
                DataPublicacao = CASE WHEN {novo} = 'PUBLICADO' THEN SYSUTCDATETIME()
                    WHEN {novo} = 'RASCUNHO' THEN NULL ELSE DataPublicacao END,
                PublicadoPorUsuarioId = CASE WHEN {novo} = 'PUBLICADO' THEN {operador}
                    WHEN {novo} = 'RASCUNHO' THEN NULL ELSE PublicadoPorUsuarioId END
            WHERE ArtigoId = {id};
            """, ct);
        await AuditarAsync(operador, id, "ALTERAR_PUBLICACAO_ARTIGO", atual.VersaoAtual + 1, novo, ct);
        await tx.CommitAsync(ct);
        return ResultadoEditorial.Sucesso;
    }

    private async Task<(ResultadoEditorial Resultado, ArtigoEditorial? Artigo)> BloquearAsync(Guid operador, Guid id,
        int versao, CancellationToken ct)
    {
        if (!await Permitido(operador).AnyAsync(ct))
            return (ResultadoEditorial.Proibido, null);

        var artigo = await db.Database.SqlQuery<ArtigoEditorial>($"""
            SELECT ArtigoId, Slug, TipoConteudo, Titulo, Resumo, Conteudo, CategoriaSuporteId,
                OrdemExibicao, StatusPublicacao, VersaoAtual, DataCriacao, DataAlteracao, DataPublicacao
            FROM suporte.Artigos WITH (UPDLOCK,HOLDLOCK) WHERE ArtigoId = {id}
            """).SingleOrDefaultAsync(ct);
        if (artigo is null)
            return (ResultadoEditorial.NaoEncontrado, null);

        return artigo.VersaoAtual == versao
            ? (ResultadoEditorial.Sucesso, artigo) : (ResultadoEditorial.Conflito, null);
    }

    private Task<bool> CategoriaValidaAsync(short? id, CancellationToken ct)
        => id is null ? Task.FromResult(true) : db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] FROM suporte.Categorias WHERE CategoriaSuporteId = {id} AND Ativa = 1
            """).AnyAsync(ct);

    private Task RegistrarRevisaoAsync(Guid id, Guid operador, string motivo, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT suporte.HistoricoArtigos (ArtigoId, NumeroVersao, CategoriaSuporteId, TipoConteudo, Titulo,
                Resumo, Conteudo, OrdemExibicao, StatusPublicacao, AlteradoPorUsuarioId, MotivoAlteracao)
            SELECT ArtigoId, VersaoAtual, CategoriaSuporteId, TipoConteudo, Titulo, Resumo, Conteudo,
                OrdemExibicao, StatusPublicacao, {operador}, {motivo}
            FROM suporte.Artigos WHERE ArtigoId = {id};
            """, ct);

    private Task AuditarAsync(Guid operador, Guid id, string acao, int versao, string status, CancellationToken ct)
    {
        var dados = JsonSerializer.Serialize(new { versao, status });
        return db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT admin.AuditoriaAdministrativa (AdministradorUsuarioId, Acao, Modulo, Entidade, EntidadeId, DadosNovos)
            VALUES ({operador}, {acao}, 'SUPORTE', 'ARTIGO', {id.ToString("D")}, {dados});
            """, ct);
    }

    private static string? Resumo(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    private static bool TransicaoValida(string atual, string novo) => (atual, novo) switch
    {
        ("RASCUNHO", "PUBLICADO" or "ARQUIVADO") => true,
        ("PUBLICADO", "ARQUIVADO") => true,
        ("ARQUIVADO", "RASCUNHO" or "PUBLICADO") => true,
        _ => false
    };
}
