using System.Data;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Vidas;
using ParallelMe.Application.DTOs.Vidas;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Armazenamento;

namespace ParallelMe.Infrastructure.Repositories.Vidas;

public sealed partial class HistoriaRepository(ParallelMeDbContext db, IObjetosPrivados? objetos = null) : IHistoriaRepository, IMidiaHistoria, IArquivosVida, ICapaVida
{
    private const byte Compartilhada = 1;
    private const byte Privada = 2;
    private const byte Ativa = 1;
    private const int TamanhoPagina = 20;
    private SegurancaVida Seguranca => new(db);

    private static readonly Expression<Func<Historia, HistoriaResponse>> Projetar = h =>
        new(h.HistoriaId, h.CategoriaHistoriaId, h.CriadoPorUsuarioId, h.Titulo, h.Conteudo,
            h.DataAcontecimento, h.Visibilidade, h.Classificacao, h.DataCriacao, h.DataAlteracao,
            h.VersaoRegistro);

    private IQueryable<Historia> Visiveis(Guid usuario, Guid vida)
    {
        var vidasAcessiveis = Seguranca.VidasAcessiveis(usuario, vida);
        return db.Set<Historia>().AsNoTracking().Where(h => h.VidaId == vida && h.StatusHistoria == Ativa &&
            vidasAcessiveis.Any() &&
            (h.Visibilidade == Compartilhada || h.CriadoPorUsuarioId == usuario));
    }

