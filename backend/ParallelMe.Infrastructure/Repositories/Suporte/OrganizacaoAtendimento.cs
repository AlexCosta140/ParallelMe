using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Suporte;

public sealed record EtiquetaSuporte(Guid EtiquetaId, string Nome, string? Descricao, bool Ativa, byte[] VersaoRegistro);
public sealed record ModeloRespostaSuporte(Guid ModeloId, string Titulo, string Texto, bool Ativo, byte[] VersaoRegistro);
public sealed record ChamadoEtiquetado(Guid ChamadoId, long NumeroProtocolo, string Assunto, DateTime VinculadaEm);
public enum ResultadoOrganizacao { Sucesso, Proibido, Ausente, Conflito }

public sealed class OrganizacaoAtendimento(ParallelMeDbContext db)
{
    private const string Atender = "SUPORTE.ATENDER";
    private const string Gerir = "SUPORTE.GERIR_FILA";

    public Task<bool> PodeConsultarAsync(Guid operador, bool incluirInativos, CancellationToken ct) =>
        PermitidoAsync(operador, incluirInativos ? Gerir : Atender, ct);

    public Task<List<EtiquetaSuporte>> ListarEtiquetasAsync(bool inativas, string? termo, int pagina, CancellationToken ct) =>
        Etiquetas().Where(e => (inativas || e.Ativa) && (termo == null || e.Nome.Contains(termo)))
            .OrderBy(e => e.Nome).ThenBy(e => e.EtiquetaId).Skip((pagina - 1) * 30).Take(30).ToListAsync(ct);

    public Task<EtiquetaSuporte?> ObterEtiquetaAsync(Guid id, bool inativa, CancellationToken ct) =>
        Etiquetas().SingleOrDefaultAsync(e => e.EtiquetaId == id && (inativa || e.Ativa), ct);

    public Task<List<ModeloRespostaSuporte>> ListarModelosAsync(bool inativos, string? termo, int pagina, CancellationToken ct) =>
        Modelos().Where(m => (inativos || m.Ativo) && (termo == null || m.Titulo.Contains(termo)))
            .OrderBy(m => m.Titulo).ThenBy(m => m.ModeloId).Skip((pagina - 1) * 30).Take(30).ToListAsync(ct);

    public Task<ModeloRespostaSuporte?> ObterModeloAsync(Guid id, bool inativo, CancellationToken ct) =>
        Modelos().SingleOrDefaultAsync(m => m.ModeloId == id && (inativo || m.Ativo), ct);

    public Task<bool> ExisteChamadoAsync(Guid id, CancellationToken ct) => db.Database.SqlQuery<int>($"""
        SELECT 1 AS [Value] FROM suporte.Chamados WHERE ChamadoId = {id}
        """).AnyAsync(ct);

    public Task<List<EtiquetaSuporte>> EtiquetasChamadoAsync(Guid chamado, int pagina, CancellationToken ct) =>
        db.Database.SqlQuery<EtiquetaSuporte>($"""
            SELECT e.EtiquetaId, e.Nome, e.Descricao, e.Ativa, e.VersaoRegistro
            FROM suporte.Etiquetas e JOIN suporte.EtiquetasChamado v ON e.EtiquetaId = v.EtiquetaId
            WHERE v.ChamadoId = {chamado}
            """).OrderBy(e => e.Nome).ThenBy(e => e.EtiquetaId)
        .Skip((pagina - 1) * 30).Take(30).ToListAsync(ct);

    public Task<List<ChamadoEtiquetado>> ChamadosEtiquetaAsync(Guid etiqueta, int pagina, CancellationToken ct) =>
        db.Database.SqlQuery<ChamadoEtiquetado>($"""
            SELECT c.ChamadoId, c.NumeroProtocolo, c.Assunto, v.VinculadaEm
            FROM suporte.Chamados c JOIN suporte.EtiquetasChamado v ON c.ChamadoId = v.ChamadoId
            WHERE v.EtiquetaId = {etiqueta}
            """).OrderByDescending(c => c.VinculadaEm).ThenBy(c => c.ChamadoId)
        .Skip((pagina - 1) * 30).Take(30).ToListAsync(ct);

