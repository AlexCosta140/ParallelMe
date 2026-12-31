using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Privacidade;
using ParallelMe.Infrastructure.Data;
using static ParallelMe.Application.Abstractions.Privacidade.StatusPolitica;

namespace ParallelMe.Infrastructure.Repositories.Privacidade;

public sealed class GestaoPoliticas(ParallelMeDbContext db) : IGestaoPoliticas
{
    private const string Permissao = "PRIVACIDADE.GERIR_POLITICAS";
    private const string Entidade = "POLITICA_PRIVACIDADE";
    private const int TamanhoPagina = 30;

    private Task<bool> PermitidoAsync(Guid usuario, CancellationToken ct) => db.Database.SqlQuery<int>($"""
        SELECT Permitido AS [Value] FROM admin.PermissaoAtiva({usuario}, {Permissao})
        """).AnyAsync(ct);

    private IQueryable<PoliticaAdministrativa> Politicas() => db.Database.SqlQueryRaw<PoliticaAdministrativa>("""
        SELECT PoliticaPrivacidadeId, TipoPolitica, Codigo, Versao, Titulo, Conteudo, ConteudoHash,
            URLPublica AS UrlPublica, Obrigatoria, Ativa, DataPublicacao, DataInicioVigencia, DataFimVigencia,
            DataCriacao, VersaoGestao
        FROM privacidade.PoliticasPrivacidade
        """);

