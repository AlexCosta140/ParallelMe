using System.Data;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Vidas;
using ParallelMe.Application.DTOs.Vidas;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Vidas;

public sealed class MemoriaRepository(ParallelMeDbContext db) : IMemoriaRepository
{
    private const byte Compartilhada = 1;
    private const byte Privada = 2;
    private const byte Ativa = 1;
    private const int TamanhoPagina = 20;
    private SegurancaVida Seguranca => new(db);

    private static readonly Expression<Func<Memoria, MemoriaResponse>> Projetar = h =>
        new(h.MemoriaId, h.CategoriaId, h.CriadoPorUsuarioId, h.Titulo, h.Conteudo,
            h.Importancia, h.Origem, h.Visibilidade, h.Classificacao, h.DataCriacao, h.DataAlteracao,
            h.VersaoRegistro);

    private IQueryable<Memoria> Visiveis(Guid usuario, Guid vida) =>
        db.Set<Memoria>().AsNoTracking().Where(h => h.VidaId == vida && h.StatusMemoria == Ativa &&
            Seguranca.VidasAcessiveis(usuario, vida).Any() &&
            (h.Visibilidade == Compartilhada || h.CriadoPorUsuarioId == usuario));

    public async Task<IReadOnlyList<MemoriaResponse>?> ListarAsync(Guid usuario, Guid vida,
        MemoriasFiltro filtro, int pagina, CancellationToken ct)
    {
        if (!await Seguranca.VidasAcessiveis(usuario, vida).AnyAsync(ct))
            return null;

        var consulta = Visiveis(usuario, vida);
        if (filtro.Busca is { Length: > 0 } busca)
            consulta = consulta.Where(h => h.Titulo.Contains(busca) || h.Conteudo.Contains(busca));
        if (filtro.Categoria is Guid categoria)
            consulta = consulta.Where(h => h.CategoriaId == categoria);
        if (filtro.De is DateOnly de)
            consulta = consulta.Where(h => h.DataCriacao >= de.ToDateTime(TimeOnly.MinValue));
        if (filtro.Ate is DateOnly ate && ate < DateOnly.MaxValue)
        {
            var fim = ate.AddDays(1).ToDateTime(TimeOnly.MinValue);
            consulta = consulta.Where(h => h.DataCriacao < fim);
        }
        if (filtro.Importancia is byte importancia)
            consulta = consulta.Where(h => h.Importancia == importancia);

        return await consulta.OrderByDescending(h => h.DataCriacao).ThenBy(h => h.MemoriaId)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).Select(Projetar).ToListAsync(ct);
    }

    public Task<MemoriaResponse?> ObterAsync(Guid usuario, Guid vida, Guid memoria, CancellationToken ct) =>
        Visiveis(usuario, vida).Where(h => h.MemoriaId == memoria).Select(Projetar).SingleOrDefaultAsync(ct);

    public async Task<IReadOnlyList<MemoriaVersaoResponse>?> HistoricoAsync(
        Guid usuario, Guid vida, Guid memoria, int pagina, CancellationToken ct)
    {
        var visiveis = Visiveis(usuario, vida).Where(h => h.MemoriaId == memoria);
        if (!await visiveis.AnyAsync(ct))
            return null;

        return await Versoes(usuario, vida, memoria).OrderByDescending(v => v.Versao)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);
    }

    public Task<MemoriaVersaoResponse?> ObterVersaoAsync(Guid usuario, Guid vida, Guid memoria, int versao, CancellationToken ct) =>
        Versoes(usuario, vida, memoria).SingleOrDefaultAsync(v => v.Versao == versao, ct);

    private IQueryable<MemoriaVersaoResponse> Versoes(Guid usuario, Guid vida, Guid memoria)
    {
        var visiveis = Visiveis(usuario, vida).Where(h => h.MemoriaId == memoria);
        return db.Database.SqlQuery<MemoriaVersaoResponse>($"""
            SELECT Versao, Titulo, Conteudo, CategoriaId, Importancia, Origem,
                   Visibilidade, Classificacao, AlteradoPorUsuarioId, DataRegistro
            FROM memorias.MemoriaHistorico
            WHERE MemoriaId = {memoria}
            """)
            .Where(v => visiveis.Any(h => v.Visibilidade == Compartilhada || h.CriadoPorUsuarioId == usuario));
    }

    public async Task<(ResultadoGravacaoMemoria Resultado, Guid Id)> GravarAsync(
        Guid usuario, Guid vida, Guid? memoria, MemoriaRequest dados, CancellationToken ct)
    {
        Seguranca.ValidarTransacao();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (!await Seguranca.BloquearUsuario(usuario, ct) ||
            (await Seguranca.BloquearVida(vida, ct))?.StatusVida != StatusVidaEnum.Ativa)
            return (ResultadoGravacaoMemoria.NaoEncontrada, Guid.Empty);

        var participante = await Seguranca.Participantes(usuario, vida).SingleOrDefaultAsync(ct);
        if (participante is null)
            return (ResultadoGravacaoMemoria.NaoEncontrada, Guid.Empty);

        var registro = memoria.HasValue
            ? await db.Set<Memoria>().AsNoTracking().SingleOrDefaultAsync(h => h.MemoriaId == memoria &&
                h.VidaId == vida && h.StatusMemoria == Ativa &&
                (h.Visibilidade == Compartilhada || h.CriadoPorUsuarioId == usuario), ct)
            : null;

        if (memoria.HasValue && registro is null)
            return (ResultadoGravacaoMemoria.NaoEncontrada, Guid.Empty);

        var visibilidade = dados.Privada ? Privada : Compartilhada;
        if (participante.Papel == PapelParticipanteVidaEnum.Leitor ||
            (registro is not null && registro.Visibilidade != visibilidade &&
             (registro.CriadoPorUsuarioId != usuario || (registro.Origem == 2 && registro.Visibilidade == Privada))))
            return (ResultadoGravacaoMemoria.Proibida, Guid.Empty);

        if (registro is not null && (dados.VersaoRegistro is null ||
            !registro.VersaoRegistro.AsSpan().SequenceEqual(dados.VersaoRegistro)))
            return (ResultadoGravacaoMemoria.Conflito, Guid.Empty);

        if (dados.CategoriaId is Guid categoria &&
            !await db.Database.SqlQuery<int>($"""
                SELECT 1 AS [Value] FROM memorias.Categorias
                WHERE CategoriaId = {categoria} AND (Ativa = 1 OR {registro?.CategoriaId} = {categoria})
                  AND ((CategoriaSistema = 1 AND VidaId IS NULL) OR
                       (CategoriaSistema = 0 AND VidaId = {vida}))
                """).AnyAsync(ct))
            return (ResultadoGravacaoMemoria.CategoriaInvalida, Guid.Empty);

        var agora = DateTime.UtcNow;
        if (registro is null)
        {
            registro = new Memoria
            {
                MemoriaId = Guid.NewGuid(),
                VidaId = vida,
                CriadoPorUsuarioId = usuario,
                DataCriacao = agora
            };
            db.Add(registro);
        }
        else
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO memorias.MemoriaHistorico
                  (MemoriaId, Versao, Titulo, Conteudo, CategoriaId, Importancia, Origem,
                   Visibilidade, Classificacao, AlteradoPorUsuarioId, DataRegistro)
                SELECT h.MemoriaId, COALESCE((SELECT MAX(v.Versao) FROM memorias.MemoriaHistorico v
                       WHERE v.MemoriaId = h.MemoriaId), 0) + 1, h.Titulo, h.Conteudo, h.CategoriaId,
                       h.Importancia, h.Origem, h.Visibilidade, h.Classificacao, {usuario}, {agora}
                FROM memorias.Memorias h
                WHERE h.MemoriaId = {registro.MemoriaId}
                """, ct);
            db.Attach(registro);
            registro.AlteradoPorUsuarioId = usuario;
            registro.DataAlteracao = agora;
        }

        registro.Titulo = dados.Titulo.Trim();
        registro.Conteudo = dados.Conteudo.Trim();
        registro.Visibilidade = visibilidade;
        registro.CategoriaId = dados.CategoriaId;
        registro.Importancia = dados.Importancia;
        registro.Classificacao = dados.Classificacao;

        try
        {
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return (ResultadoGravacaoMemoria.Conflito, Guid.Empty);
        }
        finally
        {
            db.Entry(registro).State = EntityState.Detached;
        }

        return (ResultadoGravacaoMemoria.Sucesso, registro.MemoriaId);
    }
    private IQueryable<SugestaoMemoriaResponse> Sugestoes(Guid usuario, Guid vida) =>
        db.Database.SqlQuery<SugestaoMemoriaResponse>($"""
            SELECT SugestaoMemoriaId, TituloSugerido, ConteudoSugerido, CategoriaSugeridaId,
                   ImportanciaSugerida, DataCriacao
            FROM memorias.SugestoesMemoria
            WHERE UsuarioDestinatarioId = {usuario} AND VidaId = {vida} AND StatusSugestao = 1
            """);

    public async Task<IReadOnlyList<SugestaoMemoriaResponse>?> ListarSugestoesAsync(
        Guid usuario, Guid vida, int pagina, CancellationToken ct)
    {
        var vidas = Seguranca.VidasAcessiveis(usuario, vida);
        var participantes = Seguranca.Participantes(usuario, vida)
            .Where(p => p.Papel != PapelParticipanteVidaEnum.Leitor);
        if (!await vidas.AnyAsync(ct))
            return null;

        return await Sugestoes(usuario, vida).Where(s => vidas.Any() && participantes.Any())
            .OrderByDescending(s => s.DataCriacao).ThenBy(s => s.SugestaoMemoriaId)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);
    }

    public async Task<(ResultadoGravacaoMemoria Resultado, Guid Id)> DecidirSugestaoAsync(
        Guid usuario, Guid vida, Guid sugestao, DecisaoSugestaoMemoriaRequest dados, CancellationToken ct)
    {
        Seguranca.ValidarTransacao();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (!await Seguranca.BloquearUsuario(usuario, ct) ||
            (await Seguranca.BloquearVida(vida, ct))?.StatusVida != StatusVidaEnum.Ativa)
            return (ResultadoGravacaoMemoria.NaoEncontrada, Guid.Empty);
        var acesso = await Seguranca.Participantes(usuario, vida).SingleOrDefaultAsync(ct);
        if (acesso is null || acesso.Papel == PapelParticipanteVidaEnum.Leitor)
            return (ResultadoGravacaoMemoria.NaoEncontrada, Guid.Empty);

        var registro = await Sugestoes(usuario, vida)
            .SingleOrDefaultAsync(s => s.SugestaoMemoriaId == sugestao, ct);
        if (registro is null)
            return (ResultadoGravacaoMemoria.NaoEncontrada, Guid.Empty);

        var agora = DateTime.UtcNow;
        var aprovar = dados.Aprovar == true;
        Guid? memoriaId = aprovar ? Guid.NewGuid() : null;
        if (aprovar)
        {
            // Preserva o conteúdo da conversa de origem no escopo privado do destinatário.
            // Categoria de outro universo ou inativa é descartada da sugestão.
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT memorias.Memorias
                    (MemoriaId, VidaId, CategoriaId, CriadoPorUsuarioId, Titulo, Conteudo, Importancia,
                     Origem, Visibilidade, Classificacao, DataCriacao)
                SELECT {memoriaId}, {vida}, c.CategoriaId, {usuario}, {registro.TituloSugerido},
                    {registro.ConteudoSugerido}, {registro.ImportanciaSugerida}, 2, 2, {dados.Classificacao}, {agora}
                FROM (SELECT 1 AS Linha) AS unico
                LEFT JOIN memorias.Categorias c ON c.CategoriaId = {registro.CategoriaSugeridaId}
                    AND c.Ativa = 1 AND (c.CategoriaSistema = 1 OR c.VidaId = {vida});
                """, ct);
        }

        var status = aprovar ? 2 : 3;
        var motivo = aprovar ? null : dados.MotivoRejeicao?.Trim();
        var linhas = await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE memorias.SugestoesMemoria
            SET StatusSugestao = {status}, MemoriaCriadaId = {memoriaId}, AnalisadaPorUsuarioId = {usuario},
                DataAnalise = {agora}, MotivoRejeicao = {motivo}
            WHERE SugestaoMemoriaId = {sugestao} AND VidaId = {vida}
                AND UsuarioDestinatarioId = {usuario} AND StatusSugestao = 1;
            """, ct);
        if (linhas != 1)
            return (ResultadoGravacaoMemoria.Conflito, Guid.Empty);

        await tx.CommitAsync(ct);
        return (ResultadoGravacaoMemoria.Sucesso, memoriaId ?? Guid.Empty);
    }
}