    public async Task<IReadOnlyList<HistoriaResponse>?> ListarAsync(Guid usuario, Guid vida,
        HistoriasFiltro filtro, int pagina, CancellationToken ct)
    {
        if (!await Seguranca.VidasAcessiveis(usuario, vida).AnyAsync(ct))
            return null;

        var consulta = Visiveis(usuario, vida);
        if (filtro.Busca is { Length: > 0 } busca)
            consulta = consulta.Where(h => h.Titulo.Contains(busca) || h.Conteudo.Contains(busca));
        if (filtro.Categoria is Guid categoria)
            consulta = consulta.Where(h => h.CategoriaHistoriaId == categoria);
        if (filtro.De is DateOnly de)
            consulta = consulta.Where(h => h.DataAcontecimento >= de);
        if (filtro.Ate is DateOnly ate)
            consulta = consulta.Where(h => h.DataAcontecimento <= ate);

        return await consulta.OrderByDescending(h => h.DataCriacao).ThenBy(h => h.HistoriaId)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).Select(Projetar).ToListAsync(ct);
    }

    public Task<HistoriaResponse?> ObterAsync(Guid usuario, Guid vida, Guid historia, CancellationToken ct) =>
        Visiveis(usuario, vida).Where(h => h.HistoriaId == historia).Select(Projetar).SingleOrDefaultAsync(ct);

    public async Task<IReadOnlyList<HistoriaVersaoResponse>?> HistoricoAsync(
        Guid usuario, Guid vida, Guid historia, int pagina, CancellationToken ct)
    {
        var visiveis = Visiveis(usuario, vida).Where(h => h.HistoriaId == historia);
        if (!await visiveis.AnyAsync(ct))
            return null;

        return await Versoes(usuario, vida, historia).OrderByDescending(v => v.Versao)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);
    }

    public Task<HistoriaVersaoResponse?> ObterVersaoAsync(Guid usuario, Guid vida, Guid historia, int versao, CancellationToken ct) =>
        Versoes(usuario, vida, historia).SingleOrDefaultAsync(v => v.Versao == versao, ct);

    private IQueryable<HistoriaVersaoResponse> Versoes(Guid usuario, Guid vida, Guid historia)
    {
        var visiveis = Visiveis(usuario, vida).Where(h => h.HistoriaId == historia);
        return db.Database.SqlQuery<HistoriaVersaoResponse>($"""
            SELECT Versao, Titulo, Conteudo, CategoriaHistoriaId, DataAcontecimento,
                   Visibilidade, Classificacao, AlteradoPorUsuarioId, DataRegistro
            FROM vidas.HistoriasHistorico
            WHERE HistoriaId = {historia}
            """)
            .Where(v => visiveis.Any(h => v.Visibilidade == Compartilhada || h.CriadoPorUsuarioId == usuario));
    }

    public async Task<(ResultadoGravacaoHistoria Resultado, Guid Id)> GravarAsync(
        Guid usuario, Guid vida, Guid? historia, HistoriaRequest dados, CancellationToken ct)
    {
        Seguranca.ValidarTransacao();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (!await Seguranca.BloquearUsuario(usuario, ct) ||
            (await Seguranca.BloquearVida(vida, ct))?.StatusVida != StatusVidaEnum.Ativa)
            return (ResultadoGravacaoHistoria.NaoEncontrada, Guid.Empty);

        var participante = await Seguranca.Participantes(usuario, vida).SingleOrDefaultAsync(ct);
        if (participante is null)
            return (ResultadoGravacaoHistoria.NaoEncontrada, Guid.Empty);

        var registro = historia.HasValue
            ? await db.Set<Historia>().AsNoTracking().SingleOrDefaultAsync(h => h.HistoriaId == historia &&
                h.VidaId == vida && h.StatusHistoria == Ativa &&
                (h.Visibilidade == Compartilhada || h.CriadoPorUsuarioId == usuario), ct)
            : null;

        if (historia.HasValue && registro is null)
            return (ResultadoGravacaoHistoria.NaoEncontrada, Guid.Empty);

        var visibilidade = dados.Privada ? Privada : Compartilhada;
        if (participante.Papel == PapelParticipanteVidaEnum.Leitor ||
            (registro is not null && registro.CriadoPorUsuarioId != usuario && registro.Visibilidade != visibilidade))
            return (ResultadoGravacaoHistoria.Proibida, Guid.Empty);

        if (registro is not null && (dados.VersaoRegistro is null ||
            !registro.VersaoRegistro.AsSpan().SequenceEqual(dados.VersaoRegistro)))
            return (ResultadoGravacaoHistoria.Conflito, Guid.Empty);

        if (dados.CategoriaHistoriaId is Guid categoria &&
            !await db.Database.SqlQuery<int>($"""
                SELECT 1 AS [Value] FROM vidas.CategoriasHistoria
                WHERE CategoriaHistoriaId = {categoria} AND (Ativa = 1 OR {registro?.CategoriaHistoriaId} = {categoria})
                  AND ((CategoriaSistema = 1 AND VidaId IS NULL) OR
                       (CategoriaSistema = 0 AND VidaId = {vida}))
                """).AnyAsync(ct))
            return (ResultadoGravacaoHistoria.CategoriaInvalida, Guid.Empty);

        var agora = DateTime.UtcNow;
        if (registro is null)
        {
            registro = new Historia
            {
                HistoriaId = Guid.NewGuid(),
                VidaId = vida,
                CriadoPorUsuarioId = usuario,
                DataCriacao = agora
            };
            db.Add(registro);
        }
        else
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO vidas.HistoriasHistorico
                  (HistoriaId, Versao, Titulo, Conteudo, CategoriaHistoriaId, DataAcontecimento,
                   Visibilidade, Classificacao, AlteradoPorUsuarioId, DataRegistro)
                SELECT h.HistoriaId, COALESCE((SELECT MAX(v.Versao) FROM vidas.HistoriasHistorico v
                       WHERE v.HistoriaId = h.HistoriaId), 0) + 1, h.Titulo, h.Conteudo, h.CategoriaHistoriaId,
                       h.DataAcontecimento, h.Visibilidade, h.Classificacao, {usuario}, {agora}
                FROM vidas.Historias h
                WHERE h.HistoriaId = {registro.HistoriaId}
                """, ct);
            db.Attach(registro);
            registro.AlteradoPorUsuarioId = usuario;
            registro.DataAlteracao = agora;
        }

        registro.Titulo = dados.Titulo.Trim();
        registro.Conteudo = dados.Conteudo.Trim();
        registro.Visibilidade = visibilidade;
        registro.CategoriaHistoriaId = dados.CategoriaHistoriaId;
        registro.DataAcontecimento = dados.DataAcontecimento;
        registro.Classificacao = dados.Classificacao;

        try
        {
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return (ResultadoGravacaoHistoria.Conflito, Guid.Empty);
        }
        finally
        {
            db.Entry(registro).State = EntityState.Detached;
        }

        return (ResultadoGravacaoHistoria.Sucesso, registro.HistoriaId);
    }
}