    public Task<ResultadoPolitica<IReadOnlyList<ResumoPolitica>>> ListarAsync(Guid operador, string? codigo, int pagina,
        CancellationToken ct) => ConsultarAsync<IReadOnlyList<ResumoPolitica>>(operador, async () =>
    {
        var itens = await Politicas().Where(p => codigo == null || p.Codigo == codigo)
            .OrderByDescending(p => p.DataCriacao).ThenBy(p => p.PoliticaPrivacidadeId)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina)
            .Select(p => new ResumoPolitica(p.PoliticaPrivacidadeId, p.TipoPolitica, p.Codigo, p.Versao,
                p.Titulo, p.Obrigatoria, p.Ativa, p.DataPublicacao, p.VersaoGestao)).ToListAsync(ct);
        return new(Sucesso, itens);
    }, ct);

    public Task<ResultadoPolitica<PoliticaAdministrativa>> ObterAsync(Guid operador, Guid id, CancellationToken ct)
        => ConsultarAsync<PoliticaAdministrativa>(operador, async () =>
        {
            var item = await Politicas().SingleOrDefaultAsync(p => p.PoliticaPrivacidadeId == id, ct);
            return item is null ? new(NaoEncontrado) : new(Sucesso, item);
        }, ct);

    public Task<ResultadoPolitica<IReadOnlyList<EventoPolitica>>> HistoricoAsync(Guid operador, Guid id, int pagina, CancellationToken ct)
        => ConsultarAsync<IReadOnlyList<EventoPolitica>>(operador, async () =>
        {
            if (!await Politicas().AnyAsync(p => p.PoliticaPrivacidadeId == id, ct))
                return new(NaoEncontrado);
            var itens = await db.Database.SqlQuery<EventoPolitica>($"""
                SELECT AuditoriaAdministrativaId, Acao, AdministradorUsuarioId, DadosAnteriores, DadosNovos, DataEvento
                FROM admin.AuditoriaAdministrativa WHERE Modulo = 'PRIVACIDADE'
                    AND Entidade = {Entidade} AND EntidadeId = {id.ToString("D")}
                ORDER BY AuditoriaAdministrativaId DESC OFFSET {(pagina - 1) * TamanhoPagina} ROWS
                    FETCH NEXT {TamanhoPagina} ROWS ONLY
                """).ToListAsync(ct);
            return new(Sucesso, itens);
        }, ct);

    public Task<ResultadoPolitica<PoliticaAdministrativa>> CriarAsync(Guid operador, CriarPolitica dados, CancellationToken ct)
        => GravarAsync(operador, async () =>
        {
            var codigo = dados.Codigo.ToUpperInvariant();
            var versao = dados.Versao.Trim();
            var texto = Normalizar(dados.Texto);
            if (versao.Length == 0 || texto is null)
                return new(Invalido);
            if (await Politicas().AnyAsync(p => p.Codigo == codigo &&
                (p.Versao == versao || p.TipoPolitica != dados.TipoPolitica), ct))
                return new(Conflito);

            var id = Guid.NewGuid();
            var hash = HashTexto(texto.Conteudo);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT privacidade.PoliticasPrivacidade (PoliticaPrivacidadeId, TipoPolitica, Codigo, Versao,
                    Titulo, Conteudo, ConteudoHash, URLPublica, Obrigatoria, CriadoPorUsuarioId)
                VALUES ({id}, {dados.TipoPolitica}, {codigo}, {versao}, {texto.Titulo}, {texto.Conteudo},
                    {hash}, {texto.UrlPublica}, {texto.Obrigatoria}, {operador})
                """, ct);
            return await ConcluirAsync(operador, id, "CRIAR_POLITICA", null, ct);
        }, ct);

    public Task<ResultadoPolitica<PoliticaAdministrativa>> EditarAsync(Guid operador, Guid id, EditarPolitica dados, CancellationToken ct)
        => AlterarAsync(operador, id, dados.VersaoGestao, async atual =>
        {
            if (atual.Ativa || atual.DataPublicacao.HasValue || await PossuiRespostasAsync(id, ct))
                return new(Conflito);
            var texto = Normalizar(dados.Texto);
            if (texto is null)
                return new(Invalido);
            if (atual.Titulo == texto.Titulo && atual.Conteudo == texto.Conteudo &&
                atual.UrlPublica == texto.UrlPublica && atual.Obrigatoria == texto.Obrigatoria)
                return new(Sucesso, atual);

            var hash = HashTexto(texto.Conteudo);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE privacidade.PoliticasPrivacidade SET Titulo = {texto.Titulo}, Conteudo = {texto.Conteudo},
                    ConteudoHash = {hash}, URLPublica = {texto.UrlPublica}, Obrigatoria = {texto.Obrigatoria}
                WHERE PoliticaPrivacidadeId = {id}
                """, ct);
            return await ConcluirAsync(operador, id, "EDITAR_POLITICA", atual, ct);
        }, ct);

    public Task<ResultadoPolitica<PoliticaAdministrativa>> PublicarAsync(Guid operador, Guid id, byte[] versao, CancellationToken ct)
        => AlterarAsync(operador, id, versao, async atual =>
        {
            if (atual.Ativa && atual.DataPublicacao.HasValue)
                return new(Sucesso, atual);
            if (atual.Ativa || atual.DataPublicacao.HasValue || await PossuiRespostasAsync(id, ct))
                return new(Conflito);
            if (Normalizar(new(atual.Titulo, atual.Conteudo, atual.UrlPublica, atual.Obrigatoria)) is null)
                return new(Invalido);

            var tipoUnico = atual.TipoPolitica is "TERMOS_USO" or "PRIVACIDADE";
            var anteriores = await Politicas().Where(p => p.PoliticaPrivacidadeId != id && p.Ativa &&
                (p.Codigo == atual.Codigo || (tipoUnico && atual.Obrigatoria && p.Obrigatoria &&
                    p.TipoPolitica == atual.TipoPolitica))).ToListAsync(ct);
            if (anteriores.Any(p => p.Obrigatoria && !atual.Obrigatoria))
                return new(Conflito);

            foreach (var anterior in anteriores)
                await RetirarVersaoAsync(operador, anterior, "SUBSTITUIR_POLITICA", ct);

            var hash = HashTexto(atual.Conteudo);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DECLARE @agora datetime2(3) = SYSUTCDATETIME();
                UPDATE privacidade.PoliticasPrivacidade SET Ativa = 1, DataPublicacao = @agora,
                    DataInicioVigencia = @agora, DataFimVigencia = NULL, ConteudoHash = {hash}
                WHERE PoliticaPrivacidadeId = {id}
                """, ct);
            return await ConcluirAsync(operador, id, "PUBLICAR_POLITICA", atual, ct);
        }, ct);

    public Task<ResultadoPolitica<PoliticaAdministrativa>> RetirarAsync(Guid operador, Guid id, byte[] versao, CancellationToken ct)
        => AlterarAsync(operador, id, versao, async atual =>
        {
            if (atual.DataPublicacao is null || atual.Obrigatoria)
                return new(Conflito);
            return atual.Ativa
                ? await RetirarVersaoAsync(operador, atual, "RETIRAR_POLITICA", ct)
                : new(Sucesso, atual);
        }, ct);

    private async Task<ResultadoPolitica<PoliticaAdministrativa>> RetirarVersaoAsync(Guid operador,
        PoliticaAdministrativa anterior, string acao, CancellationToken ct)
    {
        var id = anterior.PoliticaPrivacidadeId;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @agora datetime2(3) = SYSUTCDATETIME();
            UPDATE privacidade.PoliticasPrivacidade SET Ativa = 0,
                DataFimVigencia = CASE WHEN (DataInicioVigencia IS NULL OR DataInicioVigencia < @agora)
                    AND (DataFimVigencia IS NULL OR DataFimVigencia > @agora) THEN @agora ELSE DataFimVigencia END
            WHERE PoliticaPrivacidadeId = {id}
            """, ct);
        return await ConcluirAsync(operador, id, acao, anterior, ct);
    }

    private Task<bool> PossuiRespostasAsync(Guid id, CancellationToken ct)
        => db.AceitesPoliticas.AnyAsync(a => a.PoliticaPrivacidadeId == id, ct);

    private Task<ResultadoPolitica<PoliticaAdministrativa>> AlterarAsync(Guid operador, Guid id, byte[] versao,
        Func<PoliticaAdministrativa, Task<ResultadoPolitica<PoliticaAdministrativa>>> alterar, CancellationToken ct)
        => GravarAsync(operador, async () =>
        {
            var atual = await Politicas().SingleOrDefaultAsync(p => p.PoliticaPrivacidadeId == id, ct);
            if (atual is null)
                return new(NaoEncontrado);
            return atual.VersaoGestao.AsSpan().SequenceEqual(versao)
                ? await alterar(atual)
                : new(Conflito);
        }, ct);

    private async Task<ResultadoPolitica<T>> ConsultarAsync<T>(Guid operador, Func<Task<ResultadoPolitica<T>>> consultar,
        CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        if (!await PermitidoAsync(operador, ct))
            return new(Proibido);
        var resultado = await consultar();
        await tx.CommitAsync(ct);
        return resultado;
    }

    private async Task<ResultadoPolitica<PoliticaAdministrativa>> GravarAsync(Guid operador,
        Func<Task<ResultadoPolitica<PoliticaAdministrativa>>> gravar, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (!await PermitidoAsync(operador, ct))
            return new(Proibido);
        try
        {
            await db.Database.ExecuteSqlRawAsync("""
                DECLARE @resultado int;
                EXEC @resultado = sys.sp_getapplock @Resource = N'ParallelMe.GestaoPoliticas',
                    @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 5000;
                IF @resultado < 0 THROW 51106, N'Gestão de políticas ocupada.', 1;
                """, ct);
            var resultado = await gravar();
            if (resultado.Status == Sucesso)
                await tx.CommitAsync(ct);
            return resultado;
        }
        catch (SqlException ex) when (ex.Number is 1205 or 2601 or 2627 or 51106)
        {
            return new(Conflito);
        }
    }

    private async Task<ResultadoPolitica<PoliticaAdministrativa>> ConcluirAsync(Guid operador, Guid id, string acao,
        PoliticaAdministrativa? anterior, CancellationToken ct)
    {
        var atual = await Politicas().SingleAsync(p => p.PoliticaPrivacidadeId == id, ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT admin.AuditoriaAdministrativa
                (AdministradorUsuarioId, Acao, Modulo, Entidade, EntidadeId, DadosAnteriores, DadosNovos)
            VALUES ({operador}, {acao}, 'PRIVACIDADE', {Entidade}, {id.ToString("D")}, {Metadados(anterior)}, {Metadados(atual)})
            """, ct);
        return new(Sucesso, atual);
    }

    private static string? Metadados(PoliticaAdministrativa? p) => p is null ? null :
        JsonSerializer.Serialize(new
        {
            p.Codigo, p.Versao, p.Titulo, p.ConteudoHash, p.UrlPublica, p.Obrigatoria, p.Ativa,
            p.DataPublicacao, p.DataInicioVigencia, p.DataFimVigencia
        }, JsonSerializerOptions.Web);

    private static TextoPolitica? Normalizar(TextoPolitica texto)
    {
        var titulo = texto.Titulo.Trim();
        var url = string.IsNullOrWhiteSpace(texto.UrlPublica) ? null : texto.UrlPublica.Trim();
        if (titulo.Length == 0 || string.IsNullOrWhiteSpace(texto.Conteudo) || !texto.Obrigatoria.HasValue ||
            (url is not null && (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
                string.IsNullOrEmpty(uri.Host) || uri.UserInfo.Length > 0)))
            return null;
        return texto with { Titulo = titulo, UrlPublica = url };
    }

    internal static byte[] HashTexto(string conteudo) => SHA256.HashData(Encoding.UTF8.GetBytes(conteudo));
}
