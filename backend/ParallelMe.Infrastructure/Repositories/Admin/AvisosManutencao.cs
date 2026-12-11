using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Admin;

public sealed record AvisoManutencao(Guid AvisoId, string Titulo, string Mensagem, DateTime InicioEm, DateTime FimEm,
    string Estado, DateTime AlteradoEm, byte[] VersaoRegistro);

public sealed record AvisoManutencaoPublico(Guid AvisoId, string Titulo, string Mensagem, DateTimeOffset InicioEm, DateTimeOffset FimEm);
public sealed record ConteudoAviso(string Titulo, string Mensagem, DateTimeOffset InicioEm, DateTimeOffset FimEm);
public enum StatusAviso { Sucesso, Proibido, Ausente, Invalido, Conflito }

public sealed class AvisosManutencao(ParallelMeDbContext db)
{
    private const string Consultar = "SISTEMA.CONSULTAR_MANUTENCOES";
    private const string Gerir = "SISTEMA.GERIR_MANUTENCOES";
    private const string Rascunho = "RASCUNHO";
    private const string Publicado = "PUBLICADO";
    private const string Cancelado = "CANCELADO";
    private const string Entidade = "AVISO_MANUTENCAO";

    public Task<List<AvisoManutencaoPublico>> PublicosAsync(CancellationToken ct)
        => db.Database.SqlQueryRaw<AvisoManutencaoPublico>("""
            SELECT TOP (30) AvisoId, Titulo, Mensagem,
                TODATETIMEOFFSET(InicioEm, '+00:00') AS InicioEm, TODATETIMEOFFSET(FimEm, '+00:00') AS FimEm
            FROM admin.AvisosManutencao WHERE Estado = 'PUBLICADO' AND FimEm > SYSUTCDATETIME()
            ORDER BY InicioEm, AvisoId
            """).ToListAsync(ct);

    public async Task<(StatusAviso Status, List<AvisoManutencao>? Dados)> ListarAsync(Guid operador, string? estado,
        int pagina, CancellationToken ct)
    {
        if (!await PermitidoAsync(operador, Consultar, ct))
            return (StatusAviso.Proibido, null);
        return (StatusAviso.Sucesso, await Avisos().Where(a => estado == null || a.Estado == estado)
            .OrderByDescending(a => a.AlteradoEm).ThenBy(a => a.AvisoId).Skip((pagina - 1) * 30).Take(30).ToListAsync(ct));
    }

    public async Task<(StatusAviso Status, AvisoManutencao? Dados)> ObterAsync(Guid operador, Guid id, CancellationToken ct)
    {
        if (!await PermitidoAsync(operador, Consultar, ct))
            return (StatusAviso.Proibido, null);
        var aviso = await Avisos().SingleOrDefaultAsync(a => a.AvisoId == id, ct);
        return aviso is null ? (StatusAviso.Ausente, null) : (StatusAviso.Sucesso, aviso);
    }

