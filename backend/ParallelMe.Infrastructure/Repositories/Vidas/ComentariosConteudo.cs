using System.Data;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Vidas;

public enum TipoConteudoComentado { Historia, Memoria }
public enum ResultadoComentario { Sucesso, NaoEncontrado, Proibido, Conflito }
public enum ListaComentarios { Principais, Respostas, Meus, Ocultos }
public enum AlteracaoComentario { Editar, Excluir, Fixar, Desfixar, Ocultar, Restaurar }

public sealed record AlvoComentario(Guid Vida, TipoConteudoComentado Tipo, Guid Conteudo);
public sealed record ComentarioConteudo(Guid ComentarioId, Guid? PaiId, Guid AutorId, string? Texto, DateTimeOffset CriadoEm,
    DateTimeOffset? EditadoEm, bool Fixado, bool Oculto, byte[] VersaoRegistro, string? AutorNome);
public sealed record ResumoComentarios(int Principais, int Respostas, bool PodeComentar, bool PodeModerar);
public sealed record EventoModeracaoComentario(long EventoId, Guid OperadorId, string Acao, string? Motivo, DateTimeOffset CriadoEm);

public sealed class ComentariosConteudo(ParallelMeDbContext db)
{
    private const byte Compartilhada = 1;
    private const byte Ativa = 1;
    private const int TamanhoPagina = 30;
    private SegurancaVida Seguranca => new(db);

    private sealed record Registro(Guid ComentarioId, Guid? HistoriaId, Guid? MemoriaId, Guid Chave, Guid? PaiId,
        Guid AutorId, string? Texto, DateTimeOffset CriadoEm,
        DateTimeOffset? EditadoEm, bool Fixado, bool Oculto, bool Excluido, bool Visivel, byte[] VersaoRegistro, string? AutorNome)
    {
        public ComentarioConteudo ParaResposta() =>
            new(ComentarioId, PaiId, AutorId, Texto, CriadoEm, EditadoEm, Fixado, Oculto, VersaoRegistro, AutorNome);
    }

