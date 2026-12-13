using System.Data;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.IA;
using ParallelMe.Domain.Entities.Vidas;

namespace ParallelMe.Infrastructure.Repositories.Vidas;

public sealed partial class ConversasVida
{
    private IQueryable<Guid> RespostaOriginal(Guid conversa, Guid mensagem) =>
        db.Database.SqlQuery<Guid>($"""
            SELECT MensagemId AS [Value] FROM ia.Mensagens
            WHERE ConversaId = {conversa} AND MensagemId = {mensagem} AND Papel = 3 AND StatusMensagem = 1
            """);

    private IQueryable<DateTime> RespostaCopiada(Guid? compartilhamento, Guid mensagem) =>
        db.Database.SqlQuery<DateTime>($"""
            SELECT DataCopia AS [Value] FROM ia.ConversaCompartilhamentoMensagens
            WHERE CompartilhamentoId = {compartilhamento} AND MensagemOriginalId = {mensagem} AND Papel = 3
            """);

    public async Task<IReadOnlyList<MemoriaUtilizadaResposta>?> MemoriasUtilizadasAsync(Guid usuario, Guid vida,
        Guid conversa, Guid mensagem, Guid? compartilhamento, int pagina, CancellationToken ct)
    {
        var fontes = Conversas(usuario, vida)
            .Where(c => c.ConversaId == conversa && c.CompartilhamentoId == compartilhamento);
        var original = RespostaOriginal(conversa, mensagem);
        var copia = RespostaCopiada(compartilhamento, mensagem);

        if (!await fontes.AnyAsync(c => (c.Modo != 2 && original.Any()) || (c.Modo == 2 && copia.Any()), ct))
            return null;

        var memorias = db.Database.SqlQuery<MemoriaUtilizadaResposta>($"""
            SELECT u.MemoriaId, u.TituloMemoriaUtilizada, u.VersaoMemoriaUtilizada, u.DataUtilizacao
            FROM ia.MemoriasUtilizadasMensagem u
            JOIN memorias.Memorias m ON m.MemoriaId = u.MemoriaId
            WHERE u.MensagemId = {mensagem} AND m.VidaId = {vida} AND m.StatusMemoria = 1
                AND (m.CriadoPorUsuarioId = {usuario} OR (m.Visibilidade = 1 AND u.VisibilidadeUtilizada = 1))
            """);

        return await memorias.Where(u => fontes.Any(c => (c.Modo != 2 && original.Any()) ||
                (c.Modo == 2 && copia.Any(data => data >= u.DataUtilizacao))))
            .OrderBy(u => u.DataUtilizacao).ThenBy(u => u.MemoriaId)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<MemoriaDisponivelConversa>?> MemoriasDisponiveisAsync(
        Guid usuario, Guid vida, Guid conversa, int pagina, CancellationToken ct)
    {
        var acesso = Conversas(usuario, vida).Where(c => c.ConversaId == conversa && c.Modo == 0 && c.StatusConversa == 1);
        if (!await acesso.AnyAsync(ct))
            return null;

        return await db.Database.SqlQuery<MemoriaDisponivelConversa>($"""
            SELECT m.MemoriaId, m.Titulo, m.Importancia FROM memorias.Memorias m
            WHERE m.VidaId = {vida} AND m.StatusMemoria = 1
                AND (m.Visibilidade = 1 OR m.CriadoPorUsuarioId = {usuario})
                AND NOT EXISTS (SELECT 1 FROM ia.MemoriasExcluidasConversa e
                    WHERE e.ConversaId = {conversa} AND e.MemoriaId = m.MemoriaId AND e.Ativa = 1)
            """).Where(m => acesso.Any()).OrderByDescending(m => m.Importancia)
            .ThenBy(m => m.Titulo).ThenBy(m => m.MemoriaId)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<MemoriaBloqueadaConversa>?> MemoriasBloqueadasAsync(
        Guid usuario, Guid vida, Guid conversa, int pagina, CancellationToken ct)
    {
        var acesso = Conversas(usuario, vida).Where(c => c.ConversaId == conversa && c.Modo == 0);
        if (!await acesso.AnyAsync(ct))
            return null;

        return await db.Database.SqlQuery<MemoriaBloqueadaConversa>($"""
            SELECT m.MemoriaId, m.Titulo, e.DataExclusao
            FROM ia.MemoriasExcluidasConversa e JOIN memorias.Memorias m ON m.MemoriaId = e.MemoriaId
            WHERE e.ConversaId = {conversa} AND e.Ativa = 1 AND m.VidaId = {vida}
                AND m.StatusMemoria = 1 AND (m.Visibilidade = 1 OR m.CriadoPorUsuarioId = {usuario})
            """).Where(m => acesso.Any()).OrderByDescending(m => m.DataExclusao).ThenBy(m => m.MemoriaId)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);
    }

    public async Task<OperacaoConversa> AlterarBloqueioMemoriaAsync(Guid usuario, Guid vida, Guid conversa,
        Guid memoria, bool bloquear, CancellationToken ct)
    {
        Seguranca.ValidarTransacao();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (!await BloquearVidaAsync(usuario, vida, ct))
            return OperacaoConversa.NaoEncontrada;

        if (!await Conversas(usuario, vida).AnyAsync(c => c.ConversaId == conversa && c.Modo == 0 &&
            c.StatusConversa == 1, ct))
            return OperacaoConversa.NaoEncontrada;
        if (!await Seguranca.Participantes(usuario, vida).AnyAsync(p => p.Papel != PapelParticipanteVidaEnum.Leitor, ct))
            return OperacaoConversa.Proibida;
        if (!await db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] FROM memorias.Memorias
            WHERE MemoriaId = {memoria} AND VidaId = {vida} AND StatusMemoria = 1
                AND (Visibilidade = 1 OR CriadoPorUsuarioId = {usuario})
            """).AnyAsync(ct))
            return OperacaoConversa.NaoEncontrada;

        if (bloquear)
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                IF NOT EXISTS (SELECT 1 FROM ia.MemoriasExcluidasConversa WITH (UPDLOCK,HOLDLOCK)
                               WHERE ConversaId = {conversa} AND MemoriaId = {memoria})
                    INSERT ia.MemoriasExcluidasConversa (ConversaId, MemoriaId, ExcluidaPorUsuarioId)
                    VALUES ({conversa}, {memoria}, {usuario});
                ELSE
                    UPDATE ia.MemoriasExcluidasConversa SET Ativa = 1, ExcluidaPorUsuarioId = {usuario},
                        DataExclusao = SYSUTCDATETIME(), ReativadaPorUsuarioId = NULL, DataReativacao = NULL
                    WHERE ConversaId = {conversa} AND MemoriaId = {memoria} AND Ativa = 0;
                """, ct);
        }
        else
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE ia.MemoriasExcluidasConversa SET Ativa = 0, ReativadaPorUsuarioId = {usuario},
                    DataReativacao = SYSUTCDATETIME()
                WHERE ConversaId = {conversa} AND MemoriaId = {memoria} AND Ativa = 1;
                """, ct);
        }

        await tx.CommitAsync(ct);
        return OperacaoConversa.Sucesso;
    }
}