    public async Task<(StatusAviso Status, AvisoManutencao? Dados)> GravarAsync(Guid operador, Guid? id,
        byte[]? versao, ConteudoAviso? conteudo, string? novoEstado, string motivo, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (!await PermitidoAsync(operador, Gerir, ct) || !await PermitidoAsync(operador, Consultar, ct))
            return (StatusAviso.Proibido, null);
        motivo = motivo.Trim();
        if (motivo.Length is < 10 or > 500 || (id.HasValue && versao is not { Length: 8 }))
            return (StatusAviso.Invalido, null);

        AvisoManutencao? anterior = null;
        var avisoId = id ?? Guid.NewGuid();
        if (id.HasValue)
        {
            anterior = await Avisos(bloquear: true).SingleOrDefaultAsync(a => a.AvisoId == avisoId, ct);
            if (anterior is null)
                return (StatusAviso.Ausente, null);
            if (!anterior.VersaoRegistro.AsSpan().SequenceEqual(versao))
                return (StatusAviso.Conflito, null);
        }

        if (conteudo is { } dados)
        {
            var titulo = dados.Titulo.Trim();
            var mensagem = dados.Mensagem.Trim();
            var inicio = dados.InicioEm.UtcDateTime;
            var fim = dados.FimEm.UtcDateTime;
            if (titulo.Length is 0 or > 200 || mensagem.Length is 0 or > 2000 ||
                inicio <= DateTime.UtcNow || fim - inicio < TimeSpan.FromSeconds(1))
                return (StatusAviso.Invalido, null);
            if (anterior is not null && anterior.Estado != Rascunho)
                return (StatusAviso.Conflito, null);
            if (anterior is null)
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT admin.AvisosManutencao (AvisoId, Titulo, Mensagem, InicioEm, FimEm, Estado)
                    VALUES ({avisoId}, {titulo}, {mensagem}, {inicio}, {fim}, 'RASCUNHO')
                    """, ct);
            else
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE admin.AvisosManutencao SET Titulo = {titulo}, Mensagem = {mensagem},
                        InicioEm = {inicio}, FimEm = {fim}, AlteradoEm = SYSUTCDATETIME()
                    WHERE AvisoId = {avisoId}
                    """, ct);
        }
        else
        {
            if (anterior is null || novoEstado is not (Publicado or Cancelado))
                return (StatusAviso.Invalido, null);
            if (anterior.Estado == novoEstado)
                return (StatusAviso.Sucesso, anterior);
            if (anterior.Estado == Cancelado || anterior.FimEm <= DateTime.UtcNow ||
                (novoEstado == Publicado && (anterior.Estado != Rascunho || anterior.InicioEm <= DateTime.UtcNow)))
                return (StatusAviso.Conflito, null);

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE admin.AvisosManutencao SET Estado = {novoEstado}, AlteradoEm = SYSUTCDATETIME()
                WHERE AvisoId = {avisoId}
                """, ct);
            if (novoEstado == Publicado)
                await NotificarAsync(anterior, ct);
            else
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE notificacoes.Notificacoes SET Arquivada = 1, DataExpiracao = DATEADD(second, -1, SYSUTCDATETIME())
                    WHERE EntidadeTipo = {Entidade} AND EntidadeId = {avisoId}
                        AND (DataExpiracao IS NULL OR DataExpiracao > SYSUTCDATETIME())
                    """, ct);
        }

        var atual = await Avisos().SingleAsync(a => a.AvisoId == avisoId, ct);
        var acao = anterior is null ? "CRIAR_AVISO" : novoEstado switch
        {
            Publicado => "PUBLICAR_AVISO",
            Cancelado => "CANCELAR_AVISO",
            _ => "EDITAR_AVISO"
        };
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT admin.AuditoriaAdministrativa (AdministradorUsuarioId, Acao, Modulo, Entidade, EntidadeId,
                Descricao, DadosAnteriores, DadosNovos)
            VALUES ({operador}, {acao}, 'SISTEMA', {Entidade}, {avisoId.ToString("D")}, {motivo},
                {(anterior is null ? null : JsonSerializer.Serialize(anterior))}, {JsonSerializer.Serialize(atual)})
            """, ct);
        await tx.CommitAsync(ct);
        return (StatusAviso.Sucesso, atual);
    }

    private Task<int> NotificarAsync(AvisoManutencao aviso, CancellationToken ct)
        => db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT notificacoes.Notificacoes (UsuarioId, TipoNotificacaoId, Titulo, Mensagem, Prioridade,
                EntidadeTipo, EntidadeId, ChaveIdempotencia, DataExpiracao)
            SELECT u.UsuarioId, t.TipoNotificacaoId, {aviso.Titulo}, {aviso.Mensagem}, t.PrioridadePadrao,
                {Entidade}, {aviso.AvisoId}, {($"manutencao:{aviso.AvisoId:N}")}, {aviso.FimEm}
            FROM usuarios.Usuarios u CROSS JOIN notificacoes.Tipos t
            WHERE u.StatusConta = 2 AND u.EmailConfirmado = 1 AND t.Codigo = 'MANUTENCAO_SISTEMA' AND t.Ativo = 1
            """, ct);

    private IQueryable<AvisoManutencao> Avisos(bool bloquear = false)
        => db.Database.SqlQueryRaw<AvisoManutencao>(bloquear
            ? "SELECT * FROM admin.AvisosManutencao WITH (UPDLOCK,HOLDLOCK)"
            : "SELECT * FROM admin.AvisosManutencao");

    private Task<bool> PermitidoAsync(Guid operador, string permissao, CancellationToken ct)
        => db.Database.SqlQuery<int>($"SELECT Permitido AS [Value] FROM admin.PermissaoAtiva({operador}, {permissao})").AnyAsync(ct);
}