    public Task<ResultadoOrganizacao> SalvarEtiquetaAsync(Guid operador, Guid id, string nome, string? descricao,
        bool ativa, byte[]? versao, CancellationToken ct) =>
        GravarAsync(operador, Gerir, id, versao is null ? "CRIAR_ETIQUETA_SUPORTE" : "EDITAR_ETIQUETA_SUPORTE", async () =>
        {
            var anterior = await ObterEtiquetaAsync(id, true, ct);
            if (versao is not null && anterior is null)
                return ResultadoOrganizacao.Ausente;
            if (versao is null && anterior is not null)
                return ResultadoOrganizacao.Conflito;

            var linhas = versao is null
                ? await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT suporte.Etiquetas (EtiquetaId, Nome, Descricao) VALUES ({id}, {nome}, {descricao});
                    """, ct)
                : await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE suporte.Etiquetas SET Nome = {nome}, Descricao = {descricao}, Ativa = {ativa}
                    WHERE EtiquetaId = {id} AND VersaoRegistro = {versao};
                    """, ct);
            return linhas == 1 ? ResultadoOrganizacao.Sucesso : ResultadoOrganizacao.Conflito;
        }, new { nome, ativa }, ct);

    public Task<ResultadoOrganizacao> SalvarModeloAsync(Guid operador, Guid id, string titulo, string texto,
        bool ativo, byte[]? versao, CancellationToken ct) =>
        GravarAsync(operador, Gerir, id, versao is null ? "CRIAR_MODELO_SUPORTE" : "EDITAR_MODELO_SUPORTE", async () =>
        {
            var anterior = await ObterModeloAsync(id, true, ct);
            if (versao is not null && anterior is null)
                return ResultadoOrganizacao.Ausente;
            if (versao is null && anterior is not null)
                return ResultadoOrganizacao.Conflito;

            var linhas = versao is null
                ? await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT suporte.ModelosResposta (ModeloId, Titulo, Texto) VALUES ({id}, {titulo}, {texto});
                    """, ct)
                : await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE suporte.ModelosResposta SET Titulo = {titulo}, Texto = {texto}, Ativo = {ativo}
                    WHERE ModeloId = {id} AND VersaoRegistro = {versao};
                    """, ct);
            return linhas == 1 ? ResultadoOrganizacao.Sucesso : ResultadoOrganizacao.Conflito;
        }, new { titulo, ativo }, ct);

    public Task<ResultadoOrganizacao> VincularAsync(Guid operador, Guid chamado, Guid etiqueta, bool vincular,
        CancellationToken ct) =>
        GravarAsync(operador, Atender, chamado, vincular ? "VINCULAR_ETIQUETA_SUPORTE" : "REMOVER_ETIQUETA_SUPORTE", async () =>
        {
            if (!await ExisteChamadoAsync(chamado, ct) || await ObterEtiquetaAsync(etiqueta, !vincular, ct) is null)
                return ResultadoOrganizacao.Ausente;

            if (vincular)
            {
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    IF NOT EXISTS (SELECT 1 FROM suporte.EtiquetasChamado WITH (UPDLOCK,HOLDLOCK)
                        WHERE ChamadoId = {chamado} AND EtiquetaId = {etiqueta})
                        INSERT suporte.EtiquetasChamado (ChamadoId, EtiquetaId) VALUES ({chamado}, {etiqueta});
                    """, ct);
            }
            else
            {
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    DELETE suporte.EtiquetasChamado WHERE ChamadoId = {chamado} AND EtiquetaId = {etiqueta};
                    """, ct);
            }
            return ResultadoOrganizacao.Sucesso;
        }, new { etiqueta }, ct);

    private async Task<ResultadoOrganizacao> GravarAsync(Guid operador, string permissao, Guid id, string acao,
        Func<Task<ResultadoOrganizacao>> gravar, object dados, CancellationToken ct)
    {
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
            if (!await PermitidoAsync(operador, permissao, ct))
                return ResultadoOrganizacao.Proibido;
            var resultado = await gravar();
            if (resultado != ResultadoOrganizacao.Sucesso)
                return resultado;

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT admin.AuditoriaAdministrativa (AdministradorUsuarioId, Acao, Modulo, Entidade, EntidadeId, DadosNovos)
                VALUES ({operador}, {acao}, 'SUPORTE', 'ORGANIZACAO_SUPORTE', {id.ToString("D")}, {JsonSerializer.Serialize(dados)});
                """, ct);
            await tx.CommitAsync(ct);
            return ResultadoOrganizacao.Sucesso;
        }
        catch (Microsoft.Data.SqlClient.SqlException ex) when (ex.Number is 2601 or 2627 or 1205)
        {
            return ResultadoOrganizacao.Conflito;
        }
    }

    private Task<bool> PermitidoAsync(Guid operador, string permissao, CancellationToken ct) =>
        db.Database.SqlQuery<int>($"SELECT Permitido AS [Value] FROM admin.PermissaoAtiva({operador}, {permissao})").AnyAsync(ct);

    private IQueryable<EtiquetaSuporte> Etiquetas() => db.Database.SqlQueryRaw<EtiquetaSuporte>("""
        SELECT EtiquetaId, Nome, Descricao, Ativa, VersaoRegistro FROM suporte.Etiquetas
        """);

    private IQueryable<ModeloRespostaSuporte> Modelos() => db.Database.SqlQueryRaw<ModeloRespostaSuporte>("""
        SELECT ModeloId, Titulo, Texto, Ativo, VersaoRegistro FROM suporte.ModelosResposta
        """);
}
