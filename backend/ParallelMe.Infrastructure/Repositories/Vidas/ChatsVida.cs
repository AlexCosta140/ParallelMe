using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Vidas;

public enum ResultadoChat { Sucesso, NaoEncontrado, Proibido, ParticipantesInvalidos, Conflito }

public sealed record ChatVida(Guid ChatId, string Tipo, string? Titulo, DateTimeOffset AtividadeEm,
    Guid? AdministradorId, int TotalMembros, string? InterlocutorNome, int NaoLidas);
public sealed record DetalheChatVida(ChatVida Chat, List<Guid> Membros, long AposMensagemId);
public sealed record MensagemChatVida(long MensagemId, Guid AutorId, string Texto, DateTimeOffset EnviadaEm);

public sealed class ChatsVida(ParallelMeDbContext db)
{
    private const int TamanhoPagina = 30;
    private const int MaximoMembros = 30;
    private SegurancaVida Seguranca => new(db);
    private sealed record Membro(Guid UsuarioId, DateTime EntradaNaVida);
    private sealed record Criacao(Guid ChatId, byte[] HashPedido);
    private sealed record MembroAtual(Guid UsuarioId, long AposMensagemId);

    public async Task<List<ChatVida>?> ListarAsync(Guid usuario, Guid vida, int pagina, CancellationToken ct)
    {
        if (!await Seguranca.VidasAcessiveis(usuario, vida).AnyAsync(ct))
            return null;
        return await Acessiveis(usuario, vida).OrderByDescending(c => c.AtividadeEm).ThenBy(c => c.ChatId)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);
    }

    public async Task<DetalheChatVida?> ObterAsync(Guid usuario, Guid vida, Guid chat, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var registro = await Acessiveis(usuario, vida).SingleOrDefaultAsync(c => c.ChatId == chat, ct);
        if (registro is null)
            return null;
        var membros = await db.Database.SqlQuery<MembroAtual>($"""
            SELECT UsuarioId, AposMensagemId FROM vidas.MembrosChatVidaAtuais WHERE ChatId = {chat}
            """).OrderBy(m => m.UsuarioId).ToListAsync(ct);
        await tx.CommitAsync(ct);
        return new(registro, membros.Select(m => m.UsuarioId).ToList(), membros.Single(m => m.UsuarioId == usuario).AposMensagemId);
    }

    public async Task<List<MensagemChatVida>?> MensagensAsync(Guid usuario, Guid vida, Guid chat, long? antesDe, long? depoisDe, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var acessivel = Acessiveis(usuario, vida).Where(c => c.ChatId == chat);
        if (!await acessivel.AnyAsync(ct))
            return null;
        var consulta = db.Database.SqlQuery<MensagemChatVida>($"""
            SELECT m.MensagemId, m.AutorId, m.Texto, TODATETIMEOFFSET(m.EnviadaEm, '+00:00') AS EnviadaEm
            FROM vidas.MensagensChatVida m
            JOIN vidas.MembrosChatVidaAtuais v ON v.ChatId = m.ChatId AND v.UsuarioId = {usuario}
            WHERE m.ChatId = {chat} AND m.MensagemId > v.AposMensagemId
            """);
        var ordenadas = depoisDe is long depois
            ? consulta.Where(m => m.MensagemId > depois).OrderBy(m => m.MensagemId)
            : consulta.Where(m => !antesDe.HasValue || m.MensagemId < antesDe).OrderByDescending(m => m.MensagemId);
        var mensagens = await ordenadas.Take(TamanhoPagina).ToListAsync(ct);
        await tx.CommitAsync(ct);
        return mensagens;
    }

    public async Task<ResultadoChat> MarcarLeituraAsync(Guid usuario, Guid vida, Guid chat, long mensagem, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (!await BloquearAsync(usuario, vida, ct) || !await Acessiveis(usuario, vida).AnyAsync(c => c.ChatId == chat, ct))
            return ResultadoChat.NaoEncontrado;

        var atualizadas = await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE membro
            SET UltimaMensagemLidaId = CASE WHEN membro.UltimaMensagemLidaId < {mensagem}
                THEN {mensagem} ELSE membro.UltimaMensagemLidaId END
            FROM vidas.MembrosChatVida membro
            JOIN vidas.MembrosChatVidaAtuais atual ON atual.MembroId = membro.MembroId
            JOIN vidas.MensagensChatVida m ON m.ChatId = atual.ChatId AND m.MensagemId = {mensagem}
            WHERE atual.ChatId = {chat} AND atual.UsuarioId = {usuario} AND m.MensagemId > atual.AposMensagemId;
            """, ct);
        if (atualizadas == 0)
            return ResultadoChat.NaoEncontrado;

        await tx.CommitAsync(ct);
        return ResultadoChat.Sucesso;
    }

    public async Task<(ResultadoChat Resultado, Guid Id)> CriarAsync(Guid usuario, Guid vida, Guid chave, string tipo,
        string? titulo, Guid[] destinatarios, CancellationToken ct)
    {
        if (destinatarios.Length is < 1 or >= MaximoMembros || destinatarios.Contains(usuario) ||
            destinatarios.Contains(Guid.Empty) || destinatarios.Distinct().Count() != destinatarios.Length ||
            (tipo == "DIRETO" ? destinatarios.Length != 1 || titulo is not null : string.IsNullOrWhiteSpace(titulo)))
            return (ResultadoChat.ParticipantesInvalidos, Guid.Empty);

        var hash = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { tipo, titulo, destinatarios = destinatarios.Order() }));
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (!await BloquearAsync(usuario, vida, ct))
            return (ResultadoChat.NaoEncontrado, Guid.Empty);

        var anterior = await db.Database.SqlQuery<Criacao>($"""
            SELECT ChatId, HashPedido FROM vidas.ChatsVida
            WHERE VidaId = {vida} AND CriadoPor = {usuario} AND Chave = {chave}
            UNION ALL
            SELECT ChatId, HashPedido FROM vidas.ReutilizacoesChatDireto
            WHERE VidaId = {vida} AND UsuarioId = {usuario} AND Chave = {chave}
            """).SingleOrDefaultAsync(ct);
        if (anterior is not null)
        {
            if (!anterior.HashPedido.AsSpan().SequenceEqual(hash))
                return (ResultadoChat.Conflito, Guid.Empty);
            return await Acessiveis(usuario, vida).AnyAsync(c => c.ChatId == anterior.ChatId, ct)
                ? (ResultadoChat.Sucesso, anterior.ChatId) : (ResultadoChat.NaoEncontrado, Guid.Empty);
        }

        var membros = new List<Membro> { (await MembroElegivelAsync(usuario, vida, ct))! };
        foreach (var destinatario in destinatarios)
        {
            var membro = await MembroElegivelAsync(destinatario, vida, ct);
            if (membro is null)
                return (ResultadoChat.ParticipantesInvalidos, Guid.Empty);
            membros.Add(membro);
        }

        if (tipo == "DIRETO")
        {
            var existente = await db.Database.SqlQuery<Guid>($"""
                SELECT TOP (1) c.ChatId AS [Value]
                FROM vidas.ChatsVida c
                JOIN vidas.MembrosChatVidaAtuais autor ON autor.ChatId = c.ChatId AND autor.UsuarioId = {usuario}
                JOIN vidas.MembrosChatVidaAtuais outro ON outro.ChatId = c.ChatId AND outro.UsuarioId = {destinatarios[0]}
                WHERE c.VidaId = {vida} AND c.Tipo = 'DIRETO'
                ORDER BY c.AtividadeEm DESC, c.ChatId
                """).ToListAsync(ct);
            if (existente.Count == 1)
            {
                var chat = existente[0];
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT vidas.ReutilizacoesChatDireto (VidaId, UsuarioId, Chave, ChatId, HashPedido)
                    VALUES ({vida}, {usuario}, {chave}, {chat}, {hash});
                    """, ct);
                await tx.CommitAsync(ct);
                return (ResultadoChat.Sucesso, chat);
            }
        }

        var id = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT vidas.ChatsVida (ChatId, VidaId, CriadoPor, Chave, HashPedido, Tipo, Titulo)
            VALUES ({id}, {vida}, {usuario}, {chave}, {hash}, {tipo}, {titulo});
            """, ct);
        foreach (var membro in membros)
            await InserirMembroAsync(id, membro, 0, ct);
        await tx.CommitAsync(ct);
        return (ResultadoChat.Sucesso, id);
    }

    public async Task<(ResultadoChat Resultado, MensagemChatVida? Mensagem)> EnviarAsync(Guid usuario, Guid vida,
        Guid chat, Guid chave, string texto, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (!await BloquearAsync(usuario, vida, ct))
            return (ResultadoChat.NaoEncontrado, null);

        var registro = await Acessiveis(usuario, vida).SingleOrDefaultAsync(c => c.ChatId == chat, ct);
        if (registro is null)
            return (ResultadoChat.NaoEncontrado, null);

        var anterior = await db.Database.SqlQuery<MensagemChatVida>($"""
            SELECT m.MensagemId, m.AutorId, m.Texto, TODATETIMEOFFSET(m.EnviadaEm, '+00:00') AS EnviadaEm
            FROM vidas.MensagensChatVida m JOIN vidas.MembrosChatVidaAtuais v
                ON v.ChatId = m.ChatId AND v.UsuarioId = {usuario}
            WHERE m.ChatId = {chat} AND m.AutorId = {usuario} AND m.Chave = {chave} AND m.MensagemId > v.AposMensagemId
            """).SingleOrDefaultAsync(ct);
        if (anterior is not null)
            return anterior.Texto == texto ? (ResultadoChat.Sucesso, anterior) : (ResultadoChat.Conflito, null);

        if (registro.Tipo == "DIRETO" && registro.TotalMembros != 2 ||
            await db.Database.SqlQuery<int>($"""
                SELECT 1 AS [Value] FROM vidas.MensagensChatVida
                WHERE ChatId = {chat} AND AutorId = {usuario} AND Chave = {chave}
                """).AnyAsync(ct))
            return (ResultadoChat.Conflito, null);

        var inseridas = await db.Database.SqlQuery<MensagemChatVida>($"""
            DECLARE @agora datetime2(3) = SYSUTCDATETIME();
            INSERT vidas.MensagensChatVida (ChatId, AutorId, Chave, Texto, EnviadaEm)
            OUTPUT inserted.MensagemId, inserted.AutorId, inserted.Texto,
                TODATETIMEOFFSET(inserted.EnviadaEm, '+00:00') AS EnviadaEm
            VALUES ({chat}, {usuario}, {chave}, {texto}, @agora);
            UPDATE vidas.ChatsVida SET AtividadeEm = @agora WHERE ChatId = {chat};
            """).ToListAsync(ct);
        await tx.CommitAsync(ct);
        return (ResultadoChat.Sucesso, inseridas.Single());
    }

    public async Task<ResultadoChat> AlterarMembroAsync(Guid usuario, Guid vida, Guid chat, Guid alvo, bool incluir, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (!await BloquearAsync(usuario, vida, ct))
            return ResultadoChat.NaoEncontrado;

        var registro = await Acessiveis(usuario, vida).SingleOrDefaultAsync(c => c.ChatId == chat, ct);
        if (registro is null)
            return ResultadoChat.NaoEncontrado;
        if (registro.Tipo != "GRUPO" || registro.AdministradorId != usuario || alvo == usuario)
            return ResultadoChat.Proibido;

        if (incluir)
        {
            var membro = await MembroElegivelAsync(alvo, vida, ct);
            if (membro is null)
                return ResultadoChat.ParticipantesInvalidos;
            if (await db.Database.SqlQuery<int>($"""
                SELECT 1 AS [Value] FROM vidas.MembrosChatVidaAtuais WHERE ChatId = {chat} AND UsuarioId = {alvo}
                """).AnyAsync(ct))
                return ResultadoChat.Sucesso;
            if (registro.TotalMembros >= MaximoMembros)
                return ResultadoChat.Conflito;

            await ApagarMembroAsync(chat, alvo, ct);
            var ultimaMensagem = await db.Database.SqlQuery<long>($"""
                SELECT COALESCE(MAX(MensagemId), CONVERT(bigint, 0)) AS [Value] FROM vidas.MensagensChatVida WHERE ChatId = {chat}
                """).SingleAsync(ct);
            await InserirMembroAsync(chat, membro, ultimaMensagem, ct);
        }
        else
            await ApagarMembroAsync(chat, alvo, ct);

        await tx.CommitAsync(ct);
        return ResultadoChat.Sucesso;
    }

    public async Task<ResultadoChat> SairAsync(Guid usuario, Guid vida, Guid chat, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (!await BloquearAsync(usuario, vida, ct) || !await Acessiveis(usuario, vida).AnyAsync(c => c.ChatId == chat, ct))
            return ResultadoChat.NaoEncontrado;
        await ApagarMembroAsync(chat, usuario, ct);
        await tx.CommitAsync(ct);
        return ResultadoChat.Sucesso;
    }

    private IQueryable<ChatVida> Acessiveis(Guid usuario, Guid vida)
        => db.Database.SqlQuery<ChatVida>($"""
            SELECT c.ChatId, c.Tipo, c.Titulo, TODATETIMEOFFSET(c.AtividadeEm, '+00:00') AS AtividadeEm,
                CASE WHEN c.Tipo = 'GRUPO' THEN administrador.UsuarioId END AS AdministradorId,
                (SELECT COUNT(*) FROM vidas.MembrosChatVidaAtuais t WHERE t.ChatId = c.ChatId) AS TotalMembros,
                interlocutor.Nome AS InterlocutorNome,
                (SELECT COUNT(*) FROM vidas.MensagensChatVida mensagem
                 WHERE mensagem.ChatId = c.ChatId AND mensagem.AutorId <> {usuario}
                     AND mensagem.MensagemId > a.AposMensagemId AND mensagem.MensagemId > membro.UltimaMensagemLidaId) AS NaoLidas
            FROM vidas.ChatsVida c JOIN vidas.MembrosChatVidaAtuais a ON a.ChatId = c.ChatId AND a.UsuarioId = {usuario}
            JOIN vidas.MembrosChatVida membro ON membro.MembroId = a.MembroId
            OUTER APPLY (
                SELECT TOP (1) m.UsuarioId FROM vidas.MembrosChatVidaAtuais m WHERE m.ChatId = c.ChatId ORDER BY m.MembroId
            ) administrador
            OUTER APPLY (
                SELECT TOP (1) CONCAT(u.Nome, N' ', u.Sobrenome) AS Nome
                FROM vidas.MembrosChatVidaAtuais m
                JOIN usuarios.Usuarios u ON u.UsuarioId = m.UsuarioId
                WHERE c.Tipo = 'DIRETO' AND m.ChatId = c.ChatId AND m.UsuarioId <> {usuario}
                ORDER BY m.MembroId
            ) interlocutor
            WHERE c.VidaId = {vida}
            """).Where(_ => Seguranca.VidasAcessiveis(usuario, vida).Any());

    private async Task<bool> BloquearAsync(Guid usuario, Guid vida, CancellationToken ct)
        => await Seguranca.BloquearUsuario(usuario, ct) &&
            (await Seguranca.BloquearVida(vida, ct))?.StatusVida == StatusVidaEnum.Ativa &&
            await Seguranca.Participantes(usuario, vida).AnyAsync(ct);

    private Task<Membro?> MembroElegivelAsync(Guid usuario, Guid vida, CancellationToken ct)
        => Seguranca.Participantes(usuario, vida).Where(_ => Seguranca.Elegiveis(usuario).Any())
            .Select(p => new Membro(p.UsuarioId, p.DataEntrada)).SingleOrDefaultAsync(ct);

    private Task InserirMembroAsync(Guid chat, Membro membro, long ultima, CancellationToken ct)
        => db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT vidas.MembrosChatVida (ChatId, UsuarioId, EntradaNaVida, AposMensagemId)
            VALUES ({chat}, {membro.UsuarioId}, {membro.EntradaNaVida}, {ultima});
            """, ct);

    private Task ApagarMembroAsync(Guid chat, Guid usuario, CancellationToken ct)
        => db.Database.ExecuteSqlInterpolatedAsync($"DELETE vidas.MembrosChatVida WHERE ChatId = {chat} AND UsuarioId = {usuario}", ct);
}