    public Task<(ResultadoComentario, List<ComentarioConteudo>?)> ListarAsync(Guid usuario, AlvoComentario alvo,
        ListaComentarios lista, Guid? pai, int pagina, CancellationToken ct)
        => LerAsync<List<ComentarioConteudo>>(usuario, alvo, lista == ListaComentarios.Ocultos, async _ =>
        {
            var registros = Registros(alvo);
            if (lista == ListaComentarios.Respostas && !await registros.AnyAsync(c => c.ComentarioId == pai && c.PaiId == null && c.Visivel, ct))
                return null;

            var consulta = lista switch
            {
                ListaComentarios.Principais => registros.Where(c => c.PaiId == null && c.Visivel),
                ListaComentarios.Respostas => registros.Where(c => c.PaiId == pai && c.Visivel),
                ListaComentarios.Meus => registros.Where(c => c.AutorId == usuario && c.Visivel),
                ListaComentarios.Ocultos => registros.Where(c => c.Oculto && !c.Excluido),
                _ => throw new ArgumentOutOfRangeException(nameof(lista))
            };
            var itens = await consulta.OrderByDescending(c => c.Fixado).ThenBy(c => c.CriadoEm).ThenBy(c => c.ComentarioId)
                .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);
            return itens.Select(c => c.ParaResposta()).ToList();
        }, ct);

    public Task<(ResultadoComentario, ComentarioConteudo?)> ObterAsync(Guid usuario, AlvoComentario alvo, Guid id, CancellationToken ct)
        => LerAsync<ComentarioConteudo>(usuario, alvo, false, async papel =>
        {
            var podeLerOculto = papel == PapelParticipanteVidaEnum.Proprietario;
            return (await Registros(alvo).SingleOrDefaultAsync(c => c.ComentarioId == id &&
                (c.Visivel || (podeLerOculto && c.Oculto && !c.Excluido)), ct))?.ParaResposta();
        }, ct);

    public Task<(ResultadoComentario, ResumoComentarios?)> ResumoAsync(Guid usuario, AlvoComentario alvo, CancellationToken ct)
        => LerAsync<ResumoComentarios>(usuario, alvo, false, async papel =>
        {
            var visiveis = Registros(alvo).Where(c => c.Visivel);
            var principais = await visiveis.CountAsync(c => c.PaiId == null, ct);
            var respostas = await visiveis.CountAsync(c => c.PaiId != null, ct);
            return new(principais, respostas, papel != PapelParticipanteVidaEnum.Leitor, papel == PapelParticipanteVidaEnum.Proprietario);
        }, ct);

    public Task<(ResultadoComentario, List<EventoModeracaoComentario>?)> HistoricoAsync(Guid usuario, AlvoComentario alvo,
        Guid id, int pagina, CancellationToken ct)
        => LerAsync<List<EventoModeracaoComentario>>(usuario, alvo, true, async _ =>
        {
            if (!await Registros(alvo).AnyAsync(c => c.ComentarioId == id, ct))
                return null;
            return await db.Database.SqlQuery<EventoModeracaoComentario>($"""
                SELECT EventoId, OperadorId, Acao, Motivo, TODATETIMEOFFSET(CriadoEm, '+00:00') AS CriadoEm
                FROM vidas.ModeracaoComentariosConteudo WHERE ComentarioId = {id}
                """).OrderByDescending(e => e.EventoId).Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);
        }, ct);

    public async Task<(ResultadoComentario, ComentarioConteudo?)> CriarAsync(Guid usuario, AlvoComentario alvo,
        Guid? pai, Guid chave, string texto, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var papel = await ObterPapelAsync(usuario, alvo, true, ct);
        if (papel is null)
            return (ResultadoComentario.NaoEncontrado, null);
        if (papel == PapelParticipanteVidaEnum.Leitor)
            return (ResultadoComentario.Proibido, null);
        var (historia, memoria) = IdentificarAlvo(alvo);
        var repetido = await Registros(alvo).SingleOrDefaultAsync(c => c.AutorId == usuario && c.Chave == chave, ct);
        if (repetido is not null)
        {
            return repetido.Visivel && repetido.PaiId == pai && repetido.Texto == texto
                ? (ResultadoComentario.Sucesso, repetido.ParaResposta()) : (ResultadoComentario.Conflito, null);
        }

        if (pai is not null && !await Registros(alvo).AnyAsync(c => c.ComentarioId == pai && c.PaiId == null && c.Visivel, ct))
            return (ResultadoComentario.NaoEncontrado, null);
        var id = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT vidas.ComentariosConteudo (ComentarioId, HistoriaId, MemoriaId, PaiId, AutorId, Chave, Texto)
            VALUES ({id}, {historia}, {memoria}, {pai}, {usuario}, {chave}, {texto});
            """, ct);
        var criado = await Registros(alvo).SingleAsync(c => c.ComentarioId == id, ct);
        await tx.CommitAsync(ct);
        return (ResultadoComentario.Sucesso, criado.ParaResposta());
    }

    public async Task<(ResultadoComentario, ComentarioConteudo?)> AlterarAsync(Guid usuario, AlvoComentario alvo, Guid id,
        AlteracaoComentario alteracao, byte[] versao, string? valor, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var papel = await ObterPapelAsync(usuario, alvo, true, ct);
        if (papel is null)
            return (ResultadoComentario.NaoEncontrado, null);

        var moderacao = alteracao is not (AlteracaoComentario.Editar or AlteracaoComentario.Excluir);
        if (papel == PapelParticipanteVidaEnum.Leitor || (moderacao && papel != PapelParticipanteVidaEnum.Proprietario))
            return (ResultadoComentario.Proibido, null);

        var atual = await Registros(alvo).SingleOrDefaultAsync(c => c.ComentarioId == id && !c.Excluido, ct);
        if (atual is null || (!moderacao && !atual.Visivel && (alteracao != AlteracaoComentario.Excluir || atual.AutorId != usuario)))
            return (ResultadoComentario.NaoEncontrado, null);
        if (!moderacao && atual.AutorId != usuario)
            return (ResultadoComentario.Proibido, null);
        if (!atual.VersaoRegistro.AsSpan().SequenceEqual(versao))
            return (ResultadoComentario.Conflito, null);
        if (alteracao == AlteracaoComentario.Fixar && (atual.PaiId.HasValue || atual.Oculto))
            return (ResultadoComentario.Conflito, null);

        if (moderacao)
            await ModerarAsync(atual, usuario, alteracao, valor, ct);
        else if (alteracao == AlteracaoComentario.Editar)
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE vidas.ComentariosConteudo SET Texto = {valor}, EditadoEm = SYSUTCDATETIME() WHERE ComentarioId = {id}
                """, ct);
        else
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE vidas.ComentariosConteudo SET Texto = NULL, Excluido = 1, Fixado = 0 WHERE ComentarioId = {id}
                """, ct);

        var atualizado = await Registros(alvo).SingleAsync(c => c.ComentarioId == id, ct);
        await tx.CommitAsync(ct);
        return (ResultadoComentario.Sucesso, atualizado.Excluido ? null : atualizado.ParaResposta());
    }

    private async Task ModerarAsync(Registro atual, Guid usuario, AlteracaoComentario alteracao, string? motivo, CancellationToken ct)
    {
        var (oculto, fixado, evento) = alteracao switch
        {
            AlteracaoComentario.Fixar => (false, true, "FIXADO"),
            AlteracaoComentario.Desfixar => (atual.Oculto, false, "DESFIXADO"),
            AlteracaoComentario.Ocultar => (true, false, "OCULTO"),
            AlteracaoComentario.Restaurar => (false, atual.Fixado, "RESTAURADO"),
            _ => throw new ArgumentOutOfRangeException(nameof(alteracao))
        };
        if (oculto == atual.Oculto && fixado == atual.Fixado)
            return;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE vidas.ComentariosConteudo SET Oculto = {oculto}, Fixado = {fixado} WHERE ComentarioId = {atual.ComentarioId};
            INSERT vidas.ModeracaoComentariosConteudo (ComentarioId, OperadorId, Acao, Motivo)
            VALUES ({atual.ComentarioId}, {usuario}, {evento}, {motivo});
            """, ct);
    }

    private async Task<(ResultadoComentario, T?)> LerAsync<T>(Guid usuario, AlvoComentario alvo, bool moderacao,
        Func<PapelParticipanteVidaEnum, Task<T?>> ler, CancellationToken ct) where T : class
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var papel = await ObterPapelAsync(usuario, alvo, false, ct);
        if (papel is null)
            return (ResultadoComentario.NaoEncontrado, null);
        if (moderacao && papel != PapelParticipanteVidaEnum.Proprietario)
            return (ResultadoComentario.Proibido, null);
        var dados = await ler(papel.Value);
        await tx.CommitAsync(ct);
        return dados is null ? (ResultadoComentario.NaoEncontrado, null) : (ResultadoComentario.Sucesso, dados);
    }

    private async Task<PapelParticipanteVidaEnum?> ObterPapelAsync(Guid usuario, AlvoComentario alvo, bool escrita, CancellationToken ct)
    {
        if (escrita && (!await Seguranca.BloquearUsuario(usuario, ct) ||
            (await Seguranca.BloquearVida(alvo.Vida, ct))?.StatusVida != StatusVidaEnum.Ativa))
            return null;
        if (!escrita && !await Seguranca.VidasAcessiveis(usuario, alvo.Vida).AnyAsync(ct))
            return null;
        var participante = await Seguranca.Participantes(usuario, alvo.Vida).SingleOrDefaultAsync(ct);
        if (participante is null)
            return null;
        var compartilhado = alvo.Tipo == TipoConteudoComentado.Historia
            ? await db.Set<Historia>().AnyAsync(c => c.HistoriaId == alvo.Conteudo && c.VidaId == alvo.Vida &&
                c.StatusHistoria == Ativa && c.Visibilidade == Compartilhada, ct)
            : await db.Set<Memoria>().AnyAsync(c => c.MemoriaId == alvo.Conteudo && c.VidaId == alvo.Vida &&
                c.StatusMemoria == Ativa && c.Visibilidade == Compartilhada, ct);
        return compartilhado ? participante.Papel : null;
    }

    private IQueryable<Registro> Registros(AlvoComentario alvo)
    {
        var registros = db.Database.SqlQuery<Registro>($"""
            SELECT c.ComentarioId, c.HistoriaId, c.MemoriaId, c.Chave, c.PaiId, c.AutorId, c.Texto, TODATETIMEOFFSET(c.CriadoEm, '+00:00') AS CriadoEm,
                TODATETIMEOFFSET(c.EditadoEm, '+00:00') AS EditadoEm, c.Fixado, c.Oculto, c.Excluido, c.VersaoRegistro,
                CAST(CASE WHEN c.Oculto = 0 AND c.Excluido = 0 AND
                    (c.PaiId IS NULL OR (p.Oculto = 0 AND p.Excluido = 0)) THEN 1 ELSE 0 END AS bit) AS Visivel,
                autor.Nome AS AutorNome
            FROM vidas.ComentariosConteudo c LEFT JOIN vidas.ComentariosConteudo p ON p.ComentarioId = c.PaiId
            OUTER APPLY (
                SELECT CONCAT(u.Nome, N' ', u.Sobrenome) AS Nome
                FROM usuarios.Usuarios u
                WHERE u.UsuarioId = c.AutorId AND u.StatusConta = 2 AND u.EmailConfirmado = 1
                    AND EXISTS (
                        SELECT 1 FROM vidas.Participantes membro
                        WHERE membro.VidaId = {alvo.Vida} AND membro.UsuarioId = u.UsuarioId AND membro.StatusParticipacao = 1
                    )
            ) autor
            """);
        return alvo.Tipo == TipoConteudoComentado.Historia
            ? registros.Where(c => c.HistoriaId == alvo.Conteudo)
            : registros.Where(c => c.MemoriaId == alvo.Conteudo);
    }

    private static (Guid? Historia, Guid? Memoria) IdentificarAlvo(AlvoComentario alvo)
        => alvo.Tipo == TipoConteudoComentado.Historia ? (alvo.Conteudo, null) : (null, alvo.Conteudo);
}
