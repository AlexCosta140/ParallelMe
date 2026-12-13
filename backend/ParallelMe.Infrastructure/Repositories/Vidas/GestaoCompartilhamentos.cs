using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Domain.Entities.Usuarios;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Vidas;

public enum ModoCompartilhamento : byte { Continuo = 1, Copia = 2 }
public enum ResultadoPublico { Sucesso, NaoEncontrado, Proibido, Conflito, DestinatariosInvalidos }
public enum AlteracaoPublico { Substituir, Adicionar, Remover }

public sealed record CompartilhamentoEnviado(Guid CompartilhamentoId, Guid ConversaId, string? Titulo, byte Escopo,
    byte Status, DateTimeOffset CompartilhadoEm, DateTimeOffset? RevogadoEm, byte[] VersaoPublico);
public sealed record CompartilhamentoRecebido(Guid CompartilhamentoId, Guid ConversaId, string? Titulo, Guid AutorId,
    DateTimeOffset CompartilhadoEm, DateTimeOffset? ArquivadoEm);
public sealed record ResumoEnviados(int Ativos, int Revogados);
public sealed record ResumoRecebidos(int NaCaixa, int Arquivados);
public sealed record DestinatarioCompartilhamento(Guid UsuarioId, string Nome, DateTimeOffset IncluidoEm, DateTimeOffset? RemovidoEm);
public sealed record CandidatoCompartilhamento(Guid UsuarioId, string Nome);
public sealed record EventoPublicoCompartilhamento(long EventoId, byte EscopoAnterior, byte EscopoNovo, Guid[] Incluidos,
    Guid[] Removidos, DateTimeOffset RegistradoEm);

public sealed class GestaoCompartilhamentos(ParallelMeDbContext db)
{
    private const byte Todos = 1;
    private const byte Selecionados = 2;
    private const byte Ativo = 1;
    private const int TamanhoPagina = 30;
    private const int MaximoDestinatarios = 50;
    private SegurancaVida Seguranca => new(db);

    private sealed record EventoPublico(long EventoId, byte EscopoAnterior, byte EscopoNovo,
        string Incluidos, string Removidos, DateTimeOffset RegistradoEm);

    public Task<List<CompartilhamentoEnviado>?> EnviadosAsync(Guid usuario, Guid vida, ModoCompartilhamento modo,
        Guid? conversa, byte? status, int pagina, CancellationToken ct)
        => LerAsync<List<CompartilhamentoEnviado>>(usuario, vida, async () =>
        {
            if (conversa.HasValue && !await ConversaPropria(usuario, vida, conversa.Value).AnyAsync(ct))
                return null;
            return await Enviados(usuario, vida, modo)
                .Where(s => (!conversa.HasValue || s.ConversaId == conversa) && (!status.HasValue || s.Status == status))
                .OrderByDescending(s => s.CompartilhadoEm).ThenBy(s => s.CompartilhamentoId)
                .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);
        }, ct);

    public Task<ResumoEnviados?> ResumoEnviadosAsync(Guid usuario, Guid vida, ModoCompartilhamento modo, CancellationToken ct)
        => LerAsync<ResumoEnviados>(usuario, vida, async () =>
        {
            var consulta = Enviados(usuario, vida, modo);
            return new(await consulta.CountAsync(s => s.Status == Ativo, ct),
                await consulta.CountAsync(s => s.Status != Ativo, ct));
        }, ct);

    public Task<CompartilhamentoEnviado?> EnviadoAsync(Guid usuario, Guid vida, ModoCompartilhamento modo, Guid id, CancellationToken ct)
        => LerAsync(usuario, vida, () => Enviados(usuario, vida, modo).SingleOrDefaultAsync(s => s.CompartilhamentoId == id, ct), ct);

    public Task<List<CompartilhamentoRecebido>?> RecebidosAsync(Guid usuario, Guid vida, ModoCompartilhamento modo,
        bool arquivados, int pagina, CancellationToken ct)
        => LerAsync<List<CompartilhamentoRecebido>>(usuario, vida, async () => await Recebidos(usuario, vida, modo)
            .Where(s => s.ArquivadoEm.HasValue == arquivados)
            .OrderByDescending(s => s.CompartilhadoEm).ThenBy(s => s.CompartilhamentoId)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct), ct);

    public Task<ResumoRecebidos?> ResumoRecebidosAsync(Guid usuario, Guid vida, ModoCompartilhamento modo, CancellationToken ct)
        => LerAsync<ResumoRecebidos>(usuario, vida, async () =>
        {
            var consulta = Recebidos(usuario, vida, modo);
            return new(await consulta.CountAsync(s => s.ArquivadoEm == null, ct),
                await consulta.CountAsync(s => s.ArquivadoEm != null, ct));
        }, ct);

    public Task<CompartilhamentoRecebido?> RecebidoAsync(Guid usuario, Guid vida, ModoCompartilhamento modo, Guid id, CancellationToken ct)
        => LerAsync(usuario, vida, () => Recebidos(usuario, vida, modo).SingleOrDefaultAsync(s => s.CompartilhamentoId == id, ct), ct);

    public Task<List<DestinatarioCompartilhamento>?> DestinatariosAsync(Guid usuario, Guid vida, ModoCompartilhamento modo,
        Guid id, bool incluirRemovidos, int pagina, CancellationToken ct)
        => LerAsync<List<DestinatarioCompartilhamento>>(usuario, vida, async () =>
        {
            if (!await Enviados(usuario, vida, modo).AnyAsync(s => s.CompartilhamentoId == id, ct))
                return null;
            return await db.Database.SqlQuery<DestinatarioCompartilhamento>($"""
                SELECT d.UsuarioDestinatarioId AS UsuarioId, CONCAT(u.Nome, N' ', u.Sobrenome) AS Nome,
                    TODATETIMEOFFSET(d.DataInclusao, '+00:00') AS IncluidoEm,
                    TODATETIMEOFFSET(d.DataRemocao, '+00:00') AS RemovidoEm
                FROM ia.ConversaCompartilhamentoDestinatarios d
                JOIN usuarios.Usuarios u ON u.UsuarioId = d.UsuarioDestinatarioId
                WHERE d.CompartilhamentoId = {id} AND ({incluirRemovidos} = 1 OR d.DataRemocao IS NULL)
                """).OrderBy(d => d.Nome).ThenBy(d => d.UsuarioId).Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);
        }, ct);

    public Task<List<CandidatoCompartilhamento>?> CandidatosAsync(Guid usuario, Guid vida, ModoCompartilhamento modo,
        Guid id, int pagina, CancellationToken ct)
        => LerAsync<List<CandidatoCompartilhamento>>(usuario, vida, async () =>
        {
            if (!await Enviados(usuario, vida, modo).AnyAsync(s => s.CompartilhamentoId == id && s.Status == Ativo, ct))
                return null;
            return await ParticipantesElegiveis(usuario, vida)
                .OrderBy(u => u.Nome).ThenBy(u => u.Sobrenome).ThenBy(u => u.UsuarioId)
                .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina)
                .Select(u => new CandidatoCompartilhamento(u.UsuarioId, u.Nome + " " + u.Sobrenome)).ToListAsync(ct);
        }, ct);

    public Task<List<EventoPublicoCompartilhamento>?> HistoricoAsync(Guid usuario, Guid vida, ModoCompartilhamento modo,
        Guid id, int pagina, CancellationToken ct)
        => LerAsync<List<EventoPublicoCompartilhamento>>(usuario, vida, async () =>
        {
            if (!await Enviados(usuario, vida, modo).AnyAsync(s => s.CompartilhamentoId == id, ct))
                return null;
            var eventos = await db.Database.SqlQuery<EventoPublico>($"""
                SELECT EventoId, EscopoAnterior, EscopoNovo, Incluidos, Removidos, TODATETIMEOFFSET(RegistradoEm, '+00:00') AS RegistradoEm
                FROM ia.HistoricoPublicoCompartilhamento WHERE CompartilhamentoId = {id}
                """).OrderByDescending(e => e.EventoId).Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);
            return eventos.Select(e => new EventoPublicoCompartilhamento(e.EventoId, e.EscopoAnterior, e.EscopoNovo,
                JsonSerializer.Deserialize<Guid[]>(e.Incluidos)!, JsonSerializer.Deserialize<Guid[]>(e.Removidos)!, e.RegistradoEm)).ToList();
        }, ct);

    public async Task<(ResultadoPublico Resultado, CompartilhamentoEnviado? Enviado)> AlterarAsync(Guid usuario, Guid vida,
        ModoCompartilhamento modo, Guid id, byte[] versao, AlteracaoPublico alteracao, Guid[] destinatarios, byte escopo, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var papel = await BloquearAsync(usuario, vida, ct);
        if (papel is null)
            return (ResultadoPublico.NaoEncontrado, null);

        var origem = Enviados(usuario, vida, modo).Where(s => s.CompartilhamentoId == id);
        var atual = await origem.SingleOrDefaultAsync(ct);
        if (atual is null)
            return (ResultadoPublico.NaoEncontrado, null);
        if (papel == PapelParticipanteVidaEnum.Leitor)
            return (ResultadoPublico.Proibido, null);
        if (atual.Status != Ativo || !atual.VersaoPublico.AsSpan().SequenceEqual(versao) ||
            (atual.Escopo != Selecionados && alteracao != AlteracaoPublico.Substituir))
            return (ResultadoPublico.Conflito, null);

        var anteriores = await db.Database.SqlQuery<Guid>($"""
            SELECT UsuarioDestinatarioId AS [Value] FROM ia.ConversaCompartilhamentoDestinatarios
            WHERE CompartilhamentoId = {id} AND DataRemocao IS NULL
            """).ToListAsync(ct);

        var novos = alteracao switch
        {
            AlteracaoPublico.Substituir => destinatarios,
            AlteracaoPublico.Adicionar => anteriores.Union(destinatarios).ToArray(),
            AlteracaoPublico.Remover => anteriores.Except(destinatarios).ToArray(),
            _ => throw new ArgumentOutOfRangeException(nameof(alteracao))
        };
        if (alteracao == AlteracaoPublico.Remover && novos.Length == 0)
            return (ResultadoPublico.Conflito, null);
        if (novos.Distinct().Count() != novos.Length || novos.Contains(Guid.Empty) ||
            (escopo == Todos ? novos.Length != 0 : novos.Length is < 1 or > MaximoDestinatarios))
            return (ResultadoPublico.DestinatariosInvalidos, null);

        var validar = alteracao == AlteracaoPublico.Substituir ? novos : novos.Except(anteriores).ToArray();
        if (validar.Length > 0 && await ParticipantesElegiveis(usuario, vida).CountAsync(u => validar.Contains(u.UsuarioId), ct) != validar.Length)
            return (ResultadoPublico.DestinatariosInvalidos, null);
        var incluidos = novos.Except(anteriores).Order().ToArray();
        var removidos = anteriores.Except(novos).Order().ToArray();
        if (atual.Escopo == escopo && incluidos.Length == 0 && removidos.Length == 0)
            return (ResultadoPublico.Sucesso, atual);

        await GravarPublicoAsync(id, atual.Escopo, escopo, incluidos, removidos, ct);
        var atualizado = await origem.SingleAsync(ct);
        await tx.CommitAsync(ct);
        return (ResultadoPublico.Sucesso, atualizado);
    }

    public async Task<ResultadoPublico> ArquivarAsync(Guid usuario, Guid vida, ModoCompartilhamento modo,
        Guid id, bool arquivar, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (await BloquearAsync(usuario, vida, ct) is null ||
            !await Recebidos(usuario, vida, modo).AnyAsync(s => s.CompartilhamentoId == id, ct))
            return ResultadoPublico.NaoEncontrado;

        if (arquivar)
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT ia.ConversaCompartilhamentosRecebidosArquivados (UsuarioId, CompartilhamentoId)
                SELECT {usuario}, {id} WHERE NOT EXISTS (
                    SELECT 1 FROM ia.ConversaCompartilhamentosRecebidosArquivados WITH (UPDLOCK,HOLDLOCK)
                    WHERE UsuarioId = {usuario} AND CompartilhamentoId = {id});
                """, ct);
        else
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE ia.ConversaCompartilhamentosRecebidosArquivados WHERE UsuarioId = {usuario} AND CompartilhamentoId = {id};
                """, ct);

        await tx.CommitAsync(ct);
        return ResultadoPublico.Sucesso;
    }

    private Task GravarPublicoAsync(Guid id, byte anterior, byte escopo, Guid[] incluidos, Guid[] removidos, CancellationToken ct)
        => db.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @agora datetime2(3) = SYSUTCDATETIME();
            DECLARE @incluidos nvarchar(max) = {JsonSerializer.Serialize(incluidos)};
            DECLARE @removidos nvarchar(max) = {JsonSerializer.Serialize(removidos)};

            UPDATE ia.ConversaCompartilhamentos SET EscopoCompartilhamento = {escopo} WHERE CompartilhamentoId = {id};

            UPDATE d SET DataRemocao = CASE WHEN d.DataInclusao > @agora THEN d.DataInclusao ELSE @agora END
            FROM ia.ConversaCompartilhamentoDestinatarios d
            JOIN OPENJSON(@removidos) WITH (UsuarioId uniqueidentifier '$') r ON r.UsuarioId = d.UsuarioDestinatarioId
            WHERE d.CompartilhamentoId = {id};

            UPDATE d SET DataRemocao = NULL, DataInclusao = @agora
            FROM ia.ConversaCompartilhamentoDestinatarios d
            JOIN OPENJSON(@incluidos) WITH (UsuarioId uniqueidentifier '$') i ON i.UsuarioId = d.UsuarioDestinatarioId
            WHERE d.CompartilhamentoId = {id};

            INSERT ia.ConversaCompartilhamentoDestinatarios (CompartilhamentoId, UsuarioDestinatarioId, DataInclusao)
            SELECT {id}, i.UsuarioId, @agora FROM OPENJSON(@incluidos) WITH (UsuarioId uniqueidentifier '$') i
            WHERE NOT EXISTS (SELECT 1 FROM ia.ConversaCompartilhamentoDestinatarios d
                WHERE d.CompartilhamentoId = {id} AND d.UsuarioDestinatarioId = i.UsuarioId);

            INSERT ia.HistoricoPublicoCompartilhamento (CompartilhamentoId, EscopoAnterior, EscopoNovo, Incluidos, Removidos)
            VALUES ({id}, {anterior}, {escopo}, @incluidos, @removidos);
            """, ct);

    private IQueryable<CompartilhamentoEnviado> Enviados(Guid usuario, Guid vida, ModoCompartilhamento modo)
        => db.Database.SqlQuery<CompartilhamentoEnviado>($"""
            SELECT s.CompartilhamentoId, c.ConversaId,
                CASE WHEN s.TipoCompartilhamento = 2 THEN COALESCE(s.TituloSnapshot, N'Cópia de conversa') ELSE c.Titulo END AS Titulo,
                s.EscopoCompartilhamento AS Escopo, s.StatusCompartilhamento AS Status, s.VersaoPublico,
                TODATETIMEOFFSET(s.DataCompartilhamento, '+00:00') AS CompartilhadoEm, TODATETIMEOFFSET(s.DataRevogacao, '+00:00') AS RevogadoEm
            FROM ia.ConversaCompartilhamentos s JOIN ia.Conversas c ON c.ConversaId = s.ConversaId
            WHERE c.VidaId = {vida} AND c.StatusConversa IN (1,2) AND c.IniciadaPorUsuarioId = {usuario}
                AND s.CompartilhadoPorUsuarioId = {usuario} AND s.TipoCompartilhamento = {(byte)modo}
            """);

    private IQueryable<CompartilhamentoRecebido> Recebidos(Guid usuario, Guid vida, ModoCompartilhamento modo)
        => db.Database.SqlQuery<CompartilhamentoRecebido>($"""
            SELECT s.CompartilhamentoId, c.ConversaId, c.Titulo, s.CompartilhadoPorUsuarioId AS AutorId,
                TODATETIMEOFFSET(s.DataCompartilhamento, '+00:00') AS CompartilhadoEm,
                TODATETIMEOFFSET(a.ArquivadoEm, '+00:00') AS ArquivadoEm
            FROM ia.ConversasAcessiveis({usuario}, {vida}) c
            JOIN ia.ConversaCompartilhamentos s ON s.CompartilhamentoId = c.CompartilhamentoId
            LEFT JOIN ia.ConversaCompartilhamentosRecebidosArquivados a ON a.CompartilhamentoId = s.CompartilhamentoId AND a.UsuarioId = {usuario}
            WHERE s.CompartilhadoPorUsuarioId <> {usuario} AND c.Modo = {(byte)modo}
            """);

    private IQueryable<Guid> ConversaPropria(Guid usuario, Guid vida, Guid id)
        => db.Database.SqlQuery<Guid>($"""
            SELECT ConversaId AS [Value] FROM ia.ConversasAcessiveis({usuario}, {vida})
            WHERE ConversaId = {id} AND CompartilhamentoId IS NULL
            """);

    private IQueryable<Usuario> ParticipantesElegiveis(Guid usuario, Guid vida)
        => from u in db.Usuarios.AsNoTracking()
           join p in db.ParticipantesVida on u.UsuarioId equals p.UsuarioId
           where u.UsuarioId != usuario && p.VidaId == vida && p.StatusParticipacao == StatusParticipacaoVidaEnum.Ativo &&
               (p.Papel == PapelParticipanteVidaEnum.Proprietario || p.Papel == PapelParticipanteVidaEnum.Editor ||
                p.Papel == PapelParticipanteVidaEnum.Leitor)
           select u;

    private async Task<T?> LerAsync<T>(Guid usuario, Guid vida, Func<Task<T?>> ler, CancellationToken ct) where T : class
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (!await Seguranca.VidasAcessiveis(usuario, vida).AnyAsync(ct))
            return null;
        var dados = await ler();
        await tx.CommitAsync(ct);
        return dados;
    }

    private async Task<PapelParticipanteVidaEnum?> BloquearAsync(Guid usuario, Guid vida, CancellationToken ct)
    {
        if (!await Seguranca.BloquearUsuario(usuario, ct) ||
            (await Seguranca.BloquearVida(vida, ct))?.StatusVida != StatusVidaEnum.Ativa)
            return null;
        return await Seguranca.Participantes(usuario, vida).Select(p => (PapelParticipanteVidaEnum?)p.Papel).SingleOrDefaultAsync(ct);
    }
}
